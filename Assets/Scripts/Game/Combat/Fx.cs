using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Yowol
{
    /// <summary>Spawns sprite-sheet effects from the shared FX library. Finished effects are pooled.</summary>
    public class Fx : MonoBehaviour
    {
        public const int DefaultOrder = 60;

        // -------측정용 -------
        public static int CreatedCount;     // 새로 만든 수
        public static int ReusedCount;      // 창고에서 꺼내 재사용한 수

        // ------ 폴(창고) ------
        static readonly Stack<Fx> pool = new Stack<Fx>();
        static readonly List<Component> componentBuffer = new List<Component>();
        const int MaxPoolSize = 200;        // 창고에 보관할 최대 개수

        SpriteAnimator anim;
        float killAt = -1f;
        float fadeOut;
        SpriteRenderer sr;
        Color baseColor;

        // 이 프로젝트는 플레이할 때 마다 static 값이 초기화되지 않으므로 직접 비운다
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetPool() => pool.Clear();

        public static Fx Play(string clip, Vector3 position, bool flipX = false, float scale = 1f,
                              float rotation = 0f, Color? color = null, int order = DefaultOrder,
                              Transform parent = null, float lifetime = -1f, float speed = 1f)
        {
            var assets = GameAssets.I;
            if (assets == null) return null;
            // Built-in FX library first, then clips defined in GameTuning.json (library "FX")
            var library = assets.fx;
            if (library == null || library.Get(clip) == null)
            {
                library = RuntimeAnims.Library("FX");
                if (library.Get(clip) == null)
                {
                    Debug.LogWarning($"[Fx] Unknown effect '{clip}'");
                    return null;
                }
            }

            // 1) 창고에서 꺼내 보고, 없으면 새로 만든다
            Fx fx = TakeFromPool();
            if (fx == null)
            {
                var go = new GameObject("FX");
                CreatedCount++;
                fx = go.AddComponent<Fx>();
                fx.sr = go.AddComponent<SpriteRenderer>();
                fx.anim = go.AddComponent<SpriteAnimator>();
            }
            else
            {
                ReusedCount++;
            }
#if UNITY_EDITOR
            fx.gameObject.name = "FX_" + clip;  // 이름은 Hierarchy에서 보기 편하라고 에디터에서만 바꾼다.
#endif

            // 2) 이전에 쓰던 값이 남아 있을 수 있으니 전부 새로 설정한다.
            var t = fx.transform;
            t.SetParent(parent, true);
            t.position = position;
            t.rotation = Quaternion.Euler(0, 0, rotation);
            t.localScale = new Vector3(flipX ? -scale : scale, scale, 1f);

            if (assets.unlitSprite != null) fx.sr.sharedMaterial = assets.unlitSprite;
            fx.sr.sortingOrder = order;
            fx.sr.color = color ?? Color.white;
            fx.baseColor = fx.sr.color;

            fx.anim.library = library;
            fx.anim.speed = speed;
            fx.killAt = -1f;
            fx.fadeOut = 0f;

            fx.gameObject.SetActive(true);
            fx.anim.Play(clip, true);
            if (lifetime > 0f) { fx.killAt = Time.time + lifetime; fx.fadeOut = Mathf.Min(0.3f, lifetime * 0.3f); }
            else if (fx.anim.CurrentClip != null && fx.anim.CurrentClip.loop) { fx.killAt = Time.time + 2f; fx.fadeOut = 0.3f; }
            return fx;
        }

        /// <summary>창고에서 쓸 수 있는 이펙트를 하나 꺼낸다. 없으면 null.</summary>
        static Fx TakeFromPool()
        {
            while (pool.Count > 0)
            {
                var f = pool.Pop();
                if (f != null) return f;    // 씬 전환 등으로 이미 부서진 것은 건너뛴다.
            }
            return null;
        }

        /// <summary>다 쓴 이펙트를 창고에 넣는다. 이물질이 붙어 있으면 그냥 부순다.</summary>
        void Release()
        {
            // 기본 부품 : Transform, Fx, SpriteRenderer, SpriteAnimator = 4개
            GetComponents(componentBuffer);
            bool clean = componentBuffer.Count == 4 && transform.childCount == 0;

            if (!clean || pool.Count >= MaxPoolSize)
            {
                Destroy(gameObject);
                return;
            }
            gameObject.SetActive(false);
            transform.SetParent(null, false);
            pool.Push(this);
        }

        /// <summary>Adds a short-lived 2D light flash at a position.</summary>
        public static void Flash(Vector3 position, Color color, float radius = 4f, float intersity = 1.5f, float duration = 0.25f)
        {
            var go = new GameObject("FX_Flash");
            go.transform.position = position;
            var light = go.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Point;
            light.color = color;
            light.pointLightOuterRadius = radius;
            light.pointLightInnerRadius = radius * 0.2f;
            light.intensity = intersity;
            var f = go.AddComponent<LightFade>();
            f.duration = duration;
        }

        public void Stop(float fade = 0.2f)
        {
            killAt = Time.time + fade;
            fadeOut = fade;
        }

        // ------ 리컬러 (Shader Graph: Assets/Resources/Fx/FxRecolor.mat) ------
        static Material recolorMaterial;

        /// <summary>그림을 흑백으로 바꾼 뒤 color로 물들이는 머티리얼. 없으면 null.</summary>
        public static Material RecolorMaterial =>
            recolorMaterial != null ? recolorMaterial : (recolorMaterial = Resources.Load<Material>("Fx/FxRecolor"));

        /// <summary>이 이펙트만 다른 머티리얼로 그린다. 다음에 재사용될 때는 Play가 기본 머티리얼로 되돌린다.</summary>
        public void SetMaterial(Material material)
        {
            if (material != null) sr.sharedMaterial = material;
        }

        void Update()
        {
            if (anim == null) return;
            if (killAt < 0f)
            {
                if (anim.IsFinished) Release();     // 원래는 Destroy(gameObject)
                return;
            }
            float left = killAt - Time.time;
            if (left <= 0f) { Release(); return; }  // 원래는 Destroy(gameObject)
            if (left < fadeOut && fadeOut > 0f)
            {
                var c = baseColor; c.a *= left / fadeOut; sr.color = c;
            }
        }
    }
}