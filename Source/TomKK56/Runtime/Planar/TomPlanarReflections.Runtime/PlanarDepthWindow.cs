using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar {
    internal static class PlanarDepthWindow {
        public static Material Create() {
            var shader=Unity56.Helper("PlanarDepthWindow");
            if (!shader || !shader.isSupported) throw new InvalidOperationException("Missing depth window helper");
            return new Material(shader){hideFlags=HideFlags.HideAndDontSave};
        }
        public static void Copy(CommandBuffer cb,Material mat,RenderTexture input,int offset){
            var block=new MaterialPropertyBlock();block.SetTexture("_WindowDepth",input);block.SetFloat("_WindowOffset",offset);
            cb.DrawProcedural(Matrix4x4.identity,mat,0,MeshTopology.Triangles,3,1,block);
        }
    }
}
