using System.Collections.Generic;
using UnityEngine;

namespace Yowol
{
    /// <summary>
    /// HealAbsorb 파티클 프리팹을 색 · 반지름 · 속도만 바꿔서 여러 용도로 쓰는 도우미.
    /// speed &lt; 0 이면 원 테두리에서 가운데로 모이고(충전), speed &gt; 0 이면 바깥으로 흩어진다(잔향).
    /// </summary>
    public static class MoonParticles
    {
        const string PrefabPath = "Fx/HealAbsorb";
        static ParticleSystem prefab;
        static readonly List<ParticleSystem> pool = new List<ParticleSystem>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { prefab = null; pool.Clear(); }

        /// <summary>가운데로 모이는 입자. lifetime 동안 정확히 가운데에 도착하도록 속도를 계산한다.</summary>
        public static void Gather(Vector3 position, Color color, float radius, int count, float lifetime, int cycles = 1)
            => Play(position, color, radius, -radius / lifetime, count, lifetime, cycles);

        /// <summary>바깥으로 흩어지는 입자.</summary>
        public static void Scatter(Vector3 position, Color color, float radius, float speed, int count, float lifetime)
            => Play(position, color, radius, Mathf.Abs(speed), count, lifetime, 1);

        static void Play(Vector3 position, Color color, float radius, float speed, int count, float lifetime, int cycles)
        {
            var ps = Take();
            if (ps == null) return;
            ps.transform.position = position;
            ps.transform.rotation = Quaternion.identity;

            var main = ps.main;
            main.startColor = color;
            main.startSpeed = speed;
            main.startLifetime = lifetime;
            main.simulationSpace = ParticleSystemSimulationSpace.World;   // 혼자 떠 있으니 월드 기준

            var shape = ps.shape;
            shape.radius = radius;

            var emission = ps.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count, (short)count, cycles, 0.12f) });

            ps.Clear(true);
            ps.Play(true);
        }

        // 재생이 끝난 것을 다시 쓰고, 없으면 새로 만든다
        static ParticleSystem Take()
        {
            if (prefab == null)
            {
                prefab = Resources.Load<ParticleSystem>(PrefabPath);
                if (prefab == null) return null;
            }
            for (int i = pool.Count - 1; i >= 0; i--)
            {
                if (pool[i] == null) { pool.RemoveAt(i); continue; }
                if (!pool[i].IsAlive(true)) return pool[i];
            }
            var ps = Object.Instantiate(prefab);
            ps.name = "FX_MoonParticles";
            Object.DontDestroyOnLoad(ps.gameObject);
            pool.Add(ps);
            return ps;
        }
    }
}
