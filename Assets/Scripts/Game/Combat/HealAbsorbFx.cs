using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// 반격으로 HP를 회복할 때, 초록 입자가 몸 쪽으로 빨려 들어오는 연출.
    /// 프리팹: Assets/Resources/Fx/HealAbsorb.prefab (Particle System)
    /// 원형 테두리에서 생긴 입자가 "음수 속도"로 중심(플레이어)을 향해 날아온다.
    /// </summary>
    public static class HealAbsorbFx
    {
        const string PrefabPath = "Fx/HealAbsorb";

        static ParticleSystem prefab;
        static ParticleSystem instance;   // 하나만 만들어서 계속 재사용
        static bool warned;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { prefab = null; instance = null; warned = false; }

        /// <param name="target">입자가 모일 대상 (플레이어)</param>
        /// <param name="offset">대상 기준 위치 (가슴 높이 등)</param>
        public static void Play(Transform target, Vector3 offset)
        {
            if (target == null) return;
            if (prefab == null)
            {
                prefab = Resources.Load<ParticleSystem>(PrefabPath);
                if (prefab == null)
                {
                    if (!warned) Debug.LogWarning($"[HealAbsorbFx] Resources/{PrefabPath}.prefab 이 없어서 회복 입자를 건너뜁니다.");
                    warned = true;
                    return;
                }
            }

            // 씬이 바뀌어 플레이어와 함께 사라졌으면 새로 만든다
            if (instance == null) instance = Object.Instantiate(prefab);

            var t = instance.transform;
            t.SetParent(target, false);   // 플레이어를 따라다니게
            t.localPosition = offset;
            t.localRotation = Quaternion.identity;

            instance.Clear(true);
            instance.Play(true);
        }
    }
}
