using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using static Yowol.LanternTuning;

namespace Yowol
{
    /// <summary>
    /// Chapter 1 boss "혼돈" (사흉). Patterns follow the design document plus the original team's chain idea:
    ///  1. Laser rain   - telegraph lines over the map (always one on the player), then vertical lasers.
    ///  2. Fire throw   - three flames thrown forward; each landing spot burns for 3 s.
    ///  3. Homing flame - flames chase the player in the air and explode; they can be destroyed by attacks.
    ///  4. Chain strike - warning line, then a chain shoots through the player's position. The last chain of a
    ///                    barrage is a purple skull chain that stays embedded: hitting it fills the groggy gauge
    ///                    (3 hits, then 5). Groggy = the boss falls to the ground and takes extra damage.
    ///  5. Altar gimmick (after the 2nd groggy or at 30% HP): destroy both altars before the timer ends,
    ///                    otherwise "탐식" kills the player instantly.
    /// Enrage (phase 1, 50% HP): faster, more lasers / flames / chains. (광폭화 - not a separate phase)
    ///
    /// PHASE 2 (각성) starts when phase 1 HP reaches 0:
    ///  - short cutscene (stills in Resources/Boss/Phase2/Cutscene), new body sprite, HP x2.5, damage x1.5,
    ///    red aura on every skill, red film over the view, enraged pattern variants from the start.
    ///  - the altar gimmick is replaced by "탐식의 레이저" every 15 s: the guide (잿빛의 불) explains it at the
    ///    top of the screen and names the safe zone in red (왼쪽 / 중앙 / 오른쪽). Small lasers are only a threat;
    ///    5 s later the big lasers hit every other zone and kill the player instantly.
    ///    No skull chain and no summons while it is being cast.
    /// </summary>
    // 기존 public class BossWitch : EnemyBase
    public partial class BossWitch : EnemyBase
    {
        [Header("Arena")]
        public float arenaMinX = -8f;
        public float arenaMaxX = 8f;
        public float groundY = 0f;
        public float hoverHeight = 2.6f;
        [Tooltip("Pivot height above the ground when the boss stands on the floor (groggy).")]
        public float standingHeight = 3.1f;

        [Header("Tuning")]
        public string bossName = "혼돈";
        public float moveSpeed = 2.4f;
        public float patternGap = 1.3f;
        public int laserDamage = 24;
        public int fireHitDamage = 16;
        public int floorTickDamage = 6;
        public int homingDamage = 20;
        public int chainDamage = 14;
        public Color soulColor = new Color(0.62f, 0.4f, 1f);

        [Header("Groggy / gimmick")]
        public int firstGroggyHits = 3;
        public int secondGroggyHits = 5;
        public float groggyDuration = 5f;
        public float groggyDamageMultiplier = 1.5f;
        public float gimmickTime = 15f;
        public int altarHp = 260;

        [Header("Phase 2 (각성)")]
        public string phase2Name = "각성한 혼돈";
        [Tooltip("Phase 2 max HP = phase 1 max HP x this")]
        public float phase2HpMultiplier = 2.5f;
        [Tooltip("Every boss skill deals this much more damage in phase 2")]
        public float phase2DamageMultiplier = 1.5f;
        [Tooltip("Phase 2 starts with the faster / denser (enraged) version of every pattern")]
        public bool phase2UsesEnragedPatterns = true;
        public Color phase2Color = new Color(1f, 0.16f, 0.2f);
        public Color phase2AuraColor = new Color(1f, 0.1f, 0.12f, 0.55f);
        [Range(0f, 1f)] public float enrageFilmStrength = 1f;

        [Header("Phase 2 - 탐식의 레이저 (instant kill)")]
        [Tooltip("Seconds between two casts (cast start to cast start)")]
        public float ultInterval = 15f;
        [Tooltip("Seconds between the guide's message / small lasers and the big lasers")]
        public float ultWarnTime = 5f;
        [Tooltip("How long the big lasers stay deadly")]
        public float ultDeadlyTime = 1.1f;
        [Tooltip("Small (threat-only) lasers spawned per second while the boss charges")]
        public float ultSmallLasersPerSecond = 7f;
        [Tooltip("{0} = the safe direction, written in red")]
        [TextArea] public string ultGuideText = "창조자님, 혼돈이 탐식의 힘을 모으고 있어요! {0}으로 숨으세요! 작은 빛줄기는 겁주기일 뿐이에요. 거대한 레이저가 곧 쏟아져요!";
        public string[] ultDirectionNames = { "왼쪽", "중앙", "오른쪽" };
        public string ultDirectionColor = "#FF2B2B";

        [Header("Phase 2 - transition cutscene")]
        [Tooltip("Sprites inside a Resources folder (no extension), shown in order")]
        public string[] cutsceneStills =
        {
            "Boss/Phase2/Cutscene/01_Phase1_Defeat",
            "Boss/Phase2/Cutscene/02_Fallen",
            "Boss/Phase2/Cutscene/03_Sowol_Exhales",
            "Boss/Phase2/Cutscene/04_Ember_Rekindles",
            "Boss/Phase2/Cutscene/05_Phase2_Awakening",
        };
        [TextArea] public string[] cutsceneCaptions = { "", "혼돈이 무너졌다.", "\"...끝, 났어.\"", "꺼진 줄 알았던 불씨가 다시 타오른다.", "혼돈 - 각성" };
        public float cutsceneSecondsPerImage = 1.8f;
        [Tooltip("Guide line (no pause) right after the awakening. Empty = none")]
        [TextArea] public string phase2GuideText = "혼돈이 각성했어요! 이제 15초마다 탐식의 레이저가 쏟아져요. 제가 외치는 <color=#FF2B2B>방향</color>으로 꼭 피하세요!";

        /// <summary>1 = normal fight (with the 50% enrage and the altar gimmick), 2 = awakened.</summary>
        public int Phase { get; private set; } = 1;
        /// <summary>Faster / denser pattern variants (phase 1 below 50% HP, and phase 2).</summary>
        public bool Enraged { get; private set; }
        public bool Started { get; private set; }
        public bool Groggy { get; private set; }
        public Health HealthComponent => health;

        public event System.Action Defeated;

        Light2D aura;
        float hoverPhase;
        float targetX;
        bool busy;
        bool gimmickActive, gimmickDone;
        int groggyCount, chainHits;
        Coroutine brain;
        GameObject activeSpecial;
        readonly List<GameObject> transient = new List<GameObject>();
        readonly List<GameObject> summons = new List<GameObject>();
        readonly List<GameObject> altars = new List<GameObject>();
        readonly List<HomingFlame> flames = new List<HomingFlame>();
        readonly List<GameObject> thrown = new List<GameObject>();   // fire-throw flames in flight

        // phase 2
        bool transitioning, ultActive;
        float nextUltAt;
        float auraBaseRadius = 5f;
        SpriteAura bodyAura;

        int RequiredHits => groggyCount == 0 ? firstGroggyHits : secondGroggyHits;

        /// <summary>Skill damage, x1.5 in phase 2.</summary>
        int Dmg(int amount) => Phase >= 2 ? Mathf.RoundToInt(amount * phase2DamageMultiplier) : amount;

