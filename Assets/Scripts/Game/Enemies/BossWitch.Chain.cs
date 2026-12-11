using UnityEngine;
using System.Collections;
using UnityEngine.Rendering.Universal;

namespace Yowol
{
    public partial class BossWitch
    {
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

    }
}
