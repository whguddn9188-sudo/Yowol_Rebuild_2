using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// Coloured halo that follows a SpriteRenderer: a slightly larger, tinted copy of the same sprite drawn just
    /// behind it. Used for the red aura on every boss skill in phase 2 and the huge aura while the boss casts
    /// its phase 2 instant-kill pattern. Works with animated (SpriteAnimator) and tiled (chain) renderers.
    /// </summary>
    public class SpriteAura : MonoBehaviour
    {
        public Color color = new Color(1f, 0.12f, 0.15f, 0.55f);
        [Tooltip("Size of the halo relative to the source sprite")]
        public float scale = 1.18f;
        [Tooltip("0 = steady, otherwise the alpha / size breathes at this speed")]
        public float pulseSpeed = 6f;
        public float pulseAmount = 0.25f;

        SpriteRenderer source, halo;
        Transform haloT;

        /// <summary>Adds (or returns) the aura on the renderer's GameObject.</summary>
        public static SpriteAura Attach(SpriteRenderer target, Color color, float scale = 1.18f, float pulseSpeed = 6f)
        {
            if (target == null) return null;
            var aura = target.GetComponent<SpriteAura>();
            if (aura == null) aura = target.gameObject.AddComponent<SpriteAura>();
            aura.color = color;
            aura.scale = scale;
            aura.pulseSpeed = pulseSpeed;
            return aura;
        }

        void Awake()
        {
            source = GetComponent<SpriteRenderer>();
            var go = new GameObject("Aura");
            go.layer = gameObject.layer;
            haloT = go.transform;
            haloT.SetParent(transform, false);
            halo = go.AddComponent<SpriteRenderer>();
            var a = GameAssets.I;
            halo.sharedMaterial = a != null && a.unlitSprite != null ? a.unlitSprite : (source != null ? source.sharedMaterial : null);
        }

        void LateUpdate()
        {
            if (source == null || halo == null) return;
            halo.enabled = source.enabled && source.sprite != null;
            halo.sprite = source.sprite;
            halo.flipX = source.flipX;
            halo.flipY = source.flipY;
            halo.drawMode = source.drawMode;
            if (source.drawMode != SpriteDrawMode.Simple)
            {
                halo.tileMode = source.tileMode;
                halo.size = source.size;
            }
            halo.sortingLayerID = source.sortingLayerID;
            halo.sortingOrder = source.sortingOrder - 1;

            float k = pulseSpeed > 0f ? Mathf.Sin(Time.time * pulseSpeed) * 0.5f + 0.5f : 0.5f;
            float s = scale * (1f + pulseAmount * 0.15f * k);
            // Tiled renderers (chains) grow only across their thickness so the halo keeps the chain's length.
            haloT.localScale = source.drawMode != SpriteDrawMode.Simple ? new Vector3(1f, s, 1f) : new Vector3(s, s, 1f);
            var c = color;
            c.a *= (1f - pulseAmount) + pulseAmount * k;
            c.a *= source.color.a;
            halo.color = c;
        }

        void OnDestroy()
        {
            if (haloT != null) Destroy(haloT.gameObject);
        }
    }
}
