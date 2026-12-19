using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// Shader Graph로 만든 충격파(초승달 고리)를 띄우는 클래스.
    /// 머티리얼: Assets/Resources/Fx/ParryShockwave.mat (셰이더 속성 _Progress, _Color 사용)
    /// _Progress를 0 → 1로 올리면 고리가 퍼지면서 사라진다.
    /// </summary>
    public class ShockwaveFx : MonoBehaviour
    {
        const string MaterialPath = "Fx/ParryShockwave";
        static readonly int ProgressId = Shader.PropertyToID("_Progress");
        static readonly int ColorId = Shader.PropertyToID("_Color");
        static readonly int SharpnessId = Shader.PropertyToID("_Sharpness");
        static float defaultSharpness = 8f;

        static Material material;
        static Sprite quadSprite;
        static bool warned;
        static readonly Stack<ShockwaveFx> pool = new Stack<ShockwaveFx>();

        SpriteRenderer sr;
        MaterialPropertyBlock block;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { pool.Clear(); material = null; quadSprite = null; warned = false; }

        /// <param name="rotation">초승달이 바라볼 방향(도). 0 = 오른쪽, 180 = 왼쪽</param>
        /// <param name="size">다 퍼졌을 때의 지름(월드 단위)</param>
        /// <param name="duration">퍼지는 시간(실제 시간, 슬로우 영향 없음)</param>
        /// <param name="reverse">true면 큰 고리가 안쪽으로 줄어든다 (충전 연출)</param>
        /// <param name="sharpness">초승달 날카로움. 0 = 완전한 고리, 음수 = 머티리얼 기본값</param>
        public static void Spawn(Vector3 position, float rotation, float size, Color color, float duration = 0.35f,
                                 bool reverse = false, float sharpness = -1f)
        {
            if (!Ready()) return;

            ShockwaveFx fx = null;
            while (pool.Count > 0 && fx == null) fx = pool.Pop();   // 파괴된 것은 건너뜀
            if (fx == null)
            {
                var go = new GameObject("FX_Shockwave");
                fx = go.AddComponent<ShockwaveFx>();
                fx.sr = go.AddComponent<SpriteRenderer>();
                fx.sr.sprite = quadSprite;
                fx.sr.sharedMaterial = material;
                fx.sr.sortingOrder = 70;   // 일반 이펙트(60)보다 위
                fx.block = new MaterialPropertyBlock();
            }

            fx.gameObject.SetActive(true);
            var t = fx.transform;
            t.position = position;
            t.rotation = Quaternion.Euler(0f, 0f, rotation);
            t.localScale = Vector3.one * size;
            fx.StartCoroutine(fx.Run(color, duration, reverse, sharpness < 0f ? defaultSharpness : sharpness));
        }

        IEnumerator Run(Color color, float duration, bool reverse, float sharpness)
        {
            for (float t = 0f; t < duration; t += Time.unscaledDeltaTime)
            {
                float p = t / duration;
                p = 1f - (1f - p) * (1f - p);   // 처음에 빠르게 퍼지고 끝에서 느려짐 (ease-out)
                Apply(reverse ? 1f - p : p, color, sharpness);
                yield return null;
            }
            Apply(reverse ? 0f : 1f, color, sharpness);
            gameObject.SetActive(false);
            pool.Push(this);
        }

        void Apply(float progress, Color color, float sharpness)
        {
            sr.GetPropertyBlock(block);
            block.SetFloat(ProgressId, progress);
            block.SetColor(ColorId, color);
            block.SetFloat(SharpnessId, sharpness);
            sr.SetPropertyBlock(block);
        }

        // 머티리얼과 사각형 스프라이트를 처음 한 번만 준비
        static bool Ready()
        {
            if (material == null)
            {
                material = Resources.Load<Material>(MaterialPath);
                if (material == null)
                {
                    if (!warned) Debug.LogWarning($"[ShockwaveFx] Resources/{MaterialPath}.mat 이 없어서 충격파를 건너뜁니다.");
                    warned = true;
                    return false;
                }
                if (material.HasProperty(SharpnessId)) defaultSharpness = material.GetFloat(SharpnessId);
            }
            if (quadSprite == null)
            {
                // 흰색 사각형 스프라이트 (UV가 0~1 전체를 덮음, 1유닛 크기)
                var tex = Texture2D.whiteTexture;
                quadSprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
            }
            return true;
        }
    }
}
