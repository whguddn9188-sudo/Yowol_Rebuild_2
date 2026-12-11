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
