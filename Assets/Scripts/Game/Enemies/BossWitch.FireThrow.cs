using UnityEngine;
using System.Collections;
using UnityEngine.Rendering.Universal;

namespace Yowol
{
    public partial class BossWitch
    {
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
    }
}