        Color TelegraphColor => Phase >= 2 ? new Color(1f, 0.55f, 0.6f, 0.9f) : new Color(1f, 0.75f, 1f, 0.9f);

        protected override void Awake()
        {
            base.Awake();
            knockbackResist = 1f;
            rb.gravityScale = 0f;
            aura = GetComponentInChildren<Light2D>();
            if (aura != null) auraBaseRadius = aura.pointLightOuterRadius;
            targetX = transform.position.x;
            health.damageNumberOffset = new Vector2(0f, 0.6f);
            health.Intercept = (ref DamageInfo info) =>
            {
                if (Groggy) { info.amount = Mathf.RoundToInt(info.amount * groggyDamageMultiplier); info.heavy = true; }
                return false;
            };
        }

        public void Begin()
        {
            if (Started) return;
            Started = true;
            brain = StartCoroutine(Brain(true));
        }

        void Update()
        {
            if (dead) return;
            hoverPhase += Time.deltaTime;
            if (aura != null)
            {
                if (ultActive)
                {
                    // 탐식의 레이저: the boss bursts with power - huge, flickering red aura
                    aura.intensity = 3.4f + Mathf.Sin(hoverPhase * 11f) * 0.9f;
                    aura.pointLightOuterRadius = Mathf.Lerp(aura.pointLightOuterRadius, auraBaseRadius * 2.6f, Time.deltaTime * 4f);
                }
                else
                {
                    aura.intensity = gimmickActive ? 2.4f + Mathf.Sin(hoverPhase * 9f) * 0.6f
                                   : (Enraged ? 1.6f : 1.1f) + Mathf.Sin(hoverPhase * 3f) * 0.25f;
                    aura.pointLightOuterRadius = Mathf.Lerp(aura.pointLightOuterRadius, auraBaseRadius, Time.deltaTime * 3f);
                }
            }
            if (!busy && !Groggy && Player != null && Started) FaceToward(Player.position);
        }

        void FixedUpdate()
        {
            if (dead || busy || Groggy || gimmickActive) return;
            float y = groundY + hoverHeight + Mathf.Sin(hoverPhase * 1.6f) * 0.35f;
            float x = Mathf.MoveTowards(transform.position.x, targetX, moveSpeed * (Enraged ? 1.4f : 1f) * Time.fixedDeltaTime);
            rb.MovePosition(new Vector2(x, Mathf.Lerp(transform.position.y, y, 0.08f)));
            ContactDamage(new Vector2(1.6f, 2.6f), new Vector2(0f, -1.3f));
        }

        // ================================================================ brain

        IEnumerator Brain(bool intro)
        {
            anim.Play("Boss_Float");
            if (intro) yield return new WaitForSeconds(1.0f);
            int last = -1;
            while (!dead)
            {
                if (Phase == 1 && !Enraged && health.Ratio <= 0.5f) yield return EnterEnrage();
                if (Phase == 1 && !gimmickDone && (groggyCount >= 2 || health.Ratio <= 0.3f))
                {
                    busy = true;
                    yield return AltarGimmick();
                    busy = false;
                    continue;
                }
                if (UltDue)
                {
                    busy = true;
                    yield return DevourLaser();
                    busy = false;
                    anim.Play("Boss_Float");
                    continue;
                }
                PickPosition();
                float gap = patternGap * (Enraged ? 0.7f : 1f);
                for (float g = 0f; g < gap && !UltDue; g += Time.deltaTime) yield return null;
                if (UltDue) continue;
                if (dead || !PlayerAlive) { yield return null; continue; }

                int pick;
                do
                {
                    pick = PickPattern();
                } while (pick == last && Random.value < T.repeatAvoidChance); // 고친부분
                last = pick;

                busy = true;
                switch (pick)
                {
                    case 0: yield return LaserRain(); break;
                    case 1: yield return FireThrow(); break;
                    case 2: yield return HomingFlames(); break;
                    case 3: yield return ChainBarrage(); break;
                }
                busy = false;
                anim.Play("Boss_Float");
            }
        }

        void Interrupt()
        {
            if (brain != null) StopCoroutine(brain);
            brain = null;
            foreach (var t in transient) if (t != null) Destroy(t);
            transient.Clear();
            busy = false;
        }

        static BossTuning T => GameTuning.Data.boss; // 등불과 같은 방식

        // 비중에 따라 패턴 번호(0~3)를 하나 고른다.
        int PickPattern()
        {
            // 유도 화염은 이미 3개 이상 떠 있으면 후보에서 뺀다 (원래 규칙 유지)
            float[] w = { T.laserWeight, T.fireWeight,
                flames.Count < 3 ? T.homingWeight : 0f, T.chainWeight };

            float total = 0f;
            foreach (float x in w) total += x;
            if (total <= 0f) return 0; // 전부 0이면 레이저로

            float r = Random.value * total; // 0~ 합계 사이 랜덤
            for (int i = 0; i < w.Length; i++)
            {
                if (r < w[i]) return i; // 이 구간에 걸렸으면 당첨
                r -= w[i];      // 아니면 다음 구간으로
            }
            return w.Length - 1;
        }

        void PickPosition()
        {
            if (Player == null) return;
            float px = Player.position.x;
            float side = Random.value > 0.5f ? 1f : -1f;
            float x = px + side * Random.Range(3.5f, 5.5f);
            if (x < arenaMinX + 1.5f || x > arenaMaxX - 1.5f) x = px - side * Random.Range(3.5f, 5.5f);
            targetX = Mathf.Clamp(x, arenaMinX + 1.5f, arenaMaxX - 1.5f);
        }

        bool UltDue => Phase >= 2 && !ultActive && !transitioning && !dead && PlayerAlive && Time.time >= nextUltAt;

        IEnumerator EnterEnrage()
        {
            Enraged = true;
            busy = true;
            GameUI.Instance?.ShowWarning("혼돈이 광폭해집니다 - 공격이 거세집니다");
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 1f);
            Fx.Flash(transform.position, soulColor, 12f, 3f, 0.8f);
            CameraRig.Shake(0.5f, 0.6f);
            anim.Play("Boss_Cast", true);
            yield return new WaitForSeconds(1.2f);
            busy = false;
        }

        // ================================================================ helpers

        Vector2 PlayerCenter => Player != null ? (Vector2)Player.position + Vector2.up * 0.9f : (Vector2)transform.position;

        bool HitPlayer(int amount, Vector2 origin, float knockback, bool heavy)
        {
            var pc = PlayerController.Instance;
            if (pc == null || pc.IsDead) return false;
            return pc.Health.TakeDamage(new DamageInfo { amount = Dmg(amount), origin = origin, knockback = knockback, heavy = heavy, source = gameObject });
        }

        /// <summary>Fx.Play for boss skills: in phase 2 every effect gets a red aura.</summary>
        Fx PlayFx(string clip, Vector3 position, bool flipX = false, float scale = 1f, float rotation = 0f, Color? color = null,
                  int order = Fx.DefaultOrder, Transform parent = null, float lifetime = -1f, float speed = 1f)
        {
            var fx = Fx.Play(clip, position, flipX, scale, rotation, color, order, parent, lifetime, speed);
            if (fx != null && Phase >= 2) RedAura(fx.GetComponent<SpriteRenderer>());
            return fx;
        }

