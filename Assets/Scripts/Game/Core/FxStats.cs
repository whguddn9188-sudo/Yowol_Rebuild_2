#if UNITY_EDITOR
using UnityEngine;

namespace Yowol
{
    /// 측정용 : 화면 왼쪽 위에 지금까지 만든 이펙트 수를 보여 준다.
    public class FxStats : MonoBehaviour
    {
        float startTime;
        int startGc;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            var go = new GameObject("[FxStats]");
            DontDestroyOnLoad(go);
            go.AddComponent<FxStats>();
        }

        void Start() => ResetStats();

        void ResetStats()
        {
            Fx.CreatedCount = 0;
            Fx.ReusedCount = 0;
            startTime = Time.realtimeSinceStartup;
            startGc = System.GC.CollectionCount(0); // 지금까지의 청소 횟수
            DamageNumber.CreatedCount = 0;
            DamageNumber.ReusedCount = 0;
        }

        void OnGUI()
        {
            float elapsed = Time.realtimeSinceStartup - startTime;
            int gc = System.GC.CollectionCount(0) - startGc;

            GUI.Box(new Rect(10, 10, 230, 115), "");
            GUI.Label(new Rect(20, 15, 220, 25), $"경과 시간: {elapsed:F0}초");
            GUI.Label(new Rect(20, 35, 220, 25), $"FX 생성 수: {Fx.CreatedCount}");
            GUI.Label(new Rect(20, 55, 220, 25), $"FX 재사용 수: {Fx.ReusedCount}");
            GUI.Label(new Rect(20, 75, 220, 25), $"GC 청소 횟수: {gc}");
            GUI.Label(new Rect(20, 95, 220, 25), $"숫자 생성 수: {DamageNumber.CreatedCount}"); 
            GUI.Label(new Rect(20, 115, 220, 25), $"숫자 재사용 수: {DamageNumber.ReusedCount}");
            if (GUI.Button(new Rect(20, 138, 80, 22), "리셋")) ResetStats();
        }
    }
}
#endif