using UnityEngine;
using System.Collections.Generic;

namespace Yowol
{
    /// <summary>같은 시간의 WaitForSeconds를 캐싱하여 재사용하는 클래스(코루틴 GC 제거)</summary>
    public static class WaitCache
    {
        static readonly Dictionary<float, WaitForSeconds> cache = new Dictionary<float, WaitForSeconds>();


        public static WaitForSeconds Get(float seconds)
        {
            if (!cache.TryGetValue(seconds, out var wait))
            {
                wait = WaitCache.Get(seconds);     // 처음 보는 시간이면 하나 만들어서
                cache[seconds] = wait;                   // 사전에 저장해 둔다.
            }
            return wait;
        }
    }
}