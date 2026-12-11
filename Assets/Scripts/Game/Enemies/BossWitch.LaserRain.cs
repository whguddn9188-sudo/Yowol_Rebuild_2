using UnityEngine;
using System.Collections;
using System.Collections.Generic;
using UnityEngine.Rendering.Universal; // Light2D(빛)를 쓰니까 필요

namespace Yowol
{
    public partial class BossWitch
    {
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
    }
}