        void RedAura(SpriteRenderer sr, float scale = 1.22f)
        {
            if (sr != null) SpriteAura.Attach(sr, phase2AuraColor, scale, 7f);
        }

        static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * t);
        }

        Vector2 Hand => (Vector2)transform.position + new Vector2(FacingRight ? 0.9f : -0.9f, -1.1f);

        // ================================================================ 1. laser rain

        IEnumerator LaserRain()
        {
            anim.Play("Boss_Cast", true);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 0.8f);
            int waves = Enraged ? 2 : 1;
            float spacing = Enraged ? 3.0f : 3.6f;
            float offset = 0f;
            for (int w = 0; w < waves; w++)
            {
                var xs = new List<float>();
                float px = Mathf.Clamp(PlayerCenter.x, arenaMinX + 0.5f, arenaMaxX - 0.5f) + offset;
                for (float x = px; x <= arenaMaxX - 0.3f; x += spacing) xs.Add(x);
                for (float x = px - spacing; x >= arenaMinX + 0.3f; x -= spacing) xs.Add(x);
                float tele = Enraged ? 0.75f : 0.95f;
                foreach (var x in xs)
                {
                    var t = PlayFx("LaserTelegraph", new Vector3(x, groundY), false, 1.12f, 0f, TelegraphColor, Fx.DefaultOrder - 5, null, tele);
                    if (t != null) transient.Add(t.gameObject);
                }
                yield return new WaitForSeconds(tele);
                AudioHub.Sfx(GameAssets.I.sfxBossBeam, 1f);
                CameraRig.Shake(0.3f, 0.35f);
                foreach (var x in xs) StartCoroutine(LaserColumn(x));
                yield return new WaitForSeconds(0.55f);
                offset = spacing * 0.5f;
            }
            yield return new WaitForSeconds(0.6f);
        }

        IEnumerator LaserColumn(float x)
        {
            var fx = PlayFx("LaserStart", new Vector3(x, groundY), false, 1f, 0f, null, Fx.DefaultOrder, null, 1.5f);
            if (fx == null) yield break;
            fx.transform.localScale = new Vector3(0.6f, 1.08f, 1f);
            var a = fx.GetComponent<SpriteAnimator>();
            var glow = fx.gameObject.AddComponent<Light2D>();
            glow.lightType = Light2D.LightType.Point; glow.color = soulColor; glow.intensity = 1.5f; glow.pointLightOuterRadius = 3.5f;
            yield return new WaitForSeconds(a.LengthOf("LaserStart") * 0.6f);
            a.Play("LaserLoop", true);
            bool hit = false;
            for (float t = 0; t < 0.55f; t += Time.deltaTime)
            {
                var p = PlayerCenter;
                if (!hit && Mathf.Abs(p.x - x) < 0.75f && p.y < groundY + 10f)
                    hit = HitPlayer(laserDamage, new Vector2(x, p.y), 4f, true);
                yield return null;
            }
            if (fx != null) { a.Play("LaserEnd", true); glow.intensity = 0.6f; }
        }

        // ================================================================ 2. fire throw

        IEnumerator FireThrow()
        {
            if (Player != null) FaceToward(Player.position);
            anim.Play("Boss_Cast", true);
            float dir = FacingRight ? 1f : -1f;
            float px = PlayerCenter.x;
            for (int i = 0; i < 3; i++)
            {
                float tx = Mathf.Clamp(px + dir * (i - 1) * 2.4f + Random.Range(-0.4f, 0.4f), arenaMinX + 0.8f, arenaMaxX - 0.8f);
                StartCoroutine(ThrownFlame(Hand, tx));
                AudioHub.Sfx(GameAssets.I.sfxSwing, 0.6f, 0.2f);
                yield return new WaitForSeconds(Enraged ? 0.25f : 0.35f);
            }
            yield return new WaitForSeconds(0.8f);
        }

        IEnumerator ThrownFlame(Vector2 from, float tx)
        {
            var flame = PlayFx("FireFlame", from, false, 0.75f, 0f, null, Fx.DefaultOrder + 2, null, 5f);
            if (flame == null) yield break;
            thrown.Add(flame.gameObject);
            Vector2 to = new Vector2(tx, groundY + 0.3f);
            float dur = 0.65f, h = 3f;
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                if (flame == null) yield break;
                float k = t / dur;
                flame.transform.position = Vector2.Lerp(from, to, k) + Vector2.up * (4f * h * k * (1f - k));
                yield return null;
            }
            thrown.Remove(flame != null ? flame.gameObject : null);
            if (flame != null) Destroy(flame.gameObject);
            PlayFx("FireBoom", new Vector3(tx, groundY), false, 0.75f);
            PlayFx("FireDust", new Vector3(tx, groundY), false, 0.8f);
            Fx.Flash(new Vector3(tx, groundY + 0.8f), soulColor, 4f, 2f, 0.35f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 0.6f, 0.2f);
            CameraRig.Shake(0.2f, 0.15f);
            var p = PlayerCenter;
            if (Mathf.Abs(p.x - tx) < 1.3f && p.y < groundY + 2.4f) HitPlayer(fireHitDamage, new Vector2(tx, groundY), 5f, true);
            StartCoroutine(FireFloor(tx));
        }

        IEnumerator FireFloor(float x)
        {
            const float burn = 3f;
            var fx = PlayFx("FireFloorStart", new Vector3(x, groundY + 0.02f), false, 0.8f, 0f, null, 15, null, burn + 1.1f);
            if (fx == null) yield break;
            var a = fx.GetComponent<SpriteAnimator>();
            var light = fx.gameObject.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point; light.color = soulColor; light.intensity = 1f; light.pointLightOuterRadius = 2.5f;
            yield return new WaitForSeconds(a.LengthOf("FireFloorStart"));
            if (fx == null) yield break;
            a.Play("FireFloorLoop", true);
            float tick = 0f;
            for (float t = 0; t < burn; t += Time.deltaTime)
            {
                tick -= Time.deltaTime;
                var p = PlayerCenter;
                if (tick <= 0f && Mathf.Abs(p.x - x) < 1.15f && p.y < groundY + 1.4f)
                {
                    var pc = PlayerController.Instance;
                    if (pc != null && !pc.IsDead)
                        pc.Health.TakeDamage(new DamageInfo { amount = Dmg(floorTickDamage), origin = new Vector2(x, groundY), knockback = 1.5f, source = gameObject });
                    tick = 0.5f;
                }
                yield return null;
            }
            if (fx != null) { a.Play("FireFloorEnd", true); light.intensity = 0.4f; }
        }

        // ================================================================ 3. homing flames

        IEnumerator HomingFlames()
        {
            anim.Play("Boss_Cast", true);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 0.8f);
            int count = Enraged ? 3 : 2;
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * (0.2f + 0.6f * i / Mathf.Max(1, count - 1));
                Vector2 pos = (Vector2)transform.position + new Vector2(Mathf.Cos(a) * 2f, Mathf.Sin(a) * 1.2f - 0.4f);
                var hf = HomingFlame.Spawn(pos, this, Dmg(homingDamage), Enraged ? 3.3f : 2.6f, Enraged ? 4f : 4.5f, soulColor);
                if (Phase >= 2) RedAura(hf.GetComponent<SpriteRenderer>(), 1.3f);
                flames.Add(hf);
                yield return new WaitForSeconds(0.25f);
            }
            flames.RemoveAll(f => f == null);
            yield return new WaitForSeconds(0.7f);
        }

        internal void ForgetFlame(HomingFlame f) => flames.Remove(f);

        // ================================================================ 4. chain strike

        IEnumerator ChainBarrage()
        {
            anim.Play("Boss_Cast", true);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 0.7f);
            int n = Enraged ? 4 : 3;
            for (int i = 0; i < n; i++)
            {
                if (!PlayerAlive) break;
                Vector2[] origins =
                {
                    new Vector2(arenaMinX + 0.6f, groundY + 9.5f),
                    new Vector2(arenaMaxX - 0.6f, groundY + 9.5f),
                    new Vector2(Mathf.Lerp(arenaMinX, arenaMaxX, Random.Range(0.25f, 0.75f)), groundY + 10.5f),
                    Hand,
                };
                Vector2 origin = origins[Random.Range(0, origins.Length)];
                Vector2 target = PlayerCenter;
                target.y = Mathf.Max(target.y, groundY + 0.5f);
                bool special = i == n - 1 && activeSpecial == null && !Groggy && !ultActive;
                yield return ChainStrike(origin, target, special);
                yield return new WaitForSeconds(Enraged ? 0.15f : 0.3f);
            }
            yield return new WaitForSeconds(0.5f);
        }

        IEnumerator ChainStrike(Vector2 origin, Vector2 target, bool special)
        {
            Vector2 dir = (target - origin).normalized;
            float len = dir.y < -0.05f ? (origin.y - groundY) / -dir.y : 30f;
            len = Mathf.Min(len, 30f);
            float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg;
            Vector2 end = origin + dir * len;

            // warning line
            var warn = new GameObject("ChainWarning");
            transient.Add(warn);
            warn.transform.position = origin + dir * (len * 0.5f);
            warn.transform.rotation = Quaternion.Euler(0, 0, angle);
            var wsr = warn.AddComponent<SpriteRenderer>();
            wsr.sprite = GameAssets.I.white;
            wsr.sharedMaterial = GameAssets.I.unlitSprite;
            wsr.sortingOrder = Fx.DefaultOrder - 3;
            Color wc = special ? new Color(0.75f, 0.35f, 1f) : new Color(1f, 0.15f, 0.25f);
            float tele = Enraged ? 0.42f : 0.55f;
            for (float t = 0; t < tele; t += Time.deltaTime)
            {
                float pulse = 0.35f + 0.45f * Mathf.PingPong(t * 8f, 1f);
                wsr.color = new Color(wc.r, wc.g, wc.b, pulse);
                warn.transform.localScale = new Vector3(len, Mathf.Lerp(0.03f, 0.09f, t / tele), 1f);
                yield return null;
            }
            Destroy(warn);
            transient.Remove(warn);

            // chain
            var chain = BuildChain(origin, angle, special, out var links, out var tip, out var col);
            transient.Add(chain);
            AudioHub.Sfx(GameAssets.I.sfxHeavySwing, 0.8f, 0.15f);
            bool hit = false;
            const float extend = 0.13f;
            for (float t = 0; t <= extend; t += Time.deltaTime)
            {
                SetChainLength(links, tip, col, len * Mathf.Clamp01(t / extend));
                Vector2 cur = origin + dir * (len * Mathf.Clamp01(t / extend));
                if (!hit && SegmentDistance(PlayerCenter, origin, cur) < 0.5f)
                    hit = HitPlayer(chainDamage, cur - dir, 5f, true);
                yield return null;
            }
            SetChainLength(links, tip, col, len);
            PlayFx("FireDust", new Vector3(end.x, groundY), false, 0.7f);
            PlayFx("SwordSpark", end, false, 0.6f, Random.Range(0f, 360f), special ? soulColor : Color.white);
            CameraRig.Shake(special ? 0.35f : 0.22f, 0.18f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 0.45f, 0.2f);

            if (special)
            {
                transient.Remove(chain);
                activeSpecial = chain;
                StartCoroutine(SpecialChainLife(chain, links, tip, col, len));
                yield break;
            }
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                if (!hit && SegmentDistance(PlayerCenter, origin, end) < 0.45f) hit = HitPlayer(chainDamage, end - dir, 4f, false);
                yield return null;
            }
            yield return RetractChain(chain, links, tip, col, len, 0.15f);
            transient.Remove(chain);
        }

        GameObject BuildChain(Vector2 origin, float angle, bool special, out SpriteRenderer links, out Transform tip, out BoxCollider2D col)
        {
            var a = GameAssets.I;
            var root = new GameObject(special ? "SkullChain" : "Chain");
            root.transform.position = origin;
            root.transform.rotation = Quaternion.Euler(0, 0, angle);
            var lgo = new GameObject("Links");
            lgo.transform.SetParent(root.transform, false);
            links = lgo.AddComponent<SpriteRenderer>();
            links.sprite = special ? a.specialChain : a.chainLink;
            links.sharedMaterial = special ? a.unlitSprite : a.litSprite;
            links.drawMode = SpriteDrawMode.Tiled;
            links.tileMode = SpriteTileMode.Continuous;
            links.sortingOrder = Fx.DefaultOrder - 2;
            float thick = links.sprite != null ? links.sprite.bounds.size.y : 0.8f;
            links.size = new Vector2(0.01f, thick);
            tip = null;
            if (!special && a.chainTip != null)
            {
                var tg = new GameObject("Tip");
                tg.transform.SetParent(root.transform, false);
                var tsr = tg.AddComponent<SpriteRenderer>();
                tsr.sprite = a.chainTip; tsr.flipX = true; tsr.sharedMaterial = a.litSprite; tsr.sortingOrder = Fx.DefaultOrder - 1;
                tip = tg.transform;
            }
            col = null;
            if (special)
            {
                root.layer = Layers.Enemy;
                lgo.layer = Layers.Enemy;
                col = lgo.AddComponent<BoxCollider2D>();
                col.isTrigger = true;
                var h = root.AddComponent<Health>();
                h.showDamageNumbers = false;
                h.ResetTo(99999);
                h.invulnerableAfterHit = 0.15f;
                h.Damaged += info => OnSpecialChainHit();
                var light = lgo.AddComponent<Light2D>();
                light.lightType = Light2D.LightType.Point; light.color = soulColor; light.intensity = 1.2f; light.pointLightOuterRadius = 3f;
            }
            if (Phase >= 2)
            {
                RedAura(links, 1.6f);
                if (tip != null) RedAura(tip.GetComponent<SpriteRenderer>());
            }
            return root;
        }

        static void SetChainLength(SpriteRenderer links, Transform tip, BoxCollider2D col, float len)
        {
            if (links == null) return;
            links.size = new Vector2(Mathf.Max(0.01f, len), links.size.y);
            if (tip != null) tip.localPosition = new Vector3(len, 0f, 0f);
            if (col != null) { col.size = new Vector2(Mathf.Max(0.1f, len * 0.9f), 0.9f); col.offset = new Vector2(len * 0.5f, 0f); }
            var light = links.GetComponent<Light2D>();
            if (light != null) light.transform.localPosition = Vector3.zero;
        }

        IEnumerator RetractChain(GameObject chain, SpriteRenderer links, Transform tip, BoxCollider2D col, float len, float dur)
        {
            for (float t = 0; t < dur; t += Time.deltaTime)
            {
                if (chain == null) yield break;
                SetChainLength(links, tip, col, len * (1f - t / dur));
                yield return null;
            }
            if (chain != null) Destroy(chain);
        }

        IEnumerator SpecialChainLife(GameObject chain, SpriteRenderer links, Transform tip, BoxCollider2D col, float len)
        {
            GameUI.Instance?.SetCounter($"해골 사슬을 공격하세요  {chainHits} / {RequiredHits}");
            float life = Enraged ? 3f : 3.5f;
            for (float t = 0; t < life; t += Time.deltaTime)
            {
                if (chain == null || chain != activeSpecial) yield break;
                if (links != null)
                {
                    float k = 0.75f + 0.25f * Mathf.Sin(Time.time * 10f);
                    links.color = Color.Lerp(Color.white, soulColor, (t > life - 1f ? Mathf.PingPong(t * 6f, 1f) : 0.2f)) * k + new Color(0, 0, 0, 1f - k);
                }
                yield return null;
            }
            if (chain == activeSpecial) activeSpecial = null;
            GameUI.Instance?.SetCounter("");
            yield return RetractChain(chain, links, tip, col, len, 0.2f);
        }

        void OnSpecialChainHit()
        {
            if (dead || Groggy || gimmickActive || ultActive || transitioning) return;
            chainHits++;
            PlayFx("SwordHit", PlayerCenter + new Vector2(PlayerController.Instance != null ? PlayerController.Instance.FacingSign * 1.2f : 0f, 0f),
                    false, 0.6f, Random.Range(0f, 360f), soulColor);
            AudioHub.Sfx(GameAssets.I.sfxHit, 0.9f);
            HitStop.Do(0.04f);
            GameUI.Instance?.SetCounter($"해골 사슬을 공격하세요  {chainHits} / {RequiredHits}");
            if (chainHits < RequiredHits) return;

            chainHits = 0;
            if (activeSpecial != null) { PlayFx("CrossWave", activeSpecial.transform.position, false, 1.2f, 0f, soulColor); Destroy(activeSpecial); }
            activeSpecial = null;
            GameUI.Instance?.SetCounter("");
            Interrupt();
            brain = StartCoroutine(GroggyThenResume(groggyDuration, true));
        }

        IEnumerator GroggyThenResume(float duration, bool fromChain)
        {
            yield return GroggyRoutine(duration, fromChain);
            if (!dead) brain = StartCoroutine(Brain(false));
        }

        IEnumerator GroggyRoutine(float duration, bool fromChain)
        {
            Groggy = true;
            busy = true;
            if (fromChain) groggyCount++;
            GameUI.Instance?.ShowWarning(fromChain ? "사슬이 끊어졌습니다 - 혼돈이 무너집니다!" : "제단 파괴! 혼돈이 힘을 잃었습니다!", 1.8f);
            AudioHub.Sfx(GameAssets.I.sfxBossHurt, 1f);
            Fx.Flash(transform.position, Color.white, 10f, 2.5f, 0.5f);
            CameraRig.Shake(0.45f, 0.4f);
            if (Phase >= 2)
            {
                anim.Play("Boss_Float", true);
                anim.speed = 0f;
            }
            else
            {
                anim.Play("Boss_Death", true);
                anim.speed = 0f;
                anim.SetFrame("Boss_Death", 3);
            }
            Vector2 from = transform.position;
            Vector2 down = new Vector2(from.x, groundY + standingHeight);
            for (float t = 0; t < 0.35f; t += Time.deltaTime)
            {
                rb.MovePosition(Vector2.Lerp(from, down, t / 0.35f * (t / 0.35f)));
                yield return null;
            }
            rb.MovePosition(down);
            PlayFx("FireDust", new Vector3(down.x, groundY), false, 1.4f);
            flash?.SetBaseColor(new Color(0.75f, 0.75f, 0.85f));
            if (fromChain && Enraged && !ultActive) SummonReapers();
            yield return new WaitForSeconds(duration);
            flash?.SetBaseColor(Color.white);
            anim.speed = 1f;
            anim.Play("Boss_Cast", true);
            Vector2 up = new Vector2(down.x, groundY + hoverHeight);
            for (float t = 0; t < 0.6f; t += Time.deltaTime)
            {
                rb.MovePosition(Vector2.Lerp(down, up, t / 0.6f));
                yield return null;
            }
            Groggy = false;
            busy = false;
        }

        void SummonReapers()
        {
            var prefab = GameAssets.I.reaperPrefab;
            if (prefab == null || ultActive) return;
            summons.RemoveAll(s => s == null);
            if (summons.Count >= 2) return;
            foreach (float x in new[] { arenaMinX + 1.5f, arenaMaxX - 1.5f })
            {
                var pos = new Vector3(x, groundY + 0.1f);
                PlayFx("CrossWave", pos + Vector3.up, false, 1.2f, 0f, soulColor);
                var r = Instantiate(prefab, pos, Quaternion.identity);
                var e = r.GetComponent<EnemyBase>();
                if (e != null) e.countsForStageClear = false;
                var re = r.GetComponent<ReaperEnemy>();
                if (re != null) re.detectRange = 30f;
                summons.Add(r);
            }
        }

        // ================================================================ 5. altar gimmick

        IEnumerator AltarGimmick()
        {
            gimmickDone = true;
            gimmickActive = true;
            health.Invulnerable = true;
            if (activeSpecial != null) { Destroy(activeSpecial); activeSpecial = null; }
            GameUI.Instance?.SetCounter("");
            anim.Play("Boss_Cast", true);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 1f);
            GameUI.Instance?.ShowWarning("혼돈이 막대한 힘을 모읍니다! 제한 시간 안에 제단을 파괴하세요!", 3f);

            Vector2 from = transform.position, center = new Vector2((arenaMinX + arenaMaxX) * 0.5f, groundY + hoverHeight + 1.6f);
            for (float t = 0; t < 1f; t += Time.deltaTime) { rb.MovePosition(Vector2.Lerp(from, center, t)); yield return null; }

            altars.Clear();
            foreach (float x in new[] { arenaMinX + 2.4f, arenaMaxX - 2.4f }) altars.Add(SpawnAltar(new Vector2(x, groundY)));

            float left = gimmickTime, nextLaser = 3f, nextPulse = 0f;
            while (left > 0f && altars.Exists(a => a != null && a.activeSelf))
            {
                left -= Time.deltaTime;
                nextLaser -= Time.deltaTime;
                nextPulse -= Time.deltaTime;
                GameUI.Instance?.SetTimer(left);
                if (nextPulse <= 0f) { PlayFx("CrossWave", transform.position, false, 1.6f, 0f, soulColor); nextPulse = 0.8f; }
                if (nextLaser <= 0f && PlayerAlive)
                {
                    // light pressure while the player works on the altars
                    float x = PlayerCenter.x;
                    var t = PlayFx("LaserTelegraph", new Vector3(x, groundY), false, 1.12f, 0f, TelegraphColor, Fx.DefaultOrder - 5, null, 0.8f);
                    StartCoroutine(DelayedLaser(x, 0.8f));
                    nextLaser = Enraged ? 3.2f : 4f;
                }
                yield return null;
            }
            GameUI.Instance?.SetTimer(-1f);
            gimmickActive = false;

            if (altars.Exists(a => a != null && a.activeSelf))
            {
                // failure: 탐식 - the player is devoured
                GameUI.Instance?.ShowWarning("탐식 - 혼돈이 모든 것을 삼킵니다", 2.5f);
                Fx.Flash(transform.position, soulColor, 30f, 6f, 1.2f);
                CameraRig.Shake(0.9f, 1.2f);
                AudioHub.Sfx(GameAssets.I.sfxExplosion, 1f, 0f);
                for (float x = arenaMinX + 1f; x <= arenaMaxX; x += 2.2f) PlayFx("FireBoom", new Vector3(x, groundY), false, 1.1f);
                foreach (var a in altars) if (a != null) Destroy(a);
                health.Invulnerable = false;
                yield return new WaitForSeconds(0.3f);
                PlayerController.Instance?.Health.Kill();
                yield break;
            }
            health.Invulnerable = false;
            yield return GroggyRoutine(groggyDuration + 1f, false);
        }

        IEnumerator DelayedLaser(float x, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!dead) StartCoroutine(LaserColumn(x));
        }

        GameObject SpawnAltar(Vector2 groundPoint)
        {
            var a = GameAssets.I;
            var go = new GameObject("Altar") { layer = Layers.Enemy };
            go.transform.position = groundPoint;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = a.altar;
            sr.sharedMaterial = a.litSprite;
            sr.sortingOrder = 8;
            var col = go.AddComponent<BoxCollider2D>();
            col.isTrigger = true;
            col.size = new Vector2(2.6f, 1.8f);
            col.offset = new Vector2(0f, 0.9f);
            var h = go.AddComponent<Health>();
            h.ResetTo(altarHp);
            h.damageNumberOffset = new Vector2(0f, 2.2f);
            go.AddComponent<HitFlash>();
            var light = new GameObject("Light");
            light.transform.SetParent(go.transform, false);
            light.transform.localPosition = new Vector3(0, 1f, 0);
            var l = light.AddComponent<Light2D>();
            l.lightType = Light2D.LightType.Point; l.color = soulColor; l.intensity = 1.6f; l.pointLightOuterRadius = 3.2f;
            h.Died += () =>
            {
                PlayFx("FireBoom", go.transform.position, false, 1.1f);
                PlayFx("FireDust", go.transform.position, false, 1.2f);
                Fx.Flash(go.transform.position + Vector3.up, soulColor, 6f, 3f, 0.5f);
                AudioHub.Sfx(GameAssets.I.sfxExplosion, 1f);
                CameraRig.Shake(0.35f, 0.3f);
                go.SetActive(false);
            };
            PlayFx("FireDust", groundPoint, false, 1.3f);
            Fx.Flash(groundPoint + Vector2.up, soulColor, 5f, 2f, 0.6f);
            return go;
        }

        // ================================================================ phase 2 transition

        /// <summary>Phase 1 HP reached 0: clean the arena, play the cutscene and wake up as phase 2.</summary>
        void StartPhase2Transition()
        {
            transitioning = true;
            Interrupt();
            StopAllCoroutines();
            CleanupArena();
            Groggy = false;
            gimmickActive = false;
            busy = true;
            StartCoroutine(Phase2Transition());
        }

        /// <summary>Removes everything the boss left in the arena (chains, flames, summons, altars, UI counters).</summary>
        void CleanupArena()
        {
            foreach (var t in transient) if (t != null) Destroy(t);
            transient.Clear();
            foreach (var t in thrown) if (t != null) Destroy(t);
            thrown.Clear();
            GameUI.Instance?.SetCounter("");
            GameUI.Instance?.SetTimer(-1f);
            foreach (var s in summons) if (s != null) s.GetComponent<Health>()?.Kill();
            summons.Clear();
            foreach (var f in flames) if (f != null) f.Fizzle();
            flames.Clear();
            foreach (var a in altars) if (a != null) Destroy(a);
            altars.Clear();
            if (activeSpecial != null) Destroy(activeSpecial);
            activeSpecial = null;
            chainHits = 0;
        }

        IEnumerator Phase2Transition()
        {
            var ui = GameUI.Instance;
            var pc = PlayerController.Instance;
            if (pc != null) pc.Health.GrantInvulnerability(4f);

            // the boss "falls" like a real death...
            anim.speed = 1f;
            flash?.SetBaseColor(Color.white);
            HitStop.SlowMotion(0.3f, 0.9f);
            CameraRig.Shake(0.6f, 1f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 1f);
            AudioHub.Sfx(GameAssets.I.sfxBossHurt, 1f);
            Fx.Flash(transform.position, soulColor, 14f, 3.5f, 1.2f);
            anim.Play("Boss_Death", true);
            // wait in real time: SlowMotion must be over before the cutscene freezes the world
            yield return new WaitForSecondsRealtime(1.5f);

            // ...cutscene, during which the boss is swapped to phase 2
            var stills = new List<Sprite>();
            if (cutsceneStills != null)
                foreach (var path in cutsceneStills)
                {
                    var sp = GameTuning.LoadSprite(path);
                    if (sp != null) stills.Add(sp);
                }
            if (ui != null && stills.Count > 0)
                yield return ui.StartCoroutine(ui.Cutscene(stills, cutsceneCaptions, cutsceneSecondsPerImage, ApplyPhase2));
            else
                ApplyPhase2();

            // awakening roar
            if (pc != null) pc.Health.GrantInvulnerability(1.5f);
            anim.Play("Boss_Float", true);
            ui?.ShowBoss(string.IsNullOrEmpty(phase2Name) ? bossName : phase2Name, health);
            ui?.ShowWarning("탐식의 힘이 깨어납니다 - 혼돈이 각성합니다", 2.4f);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 1f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 0.8f);
            Fx.Flash(transform.position, phase2Color, 18f, 4f, 1.2f);
            CameraRig.Shake(0.7f, 1f);
            PlayFx("CrossWave", transform.position, false, 2.4f, 0f, phase2Color);
            if (bodyAura != null) { bodyAura.scale = 1.5f; bodyAura.color = new Color(1f, 0.1f, 0.12f, 0.9f); }
            yield return new WaitForSeconds(0.5f);
            PlayFx("CrossWave", transform.position, false, 3.2f, 0f, phase2Color);
            yield return new WaitForSeconds(1.1f);
            SetBodyAuraCalm();
            if (!string.IsNullOrEmpty(phase2GuideText))
                ui?.GuideCallout(GuideName, phase2GuideText, 2.5f);

            health.Invulnerable = false;
            transitioning = false;
            busy = false;
            nextUltAt = Time.time + ultInterval;
            brain = StartCoroutine(Brain(false));
        }

        /// <summary>Runs while the cutscene covers the screen.</summary>
        void ApplyPhase2()
        {
            Phase = 2;
            Enraged = phase2UsesEnragedPatterns;
            gimmickDone = true;               // the altar gimmick belongs to phase 1
            gimmickActive = false;
            groggyCount = 0;
            chainHits = 0;
            Groggy = false;
            anim.speed = 1f;
            flash?.SetBaseColor(Color.white);

            soulColor = phase2Color;          // every light / flash of the boss turns red
            if (aura != null) aura.color = phase2Color;
            contactDamage = Mathf.RoundToInt(contactDamage * phase2DamageMultiplier);

            int newMax = Mathf.Max(1, Mathf.RoundToInt(health.max * phase2HpMultiplier));
            health.ResetTo(newMax);
            health.Invulnerable = true;       // until the roar is over

            ApplyPhase2Body();
            bodyAura = SpriteAura.Attach(anim.Renderer, phase2AuraColor, 1.1f, 3f);
            SetBodyAuraCalm();

            Vector2 center = new Vector2((arenaMinX + arenaMaxX) * 0.5f, groundY + hoverHeight);
            transform.position = center;
            rb.position = center;
            targetX = center.x;
            if (Player != null) FaceToward(Player.position);

            GameUI.Instance?.SetEnrageFilm(enrageFilmStrength, 0.05f);
        }

        /// <summary>Replaces the float / cast clips with the awakened sprite (Resources/Boss/Phase2).</summary>
        void ApplyPhase2Body()
        {
            var idle = RuntimeAnims.Library("Boss2").Get("Boss2_Idle");
            if (idle == null || idle.frames == null || idle.frames.Length == 0)
            {
                Debug.LogWarning("[BossWitch] Boss2_Idle animation missing - check 'animations' in GameTuning.json. Phase 2 keeps the old sprite.");
                return;
            }
            var lib = ScriptableObject.CreateInstance<SpriteAnimLibrary>();
            lib.name = "Boss_Phase2_Runtime";
            lib.hideFlags = HideFlags.DontSave;
            lib.clips.Add(new SpriteAnimLibrary.Clip { name = "Boss_Float", loop = true, frames = idle.frames, durations = idle.durations });
            lib.clips.Add(new SpriteAnimLibrary.Clip { name = "Boss_Cast", loop = true, frames = idle.frames, durations = idle.durations });
            var death = anim.library != null ? anim.library.Get("Boss_Death") : null;
            if (death != null) lib.clips.Add(death);
            anim.library = lib;
            anim.Play("Boss_Float", true);
        }

        void SetBodyAuraCalm()
        {
            if (bodyAura == null) return;
            bodyAura.color = phase2AuraColor * new Color(1f, 1f, 1f, 0.7f);
            bodyAura.scale = 1.1f;
            bodyAura.pulseSpeed = 3f;
        }

        string GuideName => StageController.Current != null && !string.IsNullOrEmpty(StageController.Current.guideName)
            ? StageController.Current.guideName : "잿빛의 불";

        // ================================================================ phase 2: 탐식의 레이저 (instant kill)

        int ZoneOf(float x)
        {
            float w = (arenaMaxX - arenaMinX) / 3f;
            return Mathf.Clamp(Mathf.FloorToInt((x - arenaMinX) / w), 0, 2);
        }

        IEnumerator DevourLaser()
        {
            ultActive = true;
            nextUltAt = Time.time + ultInterval;
            // no skull chain / summons while casting
            if (activeSpecial != null) { Destroy(activeSpecial); activeSpecial = null; }
            chainHits = 0;
            GameUI.Instance?.SetCounter("");

            int safe = Random.Range(0, 3);
            string dirName = ultDirectionNames != null && safe < ultDirectionNames.Length ? ultDirectionNames[safe] : safe.ToString();

            // the boss bursts with power
            anim.Play("Boss_Cast", true);
            AudioHub.Sfx(GameAssets.I.sfxBossCast, 1f);
            Fx.Flash(transform.position, phase2Color, 14f, 3.5f, 0.8f);
            CameraRig.Shake(0.4f, 0.5f);
            PlayFx("CrossWave", transform.position, false, 2.4f, 0f, phase2Color);
            if (bodyAura != null) { bodyAura.scale = 1.55f; bodyAura.pulseSpeed = 12f; bodyAura.color = new Color(1f, 0.08f, 0.1f, 0.95f); }
            StartCoroutine(MoveTo(new Vector2((arenaMinX + arenaMaxX) * 0.5f, groundY + hoverHeight + 1.4f), 0.7f));

            // the guide explains it at the top of the screen; the safe direction is written in red
            string dir = $"<color={ultDirectionColor}><b>{dirName}</b></color>";
            GameUI.Instance?.GuideCallout(GuideName, string.Format(ultGuideText, dir), Mathf.Max(1f, ultWarnTime - 2.6f), 0.025f);
            var spirit = FindAnyObjectByType<GuideSpirit>();
            if (spirit != null) Fx.Flash(spirit.transform.position, new Color(0.85f, 0.85f, 0.9f), 3f, 2.2f, 0.6f);

            // small lasers right away - only a threat
            float nextSmall = 0f, nextPulse = 0.5f;
            for (float t = 0f; t < ultWarnTime; t += Time.deltaTime)
            {
                nextSmall -= Time.deltaTime;
                nextPulse -= Time.deltaTime;
                if (nextSmall <= 0f)
                {
                    SpawnSmallLaser();
                    nextSmall = 1f / Mathf.Max(0.5f, ultSmallLasersPerSecond) * Random.Range(0.6f, 1.4f);
                }
                if (nextPulse <= 0f)
                {
                    PlayFx("CrossWave", transform.position, false, 1.6f + t / ultWarnTime, 0f, phase2Color);
                    Fx.Flash(transform.position, phase2Color, 8f, 1.6f + t / ultWarnTime, 0.4f);
                    CameraRig.Shake(0.1f + 0.15f * t / ultWarnTime, 0.25f);
                    nextPulse = Mathf.Lerp(0.6f, 0.25f, t / ultWarnTime);
                }
                yield return null;
            }

            // the big lasers: every zone except the safe one
            AudioHub.Sfx(GameAssets.I.sfxBossBeam, 1f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 1f, 0f);
            CameraRig.Shake(0.8f, 1.2f);
            Fx.Flash(new Vector3((arenaMinX + arenaMaxX) * 0.5f, groundY + 4f), phase2Color, 30f, 5f, 1.2f);
            for (int z = 0; z < 3; z++) if (z != safe) SpawnBigLaserZone(z);

            for (float t = 0f; t < 0.15f + ultDeadlyTime; t += Time.deltaTime)
            {
                if (t >= 0.15f && PlayerAlive && ZoneOf(PlayerCenter.x) != safe)
                {
                    var pc = PlayerController.Instance;
                    Fx.Flash(PlayerCenter, phase2Color, 6f, 4f, 0.6f);
                    pc.Health.Kill();      // 즉사 - ignores invulnerability frames
                }
                yield return null;
            }
            yield return new WaitForSeconds(0.5f);
            SetBodyAuraCalm();
            ultActive = false;
        }

        IEnumerator MoveTo(Vector2 to, float dur)
        {
            Vector2 from = transform.position;
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                rb.MovePosition(Vector2.Lerp(from, to, Mathf.SmoothStep(0f, 1f, t / dur)));
                yield return null;
            }
            rb.MovePosition(to);
            targetX = to.x;
        }

        void SpawnSmallLaser()
        {
            float x = Random.value < 0.4f && Player != null
                ? Player.position.x + Random.Range(-2.5f, 2.5f)
                : Random.Range(arenaMinX + 0.5f, arenaMaxX - 0.5f);
            x = Mathf.Clamp(x, arenaMinX + 0.3f, arenaMaxX - 0.3f);
            bool flip = Random.value > 0.5f;
            var fx = PlayFx("Boss2_LaserSmall", new Vector3(x, groundY), flip, Random.Range(0.85f, 1.1f), 0f,
                            new Color(1f, 0.75f, 0.8f, 0.95f), Fx.DefaultOrder - 4, null, 0.75f);
            if (fx == null) return;
            transient.Add(fx.gameObject);
            if (Random.value < 0.35f) AudioHub.Sfx(GameAssets.I.sfxBossBeam, 0.25f, 0.25f);
        }

        void SpawnBigLaserZone(int zone)
        {
            float w = (arenaMaxX - arenaMinX) / 3f;
            float x0 = arenaMinX + zone * w, x1 = x0 + w;

            // a wall of light over the whole zone
            var col = new GameObject("DevourColumn");
            transient.Add(col);
            col.transform.position = new Vector3((x0 + x1) * 0.5f, groundY + 7f);
            var sr = col.AddComponent<SpriteRenderer>();
            sr.sprite = GameAssets.I.white;
            sr.sharedMaterial = GameAssets.I.unlitSprite;
            sr.sortingOrder = Fx.DefaultOrder - 6;
            Vector2 size = sr.sprite != null ? (Vector2)sr.sprite.bounds.size : Vector2.one;
            col.transform.localScale = new Vector3(w / Mathf.Max(0.001f, size.x), 16f / Mathf.Max(0.001f, size.y), 1f);
            StartCoroutine(ColumnLife(col, sr));
            var light = col.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point; light.color = phase2Color; light.intensity = 3f; light.pointLightOuterRadius = w;

            // diagonal big lasers raining into the zone (alternating directions)
            int n = 4;
            for (int i = 0; i < n; i++)
            {
                float x = Mathf.Lerp(x0 + 0.4f, x1 - 0.4f, (i + 0.5f) / n) + Random.Range(-0.4f, 0.4f);
                bool flip = i % 2 == 1;
                var fx = PlayFx("Boss2_LaserBig", new Vector3(x, groundY), flip, Random.Range(1.0f, 1.2f), 0f, null, Fx.DefaultOrder - 3);
                if (fx != null) transient.Add(fx.gameObject);
                PlayFx("FireDust", new Vector3(x, groundY), false, 1.2f);
            }
            for (float x = x0 + 0.6f; x < x1; x += 2.2f) PlayFx("FireBoom", new Vector3(x, groundY), false, 1.0f);
        }

        IEnumerator ColumnLife(GameObject col, SpriteRenderer sr)
        {
            float dur = 0.15f + ultDeadlyTime + 0.5f;
            for (float t = 0f; t < dur; t += Time.deltaTime)
            {
                if (col == null) yield break;
                float k = t < 0.12f ? t / 0.12f : 1f - Mathf.Clamp01((t - (dur - 0.5f)) / 0.5f);
                float flicker = 0.85f + 0.15f * Mathf.Sin(t * 40f);
                sr.color = new Color(1f, 0.3f, 0.45f, 0.5f * k * flicker);
                yield return null;
            }
            if (col != null) { transient.Remove(col); Destroy(col); }
        }

        // ================================================================ damage & death

        protected override void OnDamaged(DamageInfo info)
        {
            AudioHub.Sfx(GameAssets.I.sfxBossHurt, Groggy ? 0.5f : 0.3f, 0.2f);
        }

        protected override void OnDied()
        {
            if (dead || transitioning) return;
            if (Phase == 1)
            {
                // Phase 1 is over: not a real death, the boss awakens (phase 2).
                StartPhase2Transition();
                return;
            }
            base.OnDied();
            Interrupt();
            StopAllCoroutines();
            ultActive = false;
            StartCoroutine(DeathRoutine());
            CleanupArena();
            GameUI.Instance?.HideGuideCallout();
            GameUI.Instance?.SetEnrageFilm(0f, 1.5f);
            Defeated?.Invoke();
        }

        protected override IEnumerator DeathRoutine()
        {
            busy = true;
            rb.linearVelocity = Vector2.zero;
            foreach (var c in GetComponentsInChildren<Collider2D>()) c.enabled = false;
            HitStop.SlowMotion(0.3f, 1.2f);
            CameraRig.Shake(0.6f, 1.2f);
            AudioHub.Sfx(GameAssets.I.sfxExplosion, 1f);
            anim.speed = 1f;
            Fx.Flash(transform.position, soulColor, 14f, 3.5f, 1.5f);
            if (Phase >= 2)
            {
                // the awakened sprite has no death clip: flicker, sink and fade out
                if (bodyAura != null) { bodyAura.scale = 1.6f; bodyAura.pulseSpeed = 20f; }
                var srs = GetComponentsInChildren<SpriteRenderer>();
                if (flash != null) flash.enabled = false;
                Vector3 from = transform.position;
                const float dur = 2.2f;
                for (float t = 0f; t < dur; t += Time.deltaTime)
                {
                    float k = t / dur;
                    foreach (var r in srs)
                    {
                        if (r == null) continue;
                        float f = Mathf.PingPong(t * 14f, 1f);
                        var c = Color.Lerp(Color.white, phase2Color, f * (1f - k));
                        c.a = 1f - k * k;
                        r.color = c;
                    }
                    transform.position = from + Vector3.down * (k * 0.8f);
                    if (Random.value < 0.08f) PlayFx("CrossWave", transform.position + (Vector3)Random.insideUnitCircle * 1.2f, false, 0.8f, 0f, phase2Color);
                    yield return null;
                }
            }
            else
            {
                anim.Play("Boss_Death", true);
                float len = anim.LengthOf("Boss_Death");
                yield return new WaitForSeconds(len + 0.3f);
            }
            if (aura != null) aura.enabled = false;
            gameObject.SetActive(false);
        }
    }
}
