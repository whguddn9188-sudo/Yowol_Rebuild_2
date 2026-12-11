using UnityEngine;
using UnityEngine.Rendering.Universal;
using System.Collections;
using System.Collections.Generic;

namespace Yowol
{
    public partial class  BossWitch
    {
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
            ui?.ShowWarning("Å½½ÄÀÇ ÈûÀÌ ±ú¾î³³´Ï´Ù - È¥µ·ÀÌ °¢¼ºÇÕ´Ï´Ù", 2.4f);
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
            ? StageController.Current.guideName : "ÀíºûÀÇ ºÒ";

        // ================================================================ phase 2: Å½½ÄÀÇ ·¹ÀÌÀú (instant kill)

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
                    pc.Health.Kill();      // Áï»ç - ignores invulnerability frames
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
    }
}