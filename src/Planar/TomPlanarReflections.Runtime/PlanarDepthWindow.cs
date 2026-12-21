using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar {
    internal static class PlanarDepthWindow {
        public static Material Create() {
            var asm=typeof(PlanarDepthWindow).Assembly;
            using(var s=asm.GetManifestResourceStream("TomPlanar.DepthWindow")){
                if(s==null)throw new InvalidOperationException("Missing planar depth window");
                var b=new byte[checked((int)s.Length)];int n=0;
                while(n<b.Length){int got=s.Read(b,n,b.Length-n);if(got==0)throw new System.IO.EndOfStreamException();n+=got;}
                var ab=AssetBundle.LoadFromMemory(b);
                if(!ab)throw new InvalidOperationException("Invalid planar depth window");
                try{var sh=ab.LoadAsset<Shader>("Assets/PlanarDepthWindow.shader");
                    if(!sh||!sh.isSupported)throw new InvalidOperationException("Unsupported planar depth window");
                    return new Material(sh){hideFlags=HideFlags.HideAndDontSave};
                }finally{ab.Unload(false);}
            }
        }
        public static void Copy(CommandBuffer cb,Material mat,RenderTexture input,int offset){
            var block=new MaterialPropertyBlock();block.SetTexture("_WindowDepth",input);block.SetFloat("_WindowOffset",offset);
            cb.DrawProcedural(Matrix4x4.identity,mat,0,MeshTopology.Triangles,3,1,block);
        }
    }
}
