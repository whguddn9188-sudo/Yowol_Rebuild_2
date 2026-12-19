using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// Shader Graph로 만든 광선(MoonBeam)을 띄우는 클래스.
    /// 머티리얼: Assets/Resources/Fx/MoonBeam.mat (속성 _Width, _Color)
    /// 시작점에서 한쪽 방향으로 length만큼 뻗고, _Width로 굵기를 열고 닫는다.
    /// </summary>
    public class BeamFx : MonoBehaviour
    {
        const string MaterialPath = "Fx/MoonBeam";
        static readonly int WidthId = Shader.PropertyToID("_Width");
        static readonly int ColorId = Shader.PropertyToID("_Color");

        static Material material;
        static Sprite quadSprite;
        static bool warned;
        static readonly Stack<BeamFx> pool = new Stack<BeamFx>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { pool.Clear(); material = null; quadSprite = null; warned = false; }

        SpriteRenderer sr;
        MaterialPropertyBlock block;
        Color color;
        float width;
        bool closing;
        Coroutine routine;

        /// <summary>지금 굵기 (0 = 안 보임, 1 = 최대). 출렁이게 할 때 매 타격마다 바꿔도 된다.</summary>
        public float Width
        {
            get => width;
            set { width = value; Apply(); }
        }

        /// <param name="start">광선이 시작되는 점</param>
        /// <param name="angle">방향(도). 0 = 오른쪽, 180 = 왼쪽</param>
        /// <param name="length">길이(월드 단위)</param>
        /// <param name="thickness">최대 굵기(월드 단위)</param>
        public static BeamFx Spawn(Vector3 start, float angle, float length, float thickness, Color color, int order = 68)
        {
            if (!Ready()) return null;
            BeamFx b = null;
            while (pool.Count > 0 && b == null) b = pool.Pop();
            if (b == null)
            {
                var go = new GameObject("FX_Beam");
                b = go.AddComponent<BeamFx>();
                b.sr = go.AddComponent<SpriteRenderer>();
                b.sr.sprite = quadSprite;
                b.sr.sharedMaterial = material;
                b.block = new MaterialPropertyBlock();
            }
            b.gameObject.SetActive(true);
            b.sr.sortingOrder = order;
            var t = b.transform;
            t.position = start;
            t.rotation = Quaternion.Euler(0f, 0f, angle);
            t.localScale = new Vector3(length, thickness, 1f);
            b.color = color;
            b.closing = false;
            b.Width = 0f;
            return b;
        }

        /// <summary>X자 섬광: 짧은 광선 두 개를 center에서 엇갈리게 열었다 닫는다.</summary>
        public static void Cross(Vector3 center, float length, float thickness, Color color, float time)
        {
            for (int i = 0; i < 2; i++)
            {
                float angle = i == 0 ? 45f : -45f;
                Vector3 dir = Quaternion.Euler(0f, 0f, angle) * Vector3.right;
                var b = Spawn(center - dir * (length * 0.5f), angle, length, thickness, color, 69);
                if (b != null) b.Blink(time);
            }
        }

        /// <summary>time 동안 0 → 1로 연다.</summary>
        public void Open(float time) => Restart(Animate(width, 1f, time, false));

        /// <summary>time 동안 닫고, 다 닫히면 풀에 돌려놓는다. 여러 번 불러도 한 번만 닫힌다.</summary>
        public void Close(float time)
        {
            if (closing || !gameObject.activeSelf) return;
            closing = true;
            Restart(Animate(width, 0f, time, true));
        }

        // 빠르게 열고 바로 닫기 (섬광용)
        public void Blink(float time) => Restart(BlinkRoutine(time));

        IEnumerator BlinkRoutine(float time)
        {
            yield return Animate(0f, 1f, time * 0.25f, false);
            closing = true;
            yield return Animate(1f, 0f, time * 0.75f, true);
        }

        void Restart(IEnumerator r)
        {
            if (routine != null) StopCoroutine(routine);
            routine = StartCoroutine(r);
        }

        IEnumerator Animate(float from, float to, float time, bool release)
        {
            for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
            {
                float k = t / time;
                k = 1f - (1f - k) * (1f - k);   // ease-out
                Width = Mathf.Lerp(from, to, k);
                yield return null;
            }
            Width = to;
            if (release)
            {
                gameObject.SetActive(false);
                pool.Push(this);
            }
        }

        void Apply()
        {
            sr.GetPropertyBlock(block);
            block.SetFloat(WidthId, Mathf.Max(0.001f, width));   // 0으로 나누기 방지
            block.SetColor(ColorId, color);
            sr.SetPropertyBlock(block);
            sr.enabled = width > 0.001f;
        }

        static bool Ready()
        {
            if (material == null)
            {
                material = Resources.Load<Material>(MaterialPath);
                if (material == null)
                {
                    if (!warned) Debug.LogWarning($"[BeamFx] Resources/{MaterialPath}.mat 이 없어서 광선을 건너뜁니다.");
                    warned = true;
                    return false;
                }
            }
            if (quadSprite == null)
            {
                // 피벗이 왼쪽 가운데인 1x1 사각형 → 시작점에서 오른쪽으로 뻗는다
                var tex = Texture2D.whiteTexture;
                quadSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0f, 0.5f), tex.width);
            }
            return true;
        }
    }
}
