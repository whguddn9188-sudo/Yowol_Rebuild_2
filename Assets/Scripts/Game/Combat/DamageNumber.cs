using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace Yowol
{
    /// <summary>Floating damage numbers.</summary>
    public class DamageNumber : MonoBehaviour
    {
        // ---- 측정용 ----
        public static int CreatedCount;     // 새로 만든 수
        public static int ReusedCount;      // 창고에서 꺼내 재사용한 수

        // ---- 풀(창고) ----
        static readonly Stack<DamageNumber> pool = new Stack<DamageNumber>();
        const int MaxPoolSize = 100;        // 창고에 보관할 최대 개수

        TextMeshPro text;
        Vector3 velocity;
        float t;
        const float Life = 0.75f;

        // 이 프로젝트는 플레이할 때 마다 static 값이 초기화되지 않으므로 직접 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPool() => pool.Clear();

        public static void Spawn(Vector2 pos, int amount, bool heavy)
        {
            var assets = GameAssets.I;
            // 1) 창고에서 꺼내 보고, 없으면 새로 만든다
            DamageNumber dn = TakeFromPool();
            if (dn == null)
            {
                dn = CreateNew();
                CreatedCount++;
            }
            else
            {
                ReusedCount++;
            }
#if UNITY_EDITOR
            dn.gameObject.name = "DamageNumber_" + amount;  // 이름은 Hierarchy에서 보기 편하라고 에디터에서만 바꾼다.
#endif

            // 2) 이전에 쓰던 값이 남아 있을 수 있으니 전부 새로 설정한다.
            dn.transform.position = pos + new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(0f, 0.3f));
            dn.text.SetText("{0}", (float)amount);                  // 새 문자열 없음
            dn.text.fontSize = heavy ? 7f : 5f;
            dn.text.color = heavy ? new Color(1f, 0.85f, 0.35f) : Color.white;   // 투명도도 1로 복구됨
            dn.velocity = new Vector3(Random.Range(-0.6f, 0.6f), 3.2f, 0);
            dn.t = 0f;
            dn.gameObject.SetActive(true);
        }
        ///summary>처음 한 번만: 오브젝트와 부품을 만들고, 모든 숫자에 똑같은 설정을 한다.</summary>
        static DamageNumber CreateNew()
        {
            var assets = GameAssets.I;
            var go = new GameObject("DamageNumber");
            go.SetActive(false);   // TMP가 기본 폰트를 찾기 전에 폰트를 먼저 넣으려고 꺼 둔다.
            var tmp = go.AddComponent<TextMeshPro>();
            if (assets != null && assets.titleFont != null) tmp.font = assets.titleFont;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.outlineWidth = 0.25f;
            tmp.outlineColor = new Color32(20, 10, 30, 255);
            tmp.sortingOrder = 200;
            var dn = go.AddComponent<DamageNumber>();
            dn.text = tmp;
            return dn;      // 아직 꺼진 상태. Spawn()이 값을 다 넣고 켠다.
        }

        ///<summary>창고에서 쓸 수 있는 숫자를 하나 꺼낸다. 없으면 null.</summary>
        static DamageNumber TakeFromPool()
        {
            while (pool.Count > 0)
            {
                var d = pool.Pop();
                if (d != null) return d;    // 씬 전환으로 부서진 것은 건너뛴다.
            }
            return null;
        }

        /// <summary>다 쓴 숫자를 창고에 넣는다.</summary>
        void Release()
        {
            if (pool.Count >= MaxPoolSize) { Destroy(gameObject); return; }
            gameObject.SetActive(false);
            pool.Push(this);
        }
      
        void Update()
        {
            t += Time.unscaledDeltaTime;
            velocity.y -= 7f * Time.unscaledDeltaTime;
            transform.position += velocity * Time.unscaledDeltaTime;
            var c = text.color; c.a = 1f - Mathf.Clamp01((t - Life * 0.5f) / (Life * 0.5f)); text.color = c;
            if (t >= Life) Release();
        }
    }
}
