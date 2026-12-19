using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Yowol
{
    /// <summary>화면 전체가 한 번 번쩍하는 연출 (패링, 스킬 임팩트 등에서 공용).</summary>
    public class ScreenFlash : MonoBehaviour
    {
        static ScreenFlash instance;
        Image image;
        Coroutine routine;

        /// <param name="alpha">가장 밝을 때의 진하기 (0~1)</param>
        /// <param name="time">사라지는 데 걸리는 시간 (실제 시간)</param>
        public static void Flash(Color color, float alpha, float time)
        {
            if (instance == null)
            {
                var go = new GameObject("[ScreenFlash]");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<ScreenFlash>();
                instance.Build();
            }
            if (instance.routine != null) instance.StopCoroutine(instance.routine);
            instance.routine = instance.StartCoroutine(instance.Run(color, alpha, time));
        }

        IEnumerator Run(Color color, float alpha, float time)
        {
            for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / time;
                color.a = alpha * k * k;   // 처음에 밝고 빠르게 빠짐
                image.color = color;
                yield return null;
            }
            image.color = Color.clear;
            routine = null;
        }

        void Build()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4000;   // ScreenFader(5000)보다 아래, 게임 UI보다 위
            var go = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            image = go.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = false;
        }
    }
}
