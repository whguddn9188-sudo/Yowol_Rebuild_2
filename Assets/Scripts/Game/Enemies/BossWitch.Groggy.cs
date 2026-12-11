using UnityEngine;
using System.Collections;

namespace Yowol
{
    public partial class BossWitch
    {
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
            GameUI.Instance?.ShowWarning(fromChain ? "»ç½½ÀÌ ²÷¾îÁ³½À´Ï´Ù - È¥µ·ÀÌ ¹«³ÊÁý´Ï´Ù!" : "Á¦´Ü ÆÄ±«! È¥µ·ÀÌ ÈûÀ» ÀÒ¾ú½À´Ï´Ù!", 1.8f);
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
    }
}