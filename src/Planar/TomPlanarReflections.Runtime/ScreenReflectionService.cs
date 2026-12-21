using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar {
    // One instance per enabled scene setting, not per installed plugin.
    public sealed class ScreenReflectionService : IDisposable {
        sealed class State {
            public Camera camera;public bool addedDepth,capture;
            public ScreenReflectionInvocation invocation,suspended;
            public readonly List<ScreenReflectionDraw> draws=new List<ScreenReflectionDraw>();
        }
        readonly Dictionary<long,State> live=new Dictionary<long,State>();
        readonly Func<Camera,bool> isSource,isCapture;
        readonly Func<bool> loading;
        readonly Renderer owner;
        readonly Material depth;
        readonly ScreenReflectionTrace trace;
        readonly List<Material> slots=new List<Material>();
        IDisposable hook;
        RendererInterest interest;
        public long RenderCount {get;private set;}
        public long LastInvocation {get;private set;}
        public int LastWidth {get;private set;}
        public int LastHeight {get;private set;}
        public int LastTraceWidth {get;private set;}
        public int LastTraceHeight {get;private set;}
        public bool LastCapture {get;private set;}
        public bool LastRequestedDepth {get;private set;}
        public int LastSteps {get{return trace.LastSteps;}}
        public float LastDistance {get{return trace.LastDistance;}}
        public float LastThickness {get{return trace.LastThickness;}}
        // Same ceiling as the scene control. Only capture overrides its live budget.
        const float CaptureDistance=100f;
        public Func<Camera,bool> IsCoveragePass {private get;set;}
        public long CoveragePassCount {get;private set;}
        public static Func<Camera,bool> CoverageDetector(Type renderer){
            if(renderer==null)return null;
            var method=renderer.GetMethod("PerformRgCapture",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic,
                null,new[]{typeof(int),typeof(int),typeof(Color)},null);
            if(method==null || method.ReturnType!=typeof(RenderTexture))return null;
            return delegate(Camera c){
                if(!c || !c.targetTexture || c.clearFlags!=CameraClearFlags.Color ||
                    (c.backgroundColor!=Color.red && c.backgroundColor!=Color.green))return false;
                // Color alone is not an identifier: a user's red background in
                // None mode must still reflect. Read the current managed caller,
                // without modifying either capture provider or sharing hit history.
                var stack=new System.Diagnostics.StackTrace(false);
                for(int i=0;i<stack.FrameCount;i++)if(method.Equals(stack.GetFrame(i).GetMethod()))return true;
                return false;
            };
        }
        public int LiveCount {get{return live.Count;}}
        public ScreenReflectionService(Renderer settings,ComputeShader shader,Shader depthCopy,
            Func<Camera,bool> source,Func<Camera,bool> capture,Func<bool> load) {
            if(!settings || !depthCopy || source==null || capture==null)throw new ArgumentException("Missing SSR settings resources");
            owner=settings;isSource=source;isCapture=capture;loading=load;
            trace=new ScreenReflectionTrace(shader);depth=new Material(depthCopy){hideFlags=HideFlags.HideAndDontSave};
            try{
                interest=SceneDiscovery.WatchShaders("Screen reflection receivers",Supports);
                SceneDiscovery.PrimeLoadedHierarchy();
                hook=UnityCameraHub.Register(this,"Opaque screen reflections",320,Prepare,Begin,End);
            }catch{Dispose();throw;}
        }
        static bool Supports(Material m) {
            if(!m || !m.HasProperty("_SSRWeight"))return false;
            switch(m.shader.name){case "tom/BSDF":case "tom/BSDFCutout":case "tom/BSDFTess":case "tom/BSDFCutoutTess":return true;default:return false;}
        }
        void Prepare(RenderContext ctx) {
            var c=UnityCameraHub.Camera(ctx);
            if(c){
                bool nested=false;ScreenReflectionInvocation parent=null;
                foreach(var prior in live.Values)if(prior.camera==c){nested=true;
                    if(prior.invocation!=null && prior.invocation.Installed)parent=prior.invocation;}
                if(nested){if(parent!=null)parent.Suspend();live.Add(ctx.Id,new State{camera=c,suspended=parent});return;}
            }
            if(!c || !owner || !owner.enabled || !owner.gameObject.activeInHierarchy || !owner.sharedMaterial ||
                owner.sharedMaterial.GetFloat("_ScreenReflectionEnabled")<.5f || (loading!=null && loading()) ||
                (ctx.Role&(CameraRole.Probe|CameraRole.Reflection|CameraRole.Planar|CameraRole.SceneView|CameraRole.Preview))!=0 ||
                c.stereoEnabled || c.actualRenderingPath!=RenderingPath.Forward || !c.allowHDR ||
                SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)return;
            bool capture=(ctx.Role&CameraRole.Capture)!=0 || isCapture(c);
            if((!capture && !isSource(c)) || (capture && CaptureJobs.RejectOwnedPublication(c)) || !interest.Affects(c))return;
            var state=new State{camera=c,capture=capture};
            var frustum=GeometryUtility.CalculateFrustumPlanes(c);
            for(int i=0;i<interest.Count;i++){
                var r=interest[i];
                if(!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy ||
                    (c.cullingMask&(1<<r.gameObject.layer))==0 || !GeometryUtility.TestPlanesAABB(frustum,r.bounds))continue;
                r.GetSharedMaterials(slots);
                for(int k=0;k<slots.Count;k++){
                    var m=slots[k];if(!Supports(m) || m.renderQueue>2500)continue;
                    if(m.GetFloat("_ReflectionIntensity")<=0 || m.GetFloat("_ReflectionsEnabled")<.5f ||
                        m.GetFloat("_SSRWeight")<=0 || m.GetFloat("_DebugView")>.5f)continue;
                    int a=m.FindPass("TomScreenReceiver"),b=m.FindPass("TomScreenResolve");
                    if(a>=0 && b>=0)state.draws.Add(new ScreenReflectionDraw{renderer=r,material=m,slot=k,frames=a,resolve=b});
                }
            }
            if(state.draws.Count==0)return;
            live.Add(ctx.Id,state);
            state.addedDepth=(c.depthTextureMode&DepthTextureMode.Depth)==0;
            if(state.addedDepth)c.depthTextureMode|=DepthTextureMode.Depth;
        }
        void Begin(RenderContext ctx){
            State s;if(!live.TryGetValue(ctx.Id,out s) || s.draws.Count==0)return;
            var m=owner?owner.sharedMaterial:null;if(!m || !s.camera)return;
            var c=s.camera;var rt=c.targetTexture;
            if(c.rect!=new Rect(0,0,1,1))return; // No sampling an unqualified atlas or cropped viewport.
            int w=rt?rt.width:c.pixelWidth,h=rt?rt.height:c.pixelHeight;
            bool matte=s.capture && IsCoveragePass!=null && IsCoveragePass(c);
            s.invocation=new ScreenReflectionInvocation(c,w,h,s.capture?1:m.GetFloat("_ScreenReflectionLiveScale"),
                s.capture?ScreenReflectionTrace.MaxSteps:Mathf.RoundToInt(m.GetFloat("_ScreenReflectionSteps")),
                s.capture?CaptureDistance:m.GetFloat("_ScreenReflectionDistance"),
                m.GetFloat("_ScreenReflectionThickness"),depth,trace,s.draws,matte);
            if(matte)++CoveragePassCount;
            ++RenderCount;
            LastInvocation=ctx.Id;LastWidth=w;LastHeight=h;
            LastTraceWidth=s.invocation.BaseHits.width;LastTraceHeight=s.invocation.BaseHits.height;
            LastCapture=s.capture;LastRequestedDepth=s.addedDepth;
        }
        static void Close(State s){
            if(s.invocation!=null)s.invocation.Dispose();
            if(s.camera && s.addedDepth)s.camera.depthTextureMode&=~DepthTextureMode.Depth;
        }
        void End(RenderContext ctx,bool aborted){State s;if(live.TryGetValue(ctx.Id,out s)){live.Remove(ctx.Id);Close(s);
            if(s.suspended!=null)s.suspended.Resume();}}
        public void Dispose(){
            if(hook!=null){hook.Dispose();hook=null;}
            foreach(var s in live.Values)Close(s);live.Clear();
            if(interest!=null){interest.Dispose();interest=null;}
            if(depth)UnityEngine.Object.Destroy(depth);
        }
    }
}
