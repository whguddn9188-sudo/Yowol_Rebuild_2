using System.Collections;
using TMPro;
using UnityEngine;

namespace Yowol
{
    /// <summary>Smooth side-scroll camera with look-ahead, bounds and shake.</summary>
    [RequireComponent(typeof(Camera))]
    public class CameraRig : MonoBehaviour
    {
        public static CameraRig Instance { get; private set; }

        public Transform target;
        public Vector2 offset = new Vector2(0f, 1.6f);
        public float smoothTime = 0.18f;
        public float lookAhead = 1.6f;
        public bool useBounds = true;
        public Rect bounds = new Rect(-50, -20, 100, 40);

        Camera cam;
        Vector3 velocity;
        float lookX;
        float shakeAmp, shakeUntil, shakeDur;
        // 줌 펀치(순간 확대) 상태
        float punchAmount, punchStart, punchDur, punchBaseSize;
        bool punching;

        void Awake()
        {
            Instance = this;
            cam = GetComponent<Camera>();
        }

        public static void Shake(float amplitude, float duration = 0.2f)
        {
            if (Instance == null) return;
            if (amplitude >= Instance.shakeAmp * Mathf.Clamp01((Instance.shakeUntil - Time.unscaledTime) / Mathf.Max(0.01f, Instance.shakeDur)))
            {
                Instance.shakeAmp = amplitude;
                Instance.shakeDur = duration;
                Instance.shakeUntil = Time.unscaledTime + duration;
            }
        }

        /// <summary>카메라를 amount 비율만큼 순간 확대했다가 duration 동안 원래대로 되돌린다. (예: 0.12 = 12%)</summary>
        public static void Punch(float amount, float duration = 0.3f)
        {
            if (Instance == null) return;
            var r = Instance;
            if (!r.punching) r.punchBaseSize = r.cam.orthographicSize;   // 펀치 전 원래 크기 기억
            r.punching = true;
            r.punchAmount = amount;
            r.punchDur = Mathf.Max(0.01f, duration);
            r.punchStart = Time.unscaledTime;
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            transform.position = Clamp(Desired());
            velocity = Vector3.zero;
        }

        Vector3 Desired()
        {
            float facing = target.localScale.x >= 0 ? 1f : -1f;
            var pc = target.GetComponent<PlayerController>();
            if (pc != null) facing = pc.FacingRight ? 1f : -1f;
            lookX = Mathf.Lerp(lookX, facing * lookAhead, Time.deltaTime * 2f);
            return new Vector3(target.position.x + offset.x + lookX, target.position.y + offset.y, transform.position.z);
        }

        Vector3 Clamp(Vector3 p)
        {
            if (!useBounds) return p;
            float h = cam.orthographicSize, w = h * cam.aspect;
            float minX = bounds.xMin + w, maxX = bounds.xMax - w;
            float minY = bounds.yMin + h, maxY = bounds.yMax - h;
            p.x = minX > maxX ? bounds.center.x : Mathf.Clamp(p.x, minX, maxX);
            p.y = minY > maxY ? bounds.center.y : Mathf.Clamp(p.y, minY, maxY);
            return p;
        }

        void LateUpdate()
        {
            if (target != null)
            {
                var goal = Clamp(Desired());
                var p = Vector3.SmoothDamp(transform.position - ShakeOffsetLast, goal, ref velocity, smoothTime);
                ShakeOffsetLast = Vector3.zero;
                transform.position = p;
            }
            if (punching)
            {
                float t = (Time.unscaledTime - punchStart) / punchDur;
                if (t >= 1f) { cam.orthographicSize = punchBaseSize; punching = false; }
                else
                {
                    float k = 1f - t;                 // 처음에 확 당겼다가
                    k = k * k * (3f - 2f * k);        // 부드럽게 풀림 (smoothstep)
                    cam.orthographicSize = punchBaseSize * (1f - punchAmount * k);
                }
            }
            if (Time.unscaledTime < shakeUntil)
            {
                float k = (shakeUntil - Time.unscaledTime) / Mathf.Max(0.01f, shakeDur);
                var o = (Vector3)(Random.insideUnitCircle * shakeAmp * k);
                transform.position += o;
                ShakeOffsetLast = o;
            }
        }

        Vector3 ShakeOffsetLast;

        void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.DrawWireCube(bounds.center, bounds.size);
        }
    }
}
