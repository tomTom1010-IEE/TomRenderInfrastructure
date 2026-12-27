using UnityEngine;
using TomRenderInfrastructure;

namespace TomBSDFRuntime
{
    public sealed class TomBSDFSceneBufferResources : ScriptableObject
    {
        public int version = 1;
        public Shader copyDepth;
        public bool IsValid { get { return version == 1 && copyDepth && copyDepth.isSupported; } }

        static TomBSDFSceneBufferResources cached;
        public static TomBSDFSceneBufferResources FindLoaded()
        {
            if (!cached) {
                cached = CreateInstance<TomBSDFSceneBufferResources>();
                cached.hideFlags = HideFlags.HideAndDontSave;
            }
            if (!cached.copyDepth) cached.copyDepth = Unity56.Helper("TomBSDFCopySceneDepth");
            return cached.IsValid ? cached : null;
        }
    }
}
