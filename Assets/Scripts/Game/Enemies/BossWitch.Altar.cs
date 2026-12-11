using UnityEngine;
using UnityEngine.Rendering.Universal;
using System.Collections;
using System.Collections.Generic;

namespace Yowol
{
    public partial class BossWitch
    {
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
            GameUI.Instance?.ShowWarning("È¥µ·ÀÌ ¸·´ëÇÑ ÈûÀ» ¸ðÀ¾´Ï´Ù! Á¦ÇÑ ½Ã°£ ¾È¿¡ Á¦´ÜÀ» ÆÄ±«ÇÏ¼¼¿ä!", 3f);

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
                // failure: Å½½Ä - the player is devoured
                GameUI.Instance?.ShowWarning("Å½½Ä - È¥µ·ÀÌ ¸ðµç °ÍÀ» »ïÅµ´Ï´Ù", 2.5f);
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
    }
}
