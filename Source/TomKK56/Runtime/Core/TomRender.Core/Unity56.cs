using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure
{
    // Only 5.6-specific API differences belong here. Nothing in this class
    // changes a QualitySettings value or takes control of a Studio camera.
    public static class Unity56
    {
        public static void GetSharedMaterials(this Renderer renderer, List<Material> slots)
        {
            slots.Clear();
            slots.AddRange(renderer.sharedMaterials);
        }

        public static int Mips(Texture texture)
        {
            var rt = texture as RenderTexture;
            if (!rt) {
                var tex = texture as Texture2D;
                return tex ? tex.mipmapCount : 1;
            }
            if (!rt.useMipMap) return 1;
            int levels = 1;
            for (int size = Math.Max(rt.width, rt.height); size > 1; size >>= 1) ++levels;
            return levels;
        }

        public static bool IsProbeCamera(Camera camera)
        {
            // CameraType.Reflection is not exposed in this version. Explicit
            // child cameras are tagged separately through CameraRoles.Claim.
            if (!camera) return false;
            var target = camera.targetTexture;
            // On the KK player the six internal faces are CameraType.Game
            // into square 2D buffers, not cube targets. The owning probe
            // additionally checks position and face size before touching sky.
            return target && (target.dimension == TextureDimension.Cube ||
                (target.width == target.height && camera.cameraType == CameraType.Game &&
                 (camera.hideFlags & HideFlags.HideAndDontSave) == HideFlags.HideAndDontSave &&
                 camera.name == "Reflection Probes Camera"));
        }

        // Unity 5.6 has no AssetBundle.GetAllLoadedAssetBundles or Shader.GetDependency.
        // Keep private helper shaders outside Studio/ME, with no global shader name search.
        static readonly Dictionary<string,Shader> shaders = new Dictionary<string,Shader>();
        public static Shader Helper(string asset)
        {
            Shader sh;
            if (!shaders.TryGetValue(asset,out sh) || !sh) {
                var assembly = typeof(Unity56).Assembly;
                AssetBundle helpers;
                using (var stream = assembly.GetManifestResourceStream("Tom.KK56.Helpers")) {
                    if (stream == null) return null;
                    using (var reader = new System.IO.BinaryReader(stream))
                        helpers = AssetBundle.LoadFromMemory(reader.ReadBytes(checked((int)stream.Length)));
                }
                if (!helpers) return null;
                try {
                    sh = helpers.LoadAsset<Shader>(asset);
                    if (sh) shaders[asset] = sh;
                } finally { helpers.Unload(false); }
            }
            return sh;
        }
    }
}
