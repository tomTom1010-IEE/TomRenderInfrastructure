using UnityEngine;
using TomRenderInfrastructure;

namespace TomBSDFRuntime
{
    public sealed class TomBSDFShadowResources : ScriptableObject
    {
        public int version = 1;
        public Shader copyNativeShadow;
        public bool IsValid { get { return version == 1 && copyNativeShadow && copyNativeShadow.isSupported; } }
        static TomBSDFShadowResources cached;
        public static TomBSDFShadowResources FindLoaded()
        {
            if (!cached) {
                cached = CreateInstance<TomBSDFShadowResources>();
                cached.hideFlags = HideFlags.HideAndDontSave;
            }
            if (!cached.copyNativeShadow) cached.copyNativeShadow = Unity56.Helper("TomBSDFCopyNativeShadow");
            return cached.IsValid ? cached : null;
        }
    }
}
