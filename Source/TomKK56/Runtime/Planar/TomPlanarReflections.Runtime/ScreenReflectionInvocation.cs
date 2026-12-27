using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar {
    public struct ScreenReflectionDraw {
        public Renderer renderer;
        public Material material;
        public int slot,frames,resolve;
    }
    // Scoped to ONE source render. Only construct after a live settings carrier,
    // supported camera and visible receiver have been established by the owner.
    public sealed class ScreenReflectionInvocation : IDisposable {
        const CameraEvent Stage=CameraEvent.AfterForwardOpaque;
        readonly List<RenderTexture> targets=new List<RenderTexture>();
        readonly List<ReflectionProbeBlendInfo> probes=new List<ReflectionProbeBlendInfo>(4);
        readonly Camera camera;
        CommandBuffer cb;
        bool installed;
        internal bool Installed {get{return installed;}}
        public RenderTexture BaseHits {get;private set;}
        public RenderTexture CoatHits {get;private set;}
        public RenderTexture BaseFrame {get;private set;}
        public RenderTexture Depth {get;private set;}
        public RenderTexture SceneLinear {get;private set;}

        RenderTexture Get(int w,int h,RenderTextureFormat f,int depth=0,bool rw=false,bool mip=false){
            if(w>SystemInfo.maxTextureSize || h>SystemInfo.maxTextureSize || !SystemInfo.SupportsRenderTextureFormat(f))
                throw new NotSupportedException("Unsupported full source extent or SSR texture format");
            var t = new RenderTexture(w,h,depth,f,RenderTextureReadWrite.Linear) {
                name="Tom SSR", hideFlags=HideFlags.HideAndDontSave,
                useMipMap=mip,autoGenerateMips=mip,enableRandomWrite=rw,antiAliasing=1
            };
            targets.Add(t);t.filterMode=mip?FilterMode.Trilinear:FilterMode.Point;
            t.wrapMode=TextureWrapMode.Clamp;
            if(!t.IsCreated() && !t.Create())throw new NotSupportedException("SSR target allocation: "+f);
            if(t.width!=w || t.height!=h || t.format!=f || t.sRGB || t.enableRandomWrite!=rw)
                throw new NotSupportedException("SSR target descriptor was not honored: "+f);
            return t;
        }
        // DrawRenderer is not a contract for Unity's native per-renderer probe
        // bindings in a custom pass. Bind at draw granularity, including decode.
        void Cubes(Renderer r,bool pinned){
            var sky=ReflectionProbe.defaultTexture;
            cb.SetGlobalTexture("_TomSSRSky",sky);
            cb.SetGlobalVector("_TomSSRSkyDecode",ReflectionProbe.defaultTextureHDRDecodeValues);
            probes.Clear();
            if(r.reflectionProbeUsage!=ReflectionProbeUsage.Off)r.GetClosestReflectionProbes(probes);
            float sum=0;var weights=Vector4.zero;int slot=0;
            foreach(var p in probes){
                if(!p.probe || !p.probe.texture || p.weight<=0)continue;
                string key=slot==0?"_TomSSRA":"_TomSSRB";var t=p.probe;
                cb.SetGlobalTexture(slot==0?"_TomSSRCubeA":"_TomSSRCubeB",t.texture);
                cb.SetGlobalVector(key+"Decode",t.textureHDRDecodeValues);
                Vector4 pos=t.transform.position;pos.w=t.boxProjection?1:0;cb.SetGlobalVector(key+"Pos",pos);
                cb.SetGlobalVector(key+"BoxMin",t.bounds.min);cb.SetGlobalVector(key+"BoxMax",t.bounds.max);
                weights[slot]=r.reflectionProbeUsage==ReflectionProbeUsage.Simple?1:p.weight;
                sum+=weights[slot];slot++;
                if(slot==2 || r.reflectionProbeUsage==ReflectionProbeUsage.Simple)break;
            }
            if(sum>1 || (sum>0 && r.reflectionProbeUsage==ReflectionProbeUsage.BlendProbes))weights/=sum;
            weights.w=pinned && (sky || slot!=0)?1:0;
            cb.SetGlobalVector("_TomSSRLocalWeights",weights);
        }
        public ScreenReflectionInvocation(Camera camera,int w,int h,float scale,int steps,float length,float thickness,
            Material depthCopy,ScreenReflectionTrace trace,IList<ScreenReflectionDraw> draws)
            :this(camera,w,h,scale,steps,length,thickness,depthCopy,trace,draws,false){}
        internal ScreenReflectionInvocation(Camera camera,int w,int h,float scale,int steps,float length,float thickness,
            Material depthCopy,ScreenReflectionTrace trace,IList<ScreenReflectionDraw> draws,bool coverageOnly) {
            if(!camera || !depthCopy || trace==null || draws==null || draws.Count==0 || w<1 || h<1)
                throw new ArgumentException("Incomplete screen reflection invocation");
            this.camera=camera;
            try{
                int x=Mathf.Max(1,Mathf.CeilToInt(w*Mathf.Clamp(scale,.25f,1))),y=Mathf.Max(1,Mathf.CeilToInt(h*Mathf.Clamp(scale,.25f,1)));
                Depth=Get(w,h,RenderTextureFormat.RFloat);SceneLinear=Get(w,h,RenderTextureFormat.ARGBHalf,0,false,true);
                BaseFrame=Get(w,h,RenderTextureFormat.ARGBHalf,24);var coat=Get(w,h,RenderTextureFormat.ARGBHalf);
                BaseHits=Get(x,y,RenderTextureFormat.ARGBHalf,0,true);CoatHits=Get(x,y,RenderTextureFormat.ARGBHalf,0,true);
                cb=new CommandBuffer{name="Tom screen reflections: fresh opaque source / trace / resolve"};
                var snapshot=Get(w,h,RenderTextureFormat.ARGBHalf);
                cb.Blit(BuiltinRenderTextureType.CameraTarget,snapshot);
                cb.Blit(null,Depth,depthCopy,0);cb.SetGlobalTexture("_TomSSRSourceDepth",Depth);
                cb.SetGlobalTexture("_TomSSRSceneSnapshot",snapshot);
                cb.Blit(null,SceneLinear,depthCopy,1); // 5.6 builds the mip chain on render target switch.
                cb.SetRenderTarget(new RenderTargetIdentifier[]{BaseFrame,coat},BaseFrame);
                cb.ClearRenderTarget(true,true,Color.clear);
                foreach(var d in draws)cb.DrawRenderer(d.renderer,d.material,d.slot,d.frames);
                // D3D11 on Unity 5.6 keeps both receiver MRTs bound as outputs
                // across DispatchCompute. End the write before binding their SRVs.
                cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                trace.Record(cb,GL.GetGPUProjectionMatrix(camera.projectionMatrix,camera.targetTexture || camera.allowHDR),
                    camera.orthographic,camera.nearClipPlane,Depth,SceneLinear,BaseFrame,coat,BaseHits,CoatHits,steps,length,thickness);
                cb.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);
                cb.SetGlobalTexture("_TomSSRBaseHit",BaseHits);cb.SetGlobalTexture("_TomSSRCoatHit",CoatHits);
                cb.SetGlobalTexture("_TomSSRBaseFrame",BaseFrame);cb.SetGlobalTexture("_TomSSRCoatFrame",coat);
                cb.SetGlobalVector("_TomSSRResolveSize",new Vector4(w,h,x,y));
                // A chroma coverage measurement is not the delivered color draw.
                // Trace this invocation freshly, but do not feed reflected radiance
                // into the two samples from which Screencap estimates opacity.
                Renderer lastBound=null;bool lastPinned=false;
                if(!coverageOnly)foreach(var d in draws){
                    bool nativeControls=d.material.IsKeywordEnabled(MaterialReflectionPolicy.Keyword);
                    cb.SetGlobalFloat("_TomSSRNativeControls",nativeControls?1:0);
                    // A raw external float write can precede ME's derived keyword.
                    // In that interval native ForwardBase still uses the unedited cube.
                    bool pinned=nativeControls || !MaterialReflectionPolicy.IsCustom(d.material);
                    if(d.renderer!=lastBound || lastPinned!=pinned){Cubes(d.renderer,pinned);lastBound=d.renderer;lastPinned=pinned;}
                    cb.SetGlobalFloat("_TomSSRBoundPlane",d.material.IsKeywordEnabled("TOM_BSDF_PLANAR_REFLECTION")?1:0);
                    cb.DrawRenderer(d.renderer,d.material,d.slot,d.resolve);
                }
                // These names are private to the replay. Unbind before returning pooled resources.
                foreach(string name in new[]{"_TomSSRBaseHit","_TomSSRCoatHit","_TomSSRBaseFrame","_TomSSRCoatFrame","_TomSSRSourceDepth",
                    "_TomSSRSky","_TomSSRCubeA","_TomSSRCubeB","_TomSSRSceneSnapshot"})cb.SetGlobalTexture(name,BuiltinRenderTextureType.None);
                cb.SetGlobalVector("_TomSSRResolveSize",Vector4.zero);cb.SetGlobalFloat("_TomSSRBoundPlane",0);
                cb.SetGlobalFloat("_TomSSRNativeControls",0);
                cb.SetGlobalVector("_TomSSRLocalWeights",Vector4.zero);
                camera.AddCommandBuffer(Stage,cb);installed=true;
            }catch{Dispose();throw;}
        }
        public void Suspend(){if(installed && camera)camera.RemoveCommandBuffer(Stage,cb);installed=false;}
        public void Resume(){if(!installed && cb!=null && camera){camera.AddCommandBuffer(Stage,cb);installed=true;}}
        public void Dispose(){
            Suspend();
            if(cb!=null){cb.Release();cb=null;}
            foreach(var t in targets)if(t) {
                t.Release();
                if (Application.isPlaying) UnityEngine.Object.Destroy(t); else UnityEngine.Object.DestroyImmediate(t);
            }
            targets.Clear();
            BaseHits=null;CoatHits=null;Depth=null;SceneLinear=null;BaseFrame=null;
        }
    }
}
