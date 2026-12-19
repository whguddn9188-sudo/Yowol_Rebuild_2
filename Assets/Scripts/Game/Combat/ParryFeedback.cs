using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace Yowol
{
    /// <summary>
    /// 패링(반격) 성공 순간의 연출을 한곳에 모은 클래스.
    /// 순서: ① 순간 정지 → ② 슬로우 모션 → ③ 원래 속도로 복귀
    /// 같은 시간에 화면 섬광, 카메라 줌 펀치, 달빛 Light2D, 화면 흔들림이 함께 나간다.
    /// </summary>
    public class ParryFeedback : MonoBehaviour
    {
        // ---- 튜닝 값 (손맛 조절은 여기서) ----
        const float FreezeTime  = 0.07f;  // ① 거의 멈추는 시간 (실제 시간, 초)
        const float FreezeScale = 0.02f;
        const float SlowTime    = 0.22f;  // ② 느려지는 시간
        const float SlowScale   = 0.3f;
        const float RecoverTime = 0.2f;   // ③ 원래 속도로 돌아오는 시간

        const float FlashAlpha  = 0.55f;  // 화면 섬광 진하기
        const float FlashTime   = 0.14f;
        const float ZoomAmount  = 0.12f;  // 카메라를 12% 당겨서 확대
        const float ZoomTime    = 0.35f;

        static readonly Color MoonColor = new Color(0.75f, 0.88f, 1f);

        static ParryFeedback instance;
        Image flashImage;
        Coroutine timeRoutine, flashRoutine;

        static ParryFeedback I
        {
            get
            {
                if (instance == null)
                {
                    var go = new GameObject("[ParryFeedback]");
                    DontDestroyOnLoad(go);
                    instance = go.AddComponent<ParryFeedback>();
                    instance.BuildFlash();
                }
                return instance;
            }
        }

        /// <summary>패링이 성공한 순간 한 번 부른다. point = 막아낸 위치, facing = 바라보는 방향(1 오른쪽, -1 왼쪽).</summary>
        public static void Play(Vector3 point, float facing = 1f)
        {
            if (Time.timeScale == 0f) return;   // 일시정지 중에는 하지 않음
            var me = I;

            if (me.timeRoutine != null) me.StopCoroutine(me.timeRoutine);
            me.timeRoutine = me.StartCoroutine(me.TimeRoutine());

            if (me.flashRoutine != null) me.StopCoroutine(me.flashRoutine);
            me.flashRoutine = me.StartCoroutine(me.FlashRoutine());

            CameraRig.Punch(ZoomAmount, ZoomTime);
            CameraRig.Shake(0.18f, 0.18f);
            Fx.Flash(point, MoonColor, 7f, 3f, 0.35f);

            // Shader Graph 충격파: 초승달이 앞쪽을 향해 퍼짐
            ShockwaveFx.Spawn(point, facing >= 0f ? 0f : 180f, 4.5f, new Color(0.8f, 0.95f, 1.6f, 1f), 0.35f);
        }

        // ① → ② → ③ 시간 연출. 실제 시간(unscaled) 기준으로 잰다.
        IEnumerator TimeRoutine()
        {
            Time.timeScale = FreezeScale;
            yield return WaitReal(FreezeTime);

            Time.timeScale = SlowScale;
            yield return WaitReal(SlowTime);

            for (float t = 0f; t < RecoverTime; t += Time.unscaledDeltaTime)
            {
                if (Time.timeScale > 0f)   // 도중에 일시정지하면 건드리지 않음
                    Time.timeScale = Mathf.Lerp(SlowScale, 1f, t / RecoverTime);
                yield return null;
            }
            if (Time.timeScale > 0f) Time.timeScale = 1f;
            timeRoutine = null;
        }

        // 일시정지(timeScale 0) 동안은 시간을 세지 않는다.
        static IEnumerator WaitReal(float seconds)
        {
            for (float t = 0f; t < seconds; )
            {
                if (Time.timeScale > 0f) t += Time.unscaledDeltaTime;
                yield return null;
            }
        }

        // 화면 전체가 하얗게 번쩍했다가 빠르게 사라진다.
        IEnumerator FlashRoutine()
        {
            for (float t = 0f; t < FlashTime; t += Time.unscaledDeltaTime)
            {
                float k = 1f - t / FlashTime;
                flashImage.color = new Color(1f, 1f, 1f, FlashAlpha * k * k);
                yield return null;
            }
            flashImage.color = Color.clear;
            flashRoutine = null;
        }

        void BuildFlash()
        {
            var canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 4000;   // ScreenFader(5000)보다 아래, 게임 UI보다 위

            var go = new GameObject("Flash", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var rt = (RectTransform)go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            flashImage = go.GetComponent<Image>();
            flashImage.color = Color.clear;
            flashImage.raycastTarget = false;   // 클릭을 막지 않게
        }
    }
}
