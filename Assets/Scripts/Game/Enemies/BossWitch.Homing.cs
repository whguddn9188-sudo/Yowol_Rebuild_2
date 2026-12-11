using UnityEngine;
using System.Collections;

namespace Yowol
{
    public partial class BossWitch
    {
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
    }
}
