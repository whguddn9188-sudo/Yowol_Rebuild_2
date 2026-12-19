using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// Weapons, normal attacks, skills (E/Q) and weapon swapping.
    /// While an action runs it owns the animation and tells PlayerController what movement is allowed.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public class PlayerCombat : MonoBehaviour
    {
        public WeaponData[] weapons = new WeaponData[3];
        public int weaponIndex;
        public float attackBufferTime = 0.18f;
        [Tooltip("Great sword E (반격): HP restored when the counter succeeds. A success also resets the cooldown; " +
                 "a miss uses the full cooldown (GreatSword.asset → skill1Cooldown).")]
        public int counterHeal = 20;

        public WeaponData Weapon => weapons[Mathf.Clamp(weaponIndex, 0, weapons.Length - 1)];

        // Movement contract read by PlayerController.
        public bool OwnsAnimation { get; private set; }
        public bool BlocksMovement { get; private set; }
        public bool BlocksJump { get; private set; }
        public bool BlocksTurning { get; private set; }
        public bool SuspendGravity { get; private set; }
        public float MoveMultiplier { get; private set; } = 1f;
        public float? OverrideVelocityX { get; private set; }
        public bool IsActing => action != null;
        /// <summary>Skills keep going when hit (damage still applies, no stagger).</summary>
        public bool SuperArmor { get; private set; }

        public event System.Action WeaponChanged;
        public event System.Action<int> SkillUsed;

        PlayerController pc;
        Health health;
        HitFlash flash;
        bool windupTinted;
        SpriteAnimator anim;
        Rigidbody2D rb;
        Coroutine action;
        readonly float[,] readyAt = new float[3, 2];
        int combo;
        float lastAttackEnd = -9f;
        float nextAttackTime;
        float attackPressedAt = -9f;
        bool parryActive;
        bool parrySucceeded;
        Health parryAttacker;
        int parryIncoming;
        readonly List<Fx> loopingFx = new List<Fx>();
        readonly List<BeamFx> activeBeams = new List<BeamFx>();   // 스킬이 끊겨도 광선이 남지 않게

        void Awake()
        {
            pc = GetComponent<PlayerController>();
            health = GetComponent<Health>();
            rb = GetComponent<Rigidbody2D>();
            flash = GetComponent<HitFlash>();
            anim = pc.anim;
            weaponIndex = Mathf.Clamp(RunState.WeaponIndex, 0, weapons.Length - 1);
            health.Intercept = ParryIntercept;
        }

        void Update()
        {
            if (pc.IsDead || GameInput.Locked || Time.timeScale == 0f) return;

            if (GameInput.AttackPressed) attackPressedAt = Time.time;
            bool wantAttack = Time.time - attackPressedAt <= attackBufferTime;

            if (action != null) return;

            int sel = GameInput.WeaponSelectPressed;
            if (sel >= 0 && sel != weaponIndex && weapons[sel] != null)
            {
                Begin(SwapRoutine(sel));
                return;
            }
            if (wantAttack && Time.time >= nextAttackTime)
            {
                attackPressedAt = -9f;
                Begin(AttackRoutine());
                return;
            }
            if (GameInput.Skill1Pressed) TrySkill(0);
            else if (GameInput.Skill2Pressed) TrySkill(1);
        }

        // ---------------------------------------------------------------- cooldowns

        public float CooldownRemaining(int skill) => Mathf.Max(0f, readyAt[weaponIndex, skill] - Time.time);

        public float CooldownRatio(int skill)
        {
            float total = skill == 0 ? Weapon.skill1Cooldown : Weapon.skill2Cooldown;
            return total <= 0f ? 0f : Mathf.Clamp01(CooldownRemaining(skill) / total);
        }

        void TrySkill(int skill)
        {
            if (CooldownRemaining(skill) > 0f) return;
            IEnumerator routine = null;
            switch (Weapon.id)
            {
                case WeaponId.Sword: routine = skill == 0 ? SwordFlurry() : SwordMoonSlash(); break;
                case WeaponId.Bow: routine = skill == 0 ? BowArrowRain() : BowMoonBeam(); break;
                case WeaponId.GreatSword: routine = skill == 0 ? GreatSwordParry() : GreatSwordSlam(); break;
            }
            if (routine == null) return;
            readyAt[weaponIndex, skill] = Time.time + (skill == 0 ? Weapon.skill1Cooldown : Weapon.skill2Cooldown);
            SkillUsed?.Invoke(skill);
            SuperArmor = true;
            AudioHub.Sfx(GameAssets.I.sfxSkill, 0.7f);
            Begin(routine);
        }

        // ---------------------------------------------------------------- action plumbing

        void Begin(IEnumerator routine) => action = StartCoroutine(Run(routine));

        IEnumerator Run(IEnumerator routine)
        {
            yield return routine;
            End();
        }

        void End()
        {
            action = null;
            OwnsAnimation = false;
            BlocksMovement = BlocksJump = BlocksTurning = SuspendGravity = false;
            SuperArmor = false;
            MoveMultiplier = 1f;
            OverrideVelocityX = null;
            parryActive = false;
            health.Invulnerable = false;
            foreach (var b in activeBeams) if (b != null) b.Close(0.15f);
            activeBeams.Clear();
            if (windupTinted) { flash?.SetBaseColor(Color.white); windupTinted = false; }
        }

        /// <summary>Called when the player is hit or dies.</summary>
        public void Interrupt()
        {
            if (action != null) StopCoroutine(action);
            foreach (var fx in loopingFx) if (fx != null) fx.Stop(0.15f);
            loopingFx.Clear();
            End();
        }

        Vector2 Front(float x, float y) => (Vector2)transform.position + new Vector2(pc.FacingSign * x, y);

        static WaitForSeconds Wait(float s) => new WaitForSeconds(s);

        float TimeToFrame(string clip, int frame)
        {
            var c = anim.library.Get(clip);
            return c != null ? c.TimeUntilFrame(frame) : 0.1f;
        }

        float ClipLength(string clip) => anim.LengthOf(clip);

        // ---------------------------------------------------------------- skill FX scale (GameTuning.json → "skillFx")

        /// <summary>Visual size multiplier for E/Q skill effects (1.2 = 120%).</summary>
        static float FxS => GameTuning.Data.skillFx.scale;
        /// <summary>Hit-box multiplier for E/Q skills (kept separate so visuals can grow without changing balance).</summary>
        static float HbS => GameTuning.Data.skillFx.hitboxScale;

        static Fx SkillFx(string clip, Vector3 position, bool flipX = false, float scale = 1f, float rotation = 0f,
                          Color? color = null, int order = Fx.DefaultOrder, Transform parent = null, float lifetime = -1f)
            => Fx.Play(clip, position, flipX, scale * FxS, rotation, color, order, parent, lifetime);

        static void SkillFlash(Vector3 position, Color color, float radius, float intensity, float duration)
            => Fx.Flash(position, color, radius * FxS, intensity, duration);

        /// <summary>Projectile.Spawn with the skill scale. Its hitSize is multiplied by the spawn scale,
        /// so set it through <see cref="SkillHitSize"/> to keep the hit area independent of the visual.</summary>
        static Projectile SkillProjectile(string clip, Vector3 position, Vector2 velocity, int damage, int mask, float scale)
            => Projectile.Spawn(clip, position, velocity, damage, mask, scale * FxS);

        static Vector2 SkillHitSize(Vector2 size) => size * (HbS / FxS);

        void OnEnemyHit(Health target, Vector2 point, bool heavy)
        {
            Fx.Play("SwordHit", point, Random.value > 0.5f, heavy ? 0.9f : 0.6f, Random.Range(0f, 360f));
            AudioHub.Sfx(GameAssets.I.sfxHit, heavy ? 0.9f : 0.6f);
            HitStop.Do(heavy ? 0.07f : 0.035f);
            CameraRig.Shake(heavy ? 0.3f : 0.1f, 0.15f);
        }

        // ---------------------------------------------------------------- normal attack

        IEnumerator AttackRoutine()
        {
            var w = Weapon;
            if (Time.time - lastAttackEnd > 0.7f) combo = 0;
            OwnsAnimation = true;
            BlocksJump = true;
            BlocksTurning = true;
            MoveMultiplier = w.moveWhileAttacking;

            // Wind-up (기수 동작) before the swing — per weapon in GameTuning.json → "weapons"[].attackWindup
            var wt = GameTuning.ForWeapon(w.id);
            if (wt != null && wt.attackWindup > 0f && !(wt.windupFirstComboOnly && combo != 0))
            {
                anim.SetFrame(w.attackClip, wt.windupFrame);
                MoveMultiplier = wt.windupMoveMultiplier;
                for (float t0 = 0f; t0 < wt.attackWindup; t0 += Time.deltaTime)
                {
                    if (wt.windupTint && flash != null)
                    {
                        // Brightens toward the release so the timing is readable.
                        float k = Mathf.Clamp01(t0 / wt.attackWindup);
                        flash.SetBaseColor(Color.Lerp(Color.white, wt.windupColor, k * (0.6f + 0.4f * Mathf.PingPong(t0 * 10f, 1f))));
                        windupTinted = true;
                    }
                    yield return null;
                }
                if (windupTinted) { flash.SetBaseColor(Color.white); windupTinted = false; }
                MoveMultiplier = w.moveWhileAttacking;
            }

            anim.Play(w.attackClip, true);

            AudioHub.Sfx(w.id == WeaponId.GreatSword ? GameAssets.I.sfxHeavySwing : GameAssets.I.sfxSwing, 0.7f);
            var voices = GameAssets.I.voiceAttack;
            if (voices != null && voices.Length > 0 && Random.value < 0.25f) AudioHub.Sfx(voices[Random.Range(0, voices.Length)], 0.6f);

            if (pc.IsGrounded && w.lungeSpeed > 0f) OverrideVelocityX = pc.FacingSign * w.lungeSpeed;
            yield return Wait(TimeToFrame(w.attackClip, w.hitFrame));
            OverrideVelocityX = null;

            if (w.id == WeaponId.Bow) FireArrow(w);
            else MeleeStrike(w);

            nextAttackTime = Time.time + Mathf.Max(0.05f, w.cooldown - TimeToFrame(w.attackClip, w.hitFrame));
            float rest = ClipLength(w.attackClip) - TimeToFrame(w.attackClip, w.hitFrame);
            float t = 0f;
            while (t < rest)
            {
                // A buffered attack cancels the recovery frames into the next swing.
                if (t > rest * 0.4f && Time.time - attackPressedAt <= attackBufferTime && Time.time >= nextAttackTime) break;
                t += Time.deltaTime;
                yield return null;
            }
            combo = (combo + 1) % 3;
            lastAttackEnd = Time.time;
        }

        void MeleeStrike(WeaponData w)
        {
            bool heavy = w.id == WeaponId.GreatSword || combo == 2;
            int dmg = w.damage + (combo == 2 ? Mathf.RoundToInt(w.damage * 0.4f) : 0);
            Vector2 center = Front(w.hitOffset.x, w.hitOffset.y);
            var info = new DamageInfo { amount = dmg, origin = transform.position, knockback = w.knockback * (heavy ? 1.5f : 1f), heavy = heavy, source = gameObject };
            Combat.HitBox(center, w.hitSize, Layers.EnemyMask, info, null, (h, p) => OnEnemyHit(h, p, heavy));
            Combat.DebugBox(center, w.hitSize, Color.red);
            if (w.comboFx != null && w.comboFx.Length > 0)
            {
                string fx = w.comboFx[combo % w.comboFx.Length];
                Fx.Play(fx, Front(w.fxOffset.x, w.fxOffset.y), !pc.FacingRight, w.fxScale);
            }
            if (w.id == WeaponId.GreatSword) CameraRig.Shake(0.15f, 0.12f);
        }

        void FireArrow(WeaponData w)
        {
            AudioHub.Sfx(GameAssets.I.sfxBow, 0.8f);
            var p = Projectile.Spawn("Arrow", Front(0.9f, 1.05f), new Vector2(pc.FacingSign * 22f, 0f), w.damage, Layers.EnemyMask, 0.55f);
            if (p == null) return;
            p.lifetime = 0.9f;
            p.hitSize = new Vector2(2.0f, 0.5f);
            p.knockback = w.knockback;
            p.hitFx = "SwordHit";
            p.hitFxScale = 0.45f;
            p.hitSound = GameAssets.I.sfxHit;
            p.owner = gameObject;
        }

        // ---------------------------------------------------------------- swap

        IEnumerator SwapRoutine(int to)
        {
            string clip = $"Swap_{Weapon.id}_To_{weapons[to].id}";
            OwnsAnimation = true;
            BlocksJump = true;
            MoveMultiplier = 0.35f;
            anim.Play(clip, true);
            yield return Wait(TimeToFrame(clip, 2));
            weaponIndex = to;
            RunState.WeaponIndex = to;
            WeaponChanged?.Invoke();
            Fx.Flash(transform.position + Vector3.up, new Color(0.5f, 0.8f, 1f), 3f, 1f, 0.2f);
            yield return Wait(Mathf.Max(0f, ClipLength(clip) - TimeToFrame(clip, 2)));
        }

        // ---------------------------------------------------------------- Sword

        // E: 환영 월검 — ① 달빛 충전 → ② 빛 선 10줄로 연속 베기 → ③ X자 마무리 → ④ 파편
        // 레퍼런스(환영검 연속 타격)의 문법만 가져오고, 그림 없이 BeamFx(광선 셰이더)로 베기 선을 긋는다.
        static readonly Color SlashColor = new Color(0.85f, 0.95f, 1.6f, 1f);

        IEnumerator SwordFlurry()
        {
            var w = Weapon;
            OwnsAnimation = BlocksMovement = BlocksJump = BlocksTurning = true;
            SuspendGravity = !pc.IsGrounded;
            MoveMultiplier = 0f;
            Vector2 center = Front(1.8f, 1.1f);

            // ① 충전: 칼끝에 달빛이 모인다
            anim.SetFrame(w.attackClip, 0);
            MoonParticles.Gather(Front(0.6f, 1.1f), BeamChargeColor, 1.4f * FxS, 16, 0.18f);
            SkillFlash(Front(0.6f, 1.1f), BeamChargeColor, 2.5f, 1.2f, 0.18f);
            yield return Wait(0.18f);

            // ② 연속 베기: 타격마다 빛 선 한 줄이 적을 가른다 (방향을 번갈아)
            int hits = Mathf.Max(1, w.skill1Hits);
            float step = 0.63f / hits;
            float lineLength = 3.8f * FxS;
            for (int i = 0; i < hits; i++)
            {
                anim.SetFrame(w.attackClip, i % 3);

                float angle = (i % 2 == 0 ? 1f : -1f) * Random.Range(15f, 60f);
                if (!pc.FacingRight) angle = 180f - angle;   // 왼쪽을 볼 때는 좌우 반전
                Vector3 dir = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                Vector3 mid = (Vector3)center + new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(-0.5f, 0.5f)) * FxS;
                var line = BeamFx.Spawn(mid - dir * (lineLength * 0.5f), angle, lineLength, 0.22f * FxS, SlashColor, 69);
                if (line != null) line.Blink(0.16f);

                var info = new DamageInfo { amount = w.skill1Damage, origin = transform.position, knockback = 0.6f, source = gameObject };
                Combat.HitBox(center, new Vector2(3.2f, 2.6f) * HbS, Layers.EnemyMask, info, null, (h, p) =>
                {
                    SkillFx("SwordSpark", p, Random.value > 0.5f, 0.5f, Random.Range(0f, 360f), new Color(0.8f, 0.9f, 1f));
                    AudioHub.Sfx(GameAssets.I.sfxHit, 0.45f, 0.2f);
                });
                if (i % 2 == 0) AudioHub.Sfx(GameAssets.I.sfxSwing, 0.4f, 0.2f);
                CameraRig.Shake(0.07f, 0.08f);
                yield return Wait(step);
            }

            // ③ 마무리: X자 섬광 + 초승달 충격파 + 짧은 줌 펀치
            anim.Play(w.attackClip, true);
            BeamFx.Cross(center, 4.2f * FxS, 0.35f * FxS, SlashColor, 0.28f);
            ShockwaveFx.Spawn(center, pc.FacingRight ? 0f : 180f, 4f * FxS, SlashColor, 0.3f);
            ScreenFlash.Flash(new Color(0.85f, 0.92f, 1f), 0.25f, 0.12f);
            CameraRig.Punch(0.05f, 0.22f);
            CameraRig.Shake(0.2f, 0.15f);
            AudioHub.Sfx(GameAssets.I.sfxHeavySwing, 0.8f);

            // ④ 잔향: 달빛 파편이 흩어진다
            MoonParticles.Scatter(center, BeamChargeColor, 0.6f * FxS, 3.5f, 24, 0.5f);
            yield return Wait(0.18f);
        }

        // Q: moon slash wave travelling forward, hits each enemy several times, brief invulnerability
        IEnumerator SwordMoonSlash()
        {
            var w = Weapon;
            OwnsAnimation = BlocksMovement = BlocksJump = BlocksTurning = true;
            MoveMultiplier = 0f;
            health.GrantInvulnerability(0.5f);
            anim.Play(w.attackClip, true);
            yield return Wait(TimeToFrame(w.attackClip, 1));
            var p = SkillProjectile("MoonSlash", Front(1.2f, 1.1f), new Vector2(pc.FacingSign * 12f, 0f), w.skill2Damage, Layers.EnemyMask, 1.6f);
            if (p != null)
            {
                p.lifetime = 0.7f;
                p.pierce = true;
                p.hitsPerTarget = Mathf.Max(1, w.skill2Hits);
                p.tickInterval = 0.1f;
                p.hitSize = SkillHitSize(new Vector2(2.6f, 2.4f));
                p.knockback = 1f;
                p.heavy = true;
                p.stopOnGround = false;
                p.hitFx = "SwordHit";
                p.hitFxScale = 0.6f;
                p.hitSound = GameAssets.I.sfxHit;
                p.owner = gameObject;
            }
            SkillFlash(Front(1.5f, 1.1f), new Color(0.5f, 0.85f, 1f), 6f, 2f, 0.35f);
            CameraRig.Shake(0.25f, 0.2f);
            AudioHub.Sfx(GameAssets.I.sfxHeavySwing, 0.9f);
            yield return Wait(ClipLength(w.attackClip) - TimeToFrame(w.attackClip, 1) + 0.1f);
        }

        // ---------------------------------------------------------------- Bow

        // E: arrow rain on an area ahead for several seconds
        IEnumerator BowArrowRain()
        {
            var w = Weapon;
            OwnsAnimation = BlocksJump = BlocksTurning = true;
            MoveMultiplier = 0f;
            anim.Play(w.attackClip, true);
            yield return Wait(0.35f);
            AudioHub.Sfx(GameAssets.I.sfxBow, 0.9f);
            float groundY = pc.LastGroundY;
            Vector2 center = new Vector2(transform.position.x + pc.FacingSign * 3.2f, groundY);
            StartCoroutine(ArrowRainDamage(center, w));
            yield return Wait(0.15f);
        }

        IEnumerator ArrowRainDamage(Vector2 groundCenter, WeaponData w)
        {
            const float duration = 6f;
            var ring = SkillFx("MintRing", groundCenter + Vector2.up * 0.05f, false, 0.55f, 0f, null, 5, null, duration);
            var rain = SkillFx("ArrowRain", groundCenter + Vector2.up * 2.0f * FxS, false, 0.6f, 0f, new Color(1, 1, 1, 0.9f), Fx.DefaultOrder, null, duration);
            int hits = Mathf.Max(1, w.skill1Hits);
            float step = duration / hits;
            yield return Wait(0.15f);
            for (int i = 0; i < hits; i++)
            {
                var info = new DamageInfo { amount = w.skill1Damage, origin = groundCenter + Vector2.up * 4f, knockback = 0.2f, source = gameObject };
                Combat.HitBox(groundCenter + Vector2.up * 1.6f * HbS, new Vector2(4.2f, 3.6f) * HbS, Layers.EnemyMask, info, null,
                    (h, p) => SkillFx("SwordSpark", p, false, 0.35f, Random.Range(0f, 360f), new Color(0.6f, 1f, 0.85f)));
                yield return Wait(step);
            }
        }

        // Q: 만월 방출 — ① 조준 → ② 충전 → ③ 방출 → ④ 잔향
        // 레퍼런스의 리듬: 충전을 길게 끌고, 방출은 한 번에 터뜨리고, 잔향은 천천히 뺀다.
        // 시전 중에는 움직일 수 없고 무적 (기획서 활 스킬 2).
        static readonly Color BeamAimColor    = new Color(0.7f, 0.85f, 1f, 0.6f);
        static readonly Color BeamChargeColor = new Color(0.75f, 0.9f, 1f, 1f);
        static readonly Color BeamRingColor   = new Color(1.1f, 1.3f, 2f, 1f);     // 충전 고리: 더 밝게
        static readonly Color BeamColor       = new Color(0.85f, 0.95f, 1.8f, 1f);   // HDR (1 넘는 값 = Bloom에서 빛남)

        IEnumerator BowMoonBeam()
        {
            var w = Weapon;
            OwnsAnimation = BlocksMovement = BlocksJump = BlocksTurning = true;
            SuspendGravity = !pc.IsGrounded;
            MoveMultiplier = 0f;
            health.Invulnerable = true;   // End()에서 자동으로 풀림

            float dir = pc.FacingSign;
            float angle = dir > 0f ? 0f : 180f;
            Vector2 muzzle = Front(1.0f, 1.15f);   // 활 바로 앞
            float beamLength = 10f * HbS;   // 판정 상자 길이와 맞춤

            anim.SetFrame(w.attackClip, 1);
            var bow = SkillFx("BowAppear", Front(1.1f, 1.3f), !pc.FacingRight, 0.6f, 0f, new Color(0.75f, 0.9f, 1f));
            if (bow != null)
            {
                bow.SetMaterial(Fx.RecolorMaterial);   // 초록 그림 → 흑백 → 달빛색 (리컬러 Shader Graph)
                loopingFx.Add(bow);
            }

            // ① 조준: 가는 조준선이 앞으로 뻗는다
            var aim = BeamFx.Spawn(muzzle, angle, beamLength, 0.15f, BeamAimColor);
            if (aim != null) { activeBeams.Add(aim); aim.Open(0.12f); }
            yield return Wait(0.25f);

            // ② 충전: 입자가 활 앞으로 빨려들고, 큰 고리가 세 번 줄어든다
            MoonParticles.Gather(muzzle, BeamChargeColor, 3f * FxS, 32, 0.5f, 3);
            for (int i = 0; i < 3; i++)
            {
                ShockwaveFx.Spawn(muzzle, 0f, (3.6f - i * 0.6f) * FxS, BeamRingColor, 0.22f, reverse: true, sharpness: 0f);
                SkillFlash(muzzle, BeamChargeColor, 3f + i, 1.2f + 0.8f * i, 0.2f);
                CameraRig.Shake(0.03f + 0.03f * i, 0.15f);   // 모일수록 떨림이 커짐
                AudioHub.Sfx(GameAssets.I.sfxBow, 0.25f + 0.1f * i, 0.1f);
                yield return Wait(0.2f);
            }
            if (aim != null) aim.Close(0.06f);

            // ③ 방출: 섬광 + 줌 펀치 + X자 섬광 + 충격파, 광선이 열린다
            anim.SetFrame(w.attackClip, 2);
            ScreenFlash.Flash(new Color(0.85f, 0.92f, 1f), 0.4f, 0.18f);
            CameraRig.Punch(0.08f, 0.3f);
            CameraRig.Shake(0.35f, 0.25f);
            ShockwaveFx.Spawn(muzzle, angle, 6f * FxS, BeamColor, 0.35f);
            BeamFx.Cross(muzzle, 4.5f * FxS, 0.45f * FxS, BeamColor, 0.3f);
            var beam = BeamFx.Spawn(muzzle, angle, beamLength, 1.6f * FxS, BeamColor);
            if (beam != null) { activeBeams.Add(beam); beam.Open(0.08f); }
            AudioHub.Sfx(GameAssets.I.sfxHeavySwing, 1f);

            const float holdTime = 1.6f;
            int hits = Mathf.Max(1, w.skill2Hits);
            float step = holdTime / hits;
            for (int i = 0; i < hits; i++)
            {
                if (beam != null) beam.Width = 0.85f + 0.15f * Random.value;   // 광선이 살짝 출렁임
                var info = new DamageInfo { amount = w.skill2Damage, origin = transform.position, knockback = 0.8f, source = gameObject };
                Combat.HitBox(Front(4.8f * HbS, 1.1f), new Vector2(8.5f, 2.8f) * HbS, Layers.EnemyMask, info, null,
                    (h, p) => SkillFx("SwordHit", p, false, 0.5f, Random.Range(0f, 360f), new Color(0.75f, 0.9f, 1f)));
                AudioHub.Sfx(GameAssets.I.sfxBow, 0.4f, 0.15f);
                CameraRig.Shake(0.06f, 0.08f);
                SkillFlash(muzzle, BeamColor, 4f, 1.4f, 0.1f);
                yield return Wait(step);
            }

            // ④ 잔향: 광선이 닫히고 달빛 파편이 흩어진다
            if (beam != null) beam.Close(0.25f);
            MoonParticles.Scatter((Vector3)muzzle + Vector3.right * dir * beamLength * 0.4f, BeamChargeColor, 1.2f, 3f, 30, 0.6f);
            anim.SetFrame(w.attackClip, 3);
            yield return Wait(0.3f);
        }

        // ---------------------------------------------------------------- Great sword

        // E: parry window. A blocked hit triggers a doubled counter strike.
        // Success: +HP (counterHeal) and the cooldown is reset. Miss: full cooldown (7 s).
        IEnumerator GreatSwordParry()
        {
            var w = Weapon;
            int slot = weaponIndex;
            OwnsAnimation = BlocksMovement = BlocksJump = BlocksTurning = true;
            MoveMultiplier = 0f;
            anim.SetFrame(w.attackClip, 0);
            var glint = SkillFx("CrossWave", Front(0.5f, 1.2f), false, 0.5f, 0f, new Color(0.8f, 0.9f, 1f, 0.8f));
            parryActive = true;
            parrySucceeded = false;
            float until = Time.time + 0.5f;
            while (Time.time < until && !parrySucceeded) yield return null;
            parryActive = false;
            if (!parrySucceeded)
            {
                // miss: the full cooldown set in TrySkill stays
                yield return Wait(0.25f);
                yield break;
            }

            // success: heal and reset the cooldown
            readyAt[slot, 0] = Time.time;
            if (counterHeal > 0 && !health.IsDead)
            {
                health.Heal(counterHeal);
                HealAbsorbFx.Play(transform, Vector3.up * 1.1f);   // 초록 입자가 몸으로 빨려 들어옴
                Fx.Flash(transform.position + Vector3.up, new Color(0.45f, 1f, 0.6f), 4f, 1.6f, 0.4f);
                SkillFx("CrossWave", transform.position + Vector3.up * 1.1f, false, 0.6f, 0f, new Color(0.55f, 1f, 0.65f, 0.85f));
            }

            // Counter attack
            health.GrantInvulnerability(0.6f);
            // (순간 정지는 ParryFeedback이 이미 했으므로 HitStop은 쓰지 않음)
            SkillFlash(transform.position + Vector3.up, Color.white, 6f, 2.5f, 0.3f);
            anim.Play(w.attackClip, true);
            yield return Wait(TimeToFrame(w.attackClip, 2));
            Vector2 at = parryAttacker != null ? (Vector2)parryAttacker.transform.position + Vector2.up * 1f : Front(1.6f, 1.1f);
            SkillFx("CrossWave", at, false, 1.3f);
            int dmg = Mathf.Max(60, parryIncoming * 2 + w.damage);
            var info = new DamageInfo { amount = dmg, origin = transform.position, knockback = 6f, heavy = true, source = gameObject };
            Combat.HitCircle(at, 2.2f * HbS, Layers.EnemyMask, info, null, (h, p) => OnEnemyHit(h, p, true));
            CameraRig.Shake(0.4f, 0.25f);
            AudioHub.Sfx(GameAssets.I.sfxHeavySwing, 1f);
            yield return Wait(0.25f);
        }

        bool ParryIntercept(ref DamageInfo info)
        {
            if (!parryActive) return false;
            parrySucceeded = true;
            parryIncoming = info.amount;
            parryAttacker = info.source != null ? info.source.GetComponentInParent<Health>() : null;
            Vector2 blockPoint = (Vector2)transform.position + new Vector2(pc.FacingSign * 0.6f, 1.2f);
            SkillFx("SwordHit", blockPoint, false, 0.9f);
            AudioHub.Sfx(GameAssets.I.sfxHit, 1f);
            ParryFeedback.Play(blockPoint, pc.FacingSign);   // 성공 순간 연출: 정지 → 슬로우, 섬광, 줌 펀치
            return true;
        }

        // Q: leap and slam the ground, launching enemies (3 hits)
        IEnumerator GreatSwordSlam()
        {
            var w = Weapon;
            OwnsAnimation = BlocksJump = BlocksTurning = true;
            MoveMultiplier = 0.2f;
            health.Invulnerable = true;
            anim.SetFrame(w.attackClip, 1);
            rb.linearVelocity = new Vector2(rb.linearVelocity.x, 9f);
            yield return Wait(0.28f);
            BlocksMovement = true;
            MoveMultiplier = 0f;
            float t = 0f;
            while (!pc.IsGrounded && t < 0.8f)
            {
                rb.linearVelocity = new Vector2(0f, -26f);
                t += Time.deltaTime;
                yield return null;
            }
            anim.Play(w.attackClip, true);
            anim.SetFrame(w.attackClip, 3);
            Vector2 ground = new Vector2(transform.position.x, transform.position.y);
            SkillFx("GreatSlam", ground + new Vector2(pc.FacingSign * 1.2f, 1.0f) * FxS, !pc.FacingRight, 1.4f);
            SkillFlash(ground + Vector2.up, new Color(0.5f, 0.75f, 1f), 7f, 2.5f, 0.4f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 0.9f);
            CameraRig.Shake(0.6f, 0.35f);
            int hits = Mathf.Max(1, w.skill2Hits);
            var already = new HashSet<Health>();
            for (int i = 0; i < hits; i++)
            {
                already.Clear();
                var info = new DamageInfo { amount = w.skill2Damage, origin = ground, knockback = 2f, launch = 1.5f, heavy = true, source = gameObject };
                Combat.HitCircle(ground + Vector2.up * 0.8f, 4f * HbS, Layers.EnemyMask, info, already, (h, p) => OnEnemyHit(h, p, true));
                yield return Wait(0.12f);
            }
            health.Invulnerable = false;
            yield return Wait(0.2f);
        }

        void OnDrawGizmosSelected()
        {
            if (weapons == null || weapons.Length == 0 || weapons[0] == null) return;
            var w = Weapon;
            Gizmos.color = Color.red;
            float sign = Application.isPlaying && pc != null ? pc.FacingSign : 1f;
            Gizmos.DrawWireCube(transform.position + new Vector3(sign * w.hitOffset.x, w.hitOffset.y), w.hitSize);
        }
    }
}
