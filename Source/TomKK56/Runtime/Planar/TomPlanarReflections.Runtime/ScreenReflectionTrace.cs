using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar {
    // Input images are immutable and refer to one source invocation, including
    // during Screencap's red/green/black stages. Never retain a previous hit.
    public sealed class ScreenReflectionTrace {
        readonly ComputeShader shader;
        readonly int kernel;
        internal const int MaxSteps=128;
        internal int LastSteps {get;private set;}
        internal float LastDistance {get;private set;}
        internal float LastThickness {get;private set;}
        public ScreenReflectionTrace(ComputeShader shader) {
            if(!shader || !SystemInfo.supportsComputeShaders) throw new NotSupportedException("Screen reflection compute");
            this.shader=shader; kernel=shader.FindKernel("Trace");
        }
        public void Record(CommandBuffer cb, Matrix4x4 projection, bool ortho, float near,
            Texture depth, Texture linearColor, Texture baseFrame, Texture coatFrame,
            RenderTexture baseHit, RenderTexture coatHit, int steps, float metres, float thickness) {
            if(cb==null || !depth || !linearColor || !baseFrame || !coatFrame || !baseHit || !coatHit)
                throw new ArgumentException("Incomplete screen reflection packet");
            if(baseHit==coatHit || !baseHit.enableRandomWrite || !coatHit.enableRandomWrite ||
                !baseHit.IsCreated() || !coatHit.IsCreated() ||
                baseHit.width!=coatHit.width || baseHit.height!=coatHit.height)
                throw new ArgumentException("Invalid trace targets");
            int w=depth.width,h=depth.height;
            foreach(Texture t in new[]{linearColor,baseFrame,coatFrame})
                if(t.width!=w || t.height!=h) throw new ArgumentException("Source resolution mismatch");
            cb.SetComputeVectorParam(shader,"SourceDimensions",new Vector4(w,h,0,0));
            cb.SetComputeVectorParam(shader,"TraceDimensions",new Vector4(baseHit.width,baseHit.height,0,0));
            Matrix4x4 inverse = projection.inverse;
            for (int row = 0; row != 4; ++row) {
                cb.SetComputeVectorParam(shader, "Projection" + row, projection.GetRow(row));
                cb.SetComputeVectorParam(shader, "InvProjection" + row, inverse.GetRow(row));
            }
            steps=Mathf.Clamp(steps,2,MaxSteps);
            cb.SetComputeIntParam(shader,"Steps",steps);
            cb.SetComputeIntParam(shader,"ReversedZ",SystemInfo.usesReversedZBuffer?1:0);
            cb.SetComputeIntParam(shader,"Orthographic",ortho?1:0);
            cb.SetComputeIntParam(shader,"LastColorMip",Unity56.Mips(linearColor)-1);
            cb.SetComputeFloatParam(shader,"NearClip",near);
            cb.SetComputeFloatParam(shader,"MaxDistance",metres);
            cb.SetComputeFloatParam(shader,"Thickness",thickness);
            cb.SetComputeTextureParam(shader,kernel,"NativeDepth",depth);
            cb.SetComputeTextureParam(shader,kernel,"SceneLinear",linearColor);
            cb.SetComputeTextureParam(shader,kernel,"BaseFrame",baseFrame);
            cb.SetComputeTextureParam(shader,kernel,"CoatFrame",coatFrame);
            cb.SetComputeTextureParam(shader,kernel,"BaseHit",baseHit);
            cb.SetComputeTextureParam(shader,kernel,"CoatHit",coatHit);
            cb.DispatchCompute(shader,kernel,(baseHit.width+7)/8,(baseHit.height+7)/8,1);
            LastSteps=steps;LastDistance=metres;LastThickness=thickness;
        }
    }
}
