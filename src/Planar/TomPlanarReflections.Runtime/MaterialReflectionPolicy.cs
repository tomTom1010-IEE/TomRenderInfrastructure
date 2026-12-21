using UnityEngine;

namespace TomRenderInfrastructure.Planar {
    public static class MaterialReflectionPolicy {
        public const string Keyword="_TOM_ENV_CONTROLS";
        internal static bool AcceptsPlanar(Material m){return !m.IsKeywordEnabled(Keyword) || m.GetFloat("_ReflectionsEnabled")>=.5f;}
        public static bool IsCustom(Material m){
            return m && m.HasProperty("_ReflectionsEnabled") && (m.GetFloat("_ReflectionsEnabled")<.5f ||
                m.GetFloat("_ProbeWeight")!=1 || m.GetFloat("_SkyWeight")!=1);
        }
        // Intended for the editor's persisted edit/reset transaction, not a
        // scan per frame. A scene SSR settings item is not involved.
        public static void Sync(Material m){
            if(!m || !m.HasProperty("_ReflectionsEnabled"))return;
            bool on=IsCustom(m);if(on==m.IsKeywordEnabled(Keyword))return;
            if(on)m.EnableKeyword(Keyword);else m.DisableKeyword(Keyword);
        }
        public static void Bind(MaterialPropertyBlock block,float localFraction,Texture sky,Vector4 decode){
            block.SetVector("_TomEnvBinding",new Vector4(Mathf.Clamp01(localFraction),sky?1:0,0,0));
            if(sky){block.SetTexture("_TomEnvSky",sky);block.SetVector("_TomEnvSkyDecode",decode);}
        }
    }
}
