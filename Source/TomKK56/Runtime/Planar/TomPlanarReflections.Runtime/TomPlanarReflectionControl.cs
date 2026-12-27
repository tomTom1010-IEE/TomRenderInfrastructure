using System;
using System.Collections.Generic;
using TomRenderInfrastructure;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TomRenderInfrastructure.Planar
{
    // Runtime identity reserved for the future Studio carrier. This prototype owns
    // its instance and resources; it never registers a prefab or modifies a scene asset.
    public sealed class TomPlanarReflectionControl : MonoBehaviour
    {
        const string Key = "TOM_BSDF_PLANAR_REFLECTION", Weight = "_PlanarReflectionWeight";
        const CameraRole Planar = CameraRole.Planar;
        // Unity 5.6 forbids Shader API calls during MonoBehaviour construction.
        static class Ids
        {
            static Ids() { }
            internal static readonly int ColorId = Shader.PropertyToID("_TomPlanarColor");
            internal static readonly int VP = Shader.PropertyToID("_TomPlanarGpuVP");
            internal static readonly int InvVP = Shader.PropertyToID("_TomPlanarInverseGpuVP");
            internal static readonly int DepthId = Shader.PropertyToID("_TomPlanarDepth");
            internal static readonly int SizeId = Shader.PropertyToID("_TomPlanarTexelSize");
            internal static readonly int DepthParams = Shader.PropertyToID("_TomPlanarDepthParams");
            internal static readonly int Mips = Shader.PropertyToID("_TomPlanarMipCount");
            internal static readonly int Extent = Shader.PropertyToID("_TomPlanarExtentFade");
            internal static readonly int UV = Shader.PropertyToID("_TomPlanarUvScaleBias");
            internal static readonly int Plane = Shader.PropertyToID("_TomPlanarPlane");
            internal static readonly int Params = Shader.PropertyToID("_TomPlanarParams");
            internal static readonly int AxisX = Shader.PropertyToID("_TomPlanarAxisX");
            internal static readonly int AxisZ = Shader.PropertyToID("_TomPlanarAxisZ");
            internal static readonly int RangeId = Shader.PropertyToID("_TomPlanarRange");
            internal static readonly int EyeId = Shader.PropertyToID("_TomPlanarCaptureEye");
        }
        public Camera source;
        // Applies only to creation. Missing fields on existing cards/requests stay off.
        public const bool NewPlaneIncludesTransparent=true;
        public PlanarCarriers Registry;
        PlanarCarriers.Item selected;
        PlanarLayers prepared;
        public string SelectedId {get{return selected==null?"":selected.id;}}
        public void PrepareCarrierLayers(bool needed){
            if(needed && prepared==null)prepared=new PlanarLayers();
            if(needed)prepared.PrimeIfNeeded();
            if(!needed && prepared!=null){if(content==prepared)SetContent(false,false);prepared.Dispose();prepared=null;}
        }
        public Func<Camera,bool> screenshot;
        public Func<bool> holdNativeLoad;
        CaptureClear captureClear;
        public void JoinCaptureAtPre(){if(captureClear!=null)captureClear.Begin();}
        public float tolerance = .1f, bias = .02f, liveScale = .5f;
        public int layers = -1;
        public string receiver = "";
        bool includeAlpha,includeParticles;
        string particleRoot="";
        PlanarLayers content;
        public bool TransparentEnabled {get{return includeAlpha;}}
        public bool RainEnabled {get{return includeParticles;}}
        public int LayerDraws {get;private set;}
        public string LayerStatus {get;private set;}
        bool traceNext;
        public long LayerTraceInvocation {get;private set;}
        public LayerWitness[] LayerTrace {get;private set;}
        public void RequestLayerTrace(){traceNext=true;}
        public void SetContent(bool alpha,bool particles,string root=""){
            root=root??"";
            if(alpha==includeAlpha && particles==includeParticles && root==particleRoot)return;
            DropTargets();ClearParked();sourceW=sourceH=0;
            if(content!=null){if(content!=prepared)content.Dispose();content=null;}
            includeAlpha=alpha;includeParticles=particles;particleRoot=root;LayerDraws=0;LayerStatus="disabled";Invalidate(14);
            if(registration!=null && (alpha||particles))content=prepared??new PlanarLayers();
        }
        public float overrideWeight = -1;
        public long mirrorRenders, copies, mipGenerations, publications, allocations, faults, scopedWrites;
        public int width, height, lastTargets;
        public string reason = "disabled";
        public long lastInvocation;
        // Historical counters only. Never retain a published texture after its owner exits.
        public long lastChild, peakReservedBytes;
        public int lastCamera,lastGeneration,lastTarget,lastFrame,lastQuality,lastFlags,lastSourceWidth,lastSourceHeight;
        public int lastShotWidth,lastShotHeight,lastShotSourceWidth,lastShotSourceHeight,lastShotTarget;
        public long lastShotInvocation;
        IDisposable registration, role;
        RendererInterest interest;
        Camera mirror;
        RenderTexture frame, color, depthWrite, depth,pyramidScratch;
        RenderTexture captureDepth;
        Material depthWindow;
        Matrix4x4 logicalProjection;
        public int lastShotWorkWidth,lastShotWorkHeight;
        Material pyramid;
        long childId,completedChild;
        public long estimatedBytes {get;private set;}
        public sealed class Packet
        {
            public readonly int camera,generation,target,frame,width,height,flags,quality;
            public readonly long invocation,capture;
            public readonly Matrix4x4 gpuVP,inverse;
            public readonly RenderTexture color,depth;
            internal Packet(RenderContext c,long child, Matrix4x4 vp,RenderTexture rgb, RenderTexture z,bool shot,bool sky,bool mipped){
                camera=c.CameraId;generation=c.CameraGeneration;target=c.TargetId;frame=c.Frame;
                invocation=c.Id;capture=child;gpuVP=vp;inverse=vp.inverse;color=rgb;depth=z;
                width=rgb.width;height=rgb.height;flags=1|8|16|32|(mipped?4:0)|(z?2:0)|(sky?64:0);quality=shot?2:1;
            }
        }
        public Packet Current {get;private set;}
        double[] times,nestedTimes;
        PlanarGpuTimer gpu;
        PlanarGpuTimer sparse;
        PlanarScalePolicy policy;
        bool sampleNow,poolAllowed,stalled;
        int sourceW,sourceH,tick,miss;
        long cursor;
        double lastGood;
        public void ConfigureAdaptive(bool on,double budget){
            if(!(budget>=.25 && budget<=32))throw new ArgumentOutOfRangeException("budget");
            ResetLane();ClearParked();activeTier=-1;
            policy=on?new PlanarScalePolicy(budget):null;sourceW=sourceH=0;Invalidate(14);
        }
        void ResetLane(){
            if(sparse!=null){sparse.Dispose();sparse=null;}
            cursor=0;tick=miss=0;stalled=sampleNow=false;
            if(gpu!=null)gpu.ResetSamples();
        }
        public PlanarScaleStatus ReadScale(){
            var p=policy;
            return new PlanarScaleStatus{enabled=p!=null,scale=p==null?liveScale:PlanarScalePolicy.Scales[p.tier],
                budgetMs=p==null?0:p.budget,medianMirrorMs=p==null?-1:p.median,
                state=p==null?"fixed":p.state,switches=p==null?0:p.switches,acceptedSamples=p==null?0:p.samples,
                overBudget=p!=null && p.median>p.budget,floorOverBudget=p!=null && p.tier==2 && p.median>p.budget};
        }
        float LiveResolution(Camera cam){
            sampleNow=false;if(policy==null)return liveScale;
            if(sourceW!=cam.pixelWidth || sourceH!=cam.pixelHeight){
                ClearParked();if(activeTier>=0)DropTargets();
                ResetLane();sourceW=cam.pixelWidth;sourceH=cam.pixelHeight;
                long sum=0;
                foreach(float scale in PlanarScalePolicy.Scales){
                    int w,h;Size(sourceW,sourceH,false,scale,out w,out h);sum+=BudgetBytes(w,h,true)+(content!=null?(long)w*h*6:0);
                }
                poolAllowed=sum<=128L*1048576;
                policy.Fallback(poolAllowed?"warming":"pool-budget-fixed");
            }
            if(!poolAllowed || stalled)return .5f;
            if(gpu==null && sparse==null)sparse=new PlanarGpuTimer(this,source,true);
            var meter=gpu??sparse;
            double now=(double)Clock()/System.Diagnostics.Stopwatch.Frequency;
            if(tick==0)lastGood=now;
            sampleNow=(tick++%4)==0;
            if(sampleNow){
                double ms;
                if(meter.TryMirror(ref cursor,out ms) && ms>0){
                    miss=0;lastGood=now;
                    if(policy.Sample(ms,now))meter.ResetSamples();
                }else ++miss;
                if(meter.Error!=null || (miss>=32 && now-lastGood>=3)){
                    policy.Fallback(meter.Error!=null?"unsupported-fixed":"stale-fixed");
                    if(sparse!=null){sparse.Dispose();sparse=null;}
                    stalled=true;sampleNow=false;
                }
            }
            return PlanarScalePolicy.Scales[policy.tier];
        }
        PlanarCpuTrace cpuTrace;
        public bool testNoShadows,testCadence;
        public int testPixelLights=-1;
        public float testDistance;
        // N, F (0 = unlimited), near fade, far fade. Artistic limits also apply to captures.
        public Vector4 rangeMetres {get;private set;}
        bool hasRange,seedActive,countDue=true;
        Vector3 captureEye;
        int farCount;
        long countedAt;
        readonly Plane[] rangePlanes=new Plane[6];
        public static bool ValidRange(Vector4 r){
            for(int i=0;i<4;i++)if(!(r[i]>=0 && r[i]<=10000))return false;
            return r.y==0 || (r.x<r.y && (r.x==0 || r.x+r.z<=r.y));
        }
        public void SetRange(Vector4 r){
            if(!ValidRange(r))throw new ArgumentOutOfRangeException("range");
            if(rangeMetres.Equals(r))return;
            rangeMetres=r;hasRange=r.x>0 || r.y>0;
            countDue=true;farCount=0;countedAt=0;Invalidate(14);
        }
        public void RequestCullCount(){countDue=true;}
        int lastRefresh=-1;
        [Serializable] public sealed class RefreshStatus {
            public int interval,imageAge,lastDecisionAge;
            public long fresh,reused;
            public long lastLimitedInvocation;
            public float lastLimitedFarM,lastLimitedEyeX,lastLimitedEyeY,lastLimitedEyeZ;
            public float nearM,farM,nearFadeM,farFadeM;
            public int culledRenderers;
            public long culledCountInvocation;
            public string lastReason;
            public string[] reasons;
            public long[] counts;
        }
        static readonly string[] causes={"initial","interval","camera","movement","rotation","projection","size-or-target","plane","tier","scene","resource","capture","return-from-capture","demand","settings","every-frame","fault"};
        readonly long[] reasonCount=new long[causes.Length];
        int cadence=1,cachedFrame=-1,invalidate=0,lastAge=-1,lastCause;
        long freshFrames,reuseFrames;
        long limitedInvocation;
        float limitedFar;
        Vector3 limitedEye;
        Packet cached;
        Vector3 atEye,atPlane,atNormal;
        Quaternion atRotation;
        Matrix4x4 atProjection;
        int atWidth,atHeight,atLayers;
        float atBias,atTolerance,atDistance;
        Vector4 atEquation;
        public RefreshStatus ReadRefresh(){
            return new RefreshStatus{interval=cadence,imageAge=cachedFrame<0?-1:Time.frameCount-cachedFrame,lastDecisionAge=lastAge,
                lastLimitedInvocation=limitedInvocation,lastLimitedFarM=limitedFar,
                nearM=rangeMetres.x,farM=rangeMetres.y,nearFadeM=rangeMetres.z,farFadeM=rangeMetres.w,
                culledRenderers=farCount,culledCountInvocation=countedAt,
                lastLimitedEyeX=limitedEye.x,lastLimitedEyeY=limitedEye.y,lastLimitedEyeZ=limitedEye.z,
                fresh=freshFrames,reused=reuseFrames,lastReason=reuseLast?"reuse":causes[lastCause],reasons=causes,counts=(long[])reasonCount.Clone()};
        }
        bool reuseLast;
        public int PublishedAge(long invocation){return Current!=null && Current.invocation==invocation?lastAge:-1;}
        void Invalidate(int why){invalidate=why;cached=null;cachedFrame=-1;}
        void Loaded(Scene scene,LoadSceneMode mode){Invalidate(9);if((content!=null || prepared!=null) && (holdNativeLoad==null || !holdNativeLoad()))SceneDiscovery.PrimeLoadedHierarchy();}
        Scene boundScene;
        public bool WaitingForSource{get{return suspended;}}
        public bool Armed{get{return registration!=null;}}
        void Unloaded(Scene scene){if(scene==boundScene || scene==gameObject.scene){Retire();}else Invalidate(9);}
        void Retire(){Disarm();}
        void Changed(Scene oldScene,Scene newScene){Invalidate(9);}
        public void SetRefreshInterval(int n){
            if(n<1 || n>4)throw new ArgumentOutOfRangeException("n");
            cadence=n;Invalidate(14);
        }
        int RefreshReason(RenderContext ctx,Camera cam,Vector3 n,Vector3 eye,Quaternion rotation){
            if(cadence==1)return 15;
            if(cached==null)return invalidate;
            if(ctx.CameraId!=cached.camera || ctx.CameraGeneration!=cached.generation)return 2;
            if(cam.pixelWidth!=atWidth || cam.pixelHeight!=atHeight || ctx.TargetId!=cached.target)return 6;
            if(cam.projectionMatrix!=atProjection)return 5;
            if((transform.position-atPlane).sqrMagnitude>1e-12f || (n-atNormal).sqrMagnitude>1e-12f || bias!=atBias || tolerance!=atTolerance)return 7;
            if(atLayers!=(cam.cullingMask & layers) || atDistance!=testDistance)return 14;
            if((eye-atEye).sqrMagnitude>.025f*.025f)return 3;
            if(Quaternion.Angle(rotation,atRotation)>.5f)return 4;
            if(!mirror || !ValidTargets() || cached.color!=color || cached.depth!=depth ||
                ((cached.flags&2)!=0 && (!depth || !depthWrite)) || ((cached.flags&4)!=0 && !pyramidScratch))return 10;
            int age=ctx.Frame-cachedFrame;
            return age<0 || age>=cadence?1:-1;
        }
        Matrix4x4 previousView,previousProjection;
        public long skippedRefresh;
        public FrameInterval[] ReadFrames(){return cpuTrace==null?null:cpuTrace.Frames();}
        public NestedCpu[] ReadNestedParts(){return cpuTrace==null?null:cpuTrace.Nested();}
        public void SetFrameTrace(bool on){
            if(cpuTrace!=null){cpuTrace.Dispose();cpuTrace=null;}
            if(on)cpuTrace=new PlanarCpuTrace(this);
            lastRefresh=-1;
        }
        public PlanarGpuReport ReadGpu(){return gpu==null?null:gpu.Snapshot();}
        public void SetGpuTiming(bool on){SetGpuTiming(on,false);}
        public void SetGpuTiming(bool on,bool crossFrame){
            traceCross=crossFrame;traceRequested=on;
            if(!on && gpu==null)return;
            ResetLane();
            if(gpu!=null){gpu.Dispose();gpu=null;}
            if(on && source)gpu=new PlanarGpuTimer(this,source,false,crossFrame);
            ++tapRevision;
            if(tap!=null)RecordTap();
        }
        bool traceCross,traceRequested;
        bool suspended,resumeMeasured,resumeCross,resumeFrames,resumeCpu;
        int resumeCadence;
        WeakReference[] resumeReceivers;
        double resumeBudget;
        public void SwitchSource(Camera camera){
            if(ReferenceEquals(source,camera))return;
            if(!camera && Armed){
                resumeCadence=cadence;resumeBudget=policy==null?0:policy.budget;
                resumeMeasured=traceRequested;resumeCross=traceCross;resumeFrames=cpuTrace!=null;resumeCpu=times!=null;
                var known=new WeakReference[contributors.Count];int i=0;foreach(var r in contributors)known[i++]=new WeakReference(r);
                Retire();resumeReceivers=known;source=null;suspended=true;return;
            }
            if(suspended && camera){
                suspended=false;source=camera;if(!boundScene.isLoaded)return;
                Arm();if(resumeReceivers!=null)foreach(var item in resumeReceivers){var r=item.Target as Renderer;if(r)SceneDiscovery.NotifyRenderer(r);}
                resumeReceivers=null;ConfigureAdaptive(resumeBudget>0,resumeBudget>0?resumeBudget:6);SetRefreshInterval(resumeCadence);
                SetFrameTrace(resumeFrames);SetTiming(resumeCpu);SetGpuTiming(resumeMeasured,resumeCross);return;
            }
            bool measured=traceRequested,cross=traceCross;
            if(measured)SetGpuTiming(false);
            ReleaseSurfaces();ResetLane();sourceW=sourceH=0;lastRefresh=-1;
            source=camera;Invalidate(2);
            if(measured)SetGpuTiming(true,cross);
        }
        long timingId,beginTicks,childTicks;
        public long timingSamples {get;private set;}
        public void SetTiming(bool on){
            times=on?new double[512]:null;nestedTimes=on?new double[512]:null;timingSamples=timingId=0;
        }
        public double[] ReadServiceMs(){return ReadTimes(times);}
        public double[] ReadNestedRenderMs(){return ReadTimes(nestedTimes);}
        double[] ReadTimes(double[] ring){
            int n=times==null?0:(int)Math.Min(timingSamples,times.Length);
            var copy=new double[n];
            for(int i=0;i<n;i++)copy[i]=ring[(int)((timingSamples-n+i)%ring.Length)];
            return copy;
        }
        static long Clock(){return System.Diagnostics.Stopwatch.GetTimestamp();}
        void TimedBegin(RenderContext ctx){
            if(times==null || rendering || scopes.Count!=0 || UnityCameraHub.Camera(ctx)!=source){Begin(ctx);return;}
            long t=Clock();timingId=ctx.Id;childTicks=0;
            try{Begin(ctx);}finally{
                beginTicks=Clock()-t-childTicks;
                if(Current==null || Current.invocation!=ctx.Id || Current.quality!=1)timingId=0;
            }
        }
        void TimedEnd(RenderContext ctx,bool aborted){
            if(times==null || ctx.Id!=timingId){End(ctx,aborted);return;}
            long t=Clock();
            try{End(ctx,aborted);}finally{
                if(!aborted){long ticks=beginTicks+(Clock()-t);
                    int slot=(int)(timingSamples%times.Length);
                    times[slot]=1000.0*ticks/System.Diagnostics.Stopwatch.Frequency;
                    nestedTimes[slot]=1000.0*childTicks/System.Diagnostics.Stopwatch.Frequency;++timingSamples;}
                timingId=0;
            }
        }
        CommandBuffer tap;
        bool rendering,retirePending;
        struct Saved { public Material material; public float weight; public bool keyword; }
        sealed class Scope
        {
            internal long id;
            internal Texture oldColor,oldDepth;
            internal Matrix4x4 oldVP,oldInverse;
            internal Vector4 oldPlane, oldParams,oldSize,oldDepthParams,oldExtent,oldUV,oldRange,oldEye,oldX,oldZ;
            internal int oldMips;
            internal Packet parent;
            internal readonly List<Saved> materials = new List<Saved>();
        }
        readonly List<Material> shared = new List<Material>();
        readonly Dictionary<Material,float> targets = new Dictionary<Material,float>();
        readonly Stack<Scope> scopes = new Stack<Scope>();
        readonly Plane[] planes = new Plane[6];

        static bool Supports(Material m) { return m && m.HasProperty(Weight) && (m.shader.name=="tom/BSDF" || m.shader.name=="tom/BSDFCutout" || m.shader.name=="tom/BSDFTess" || m.shader.name=="tom/BSDFCutoutTess"); }
        public void Arm()
        {
            if (registration!=null) return;
            try {
                registration=UnityCameraHub.RegisterPlanar(this,Supports,TimedBegin,TimedEnd,out interest);
                boundScene=SceneManager.GetActiveScene();
                SceneManager.sceneLoaded+=Loaded;SceneManager.sceneUnloaded+=Unloaded;SceneManager.activeSceneChanged+=Changed;
                captureClear=CaptureClear.Connect(this);
                if(includeAlpha || includeParticles)content=prepared??new PlanarLayers();
                else if(Registry!=null)SceneDiscovery.PrimeLoadedHierarchy();
            } catch { Disarm(); throw; }
        }
        internal static bool MaterialNameMatches(string actual,string selector)
        {
            if(string.IsNullOrEmpty(selector) || actual==null) return false;
            const string suffix=" (Instance)";
            int length=actual.Length;
            while(length>selector.Length && length>=suffix.Length &&
                string.CompareOrdinal(actual,length-suffix.Length,suffix,0,suffix.Length)==0)
                length-=suffix.Length;
            return length==selector.Length && string.CompareOrdinal(actual,0,selector,0,length)==0;
        }
        bool Match(Renderer r, Material m)
        {
            if(selected!=null && (!selected.Accepts(r) || !Group(m,selected)))return false;
            if (string.IsNullOrEmpty(receiver)) return true;
            if (MaterialNameMatches(m.name,receiver)) return true;
            for(Transform t=r.transform;t;t=t.parent) if(t.name==receiver) return true;
            return false;
        }
        static bool Group(Material m,PlanarCarriers.Item v){var control=v.Material;return control && Mathf.RoundToInt(m.GetFloat("_PlanarReflectionGroup"))==Mathf.RoundToInt(control.GetFloat("_PlanarPlaneGroup"));}
        public bool HasReceiver(Camera cam,PlanarCarriers.Item v){
            if(interest==null || !interest.Affects(cam))return false;
            GeometryUtility.CalculateFrustumPlanes(cam).CopyTo(planes,0);
            if(!v.InView(planes))return false;
            for(int i=0;i<interest.Count;i++){
                var r=interest[i];if(!r || !r.enabled || !r.gameObject.activeInHierarchy ||
                    (cam.cullingMask & (1<<r.gameObject.layer))==0 || !v.Accepts(r) || !GeometryUtility.TestPlanesAABB(planes,r.bounds))continue;
                r.GetSharedMaterials(shared);foreach(var m in shared)if(Supports(m) && Group(m,v) && m.GetFloat(Weight)>0 && MaterialReflectionPolicy.AcceptsPlanar(m))return true;
            }return false;
        }
        bool Choose(Camera cam){
            var v=Registry.Select(cam,this);
            if(selected!=v)Invalidate(7);
            selected=v;if(v==null){if(mirror)ReleaseSurfaces();reason="no-eligible-plane";return false;}
            var m=v.Material;transform.position=v.pose.position;transform.up=v.normal;
            tolerance=v.extent.z;bias=m.GetFloat("_PlanarClipBias");layers=(Mathf.RoundToInt(m.GetFloat("_PlanarCaptureLayersHi"))<<16)|(Mathf.RoundToInt(m.GetFloat("_PlanarCaptureLayersLo"))&65535);
            liveScale=Mathf.Clamp(m.GetFloat("_PlanarRealtimeScale"),.25f,1);
            bool adaptive=m.GetFloat("_PlanarAdaptive")>=.5f;double budget=Mathf.Clamp(m.GetFloat("_PlanarBudget"),.25f,32);
            if(adaptive!=(policy!=null) || (adaptive && policy.budget!=budget))ConfigureAdaptive(adaptive,budget);
            int n=Mathf.Clamp(Mathf.RoundToInt(m.GetFloat("_PlanarUpdateInterval")),1,4);if(cadence!=n)SetRefreshInterval(n);
            SetRange(PlanarCarriers.Range(m));SetContent(m.GetFloat("_PlanarContentMode")>=.5f,m.GetFloat("_PlanarIncludeRain")>=.5f,v.RainRoot());
            return true;
        }
        void Collect(Camera cam)
        {
            targets.Clear();contributors.Clear();
            if(!interest.Affects(cam)) return;
            GeometryUtility.CalculateFrustumPlanes(cam).CopyTo(planes,0);
            for(int i=0;i<interest.Count;++i) {
                var r=interest[i];
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy || (cam.cullingMask & (1<<r.gameObject.layer))==0
                    || !GeometryUtility.TestPlanesAABB(planes,r.bounds)) continue;
                r.GetSharedMaterials(shared);
                foreach(var m in shared) if(Supports(m) && Match(r,m)) {
                    float w=overrideWeight>=0?overrideWeight:m.GetFloat(Weight);
                    if(w>0 && MaterialReflectionPolicy.AcceptsPlanar(m)){targets[m]=Mathf.Clamp01(w);contributors.Add(r);}
                }
            }
        }
        readonly HashSet<Renderer> contributors=new HashSet<Renderer>();
        void LateUpdate(){
            if(!Armed)return;
            if(content!=null)content.PrimeIfNeeded();
            if(!source){SwitchSource(null);return;}
            PruneDeleted();
        }
        void PruneDeleted(){
            // Studio can destroy the selected native item before it announces
            // the new scene, while the shared interest already contains new slots.
            if(selected!=null && (!selected.pose || !selected.controls)){
                if(rendering || scopes.Count!=0)return;
                selected=null;contributors.Clear();targets.Clear();lastTargets=0;
                ReleaseSurfaces();Invalidate(9);reason="carrier-destroyed";return;
            }
            if(contributors.Count==0)return;
            foreach(var r in contributors)if(r)return;
            // Only scan the existing interest after the last contributing renderer was destroyed.
            contributors.Clear();
            for(int i=0;i<interest.Count;i++){
                var r=interest[i];if(!r)continue;r.GetSharedMaterials(shared);
                foreach(var m in shared)if(Supports(m)&&Match(r,m)){ReleaseSurfaces();Invalidate(13);return;}
            }
            Retire();
        }
        void Begin(RenderContext ctx)
        {
            var cam=UnityCameraHub.Camera(ctx);
            if(rendering && cam==mirror){childId=ctx.Id;return;}
            // A camera nested after a source packet was installed must not see
            // that source's local keywords. Restore them at the matching End.
            if(scopes.Count!=0) { Suspend(ctx.Id); return; }
            if(holdNativeLoad!=null && holdNativeLoad())return;
            if(rendering || !source || !cam || (ctx.Role & (CameraRole.Reflection|Planar|CameraRole.Probe|CameraRole.Preview|CameraRole.SceneView))!=0) return;
            bool shot=(ctx.Role & CameraRole.Capture)!=0 || (screenshot!=null && screenshot(cam));
            if(shot && CaptureJobs.RejectOwnedPublication(cam))return;
            if((cam!=source && !shot) || cam.actualRenderingPath!=RenderingPath.Forward || cam.stereoEnabled
                || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11) return;
            if(Registry!=null && !Choose(cam))return;
            var n=transform.worldToLocalMatrix.transpose.MultiplyVector(Vector3.up).normalized;var pos=transform.position;
            if(!(n.sqrMagnitude>.99f) || transform.localToWorldMatrix.determinant==0){Invalidate(13);reason="invalid-plane";return;}
            var sourceInv=cam.cameraToWorldMatrix;
            var eye=sourceInv.MultiplyPoint3x4(Vector3.zero);
            var forward=sourceInv.MultiplyVector(Vector3.back);var up=sourceInv.MultiplyVector(Vector3.up);
            if(!(Vector3.Cross(forward,up).sqrMagnitude>1e-12f)){Invalidate(13);reason="invalid-view";return;}
            var rotation=Quaternion.LookRotation(forward,up);
            if(Vector3.Dot(eye-pos,n)<=bias) {if(cached!=null)Invalidate(13);reason="backside";return;}
            PruneDeleted();if(!Armed)return;
            Collect(cam); lastTargets=targets.Count;
            if(lastTargets==0){if(mirror)ReleaseSurfaces();Invalidate(13);reason="no-positive-visible-receiver";return;}
            if(!shot && testCadence && lastRefresh==Time.frameCount-1 && frame && frame.IsCreated()
                && previousView==cam.worldToCameraMatrix && previousProjection==cam.projectionMatrix){
                ++skippedRefresh;reason="cadence-cost-probe-no-publication";return;
            }
            try {
                int why=shot?11:RefreshReason(ctx,cam,n,eye,rotation);
                if(why<0){
                    var saved=cached;
                    Publish(ctx,cam,atEquation,saved.gpuVP,saved.capture,false,(saved.flags&64)!=0,(saved.flags&4)!=0);
                    lastAge=ctx.Frame-cachedFrame;reuseLast=true;++reuseFrames;reason="reused";return;
                }
                int oldTier=policy==null?-1:policy.tier;
                int w,h; Size(cam.pixelWidth,cam.pixelHeight,shot,shot?1:LiveResolution(cam),out w,out h);
                if(!shot && policy!=null && policy.tier!=oldTier){why=8;}
                if(shot && cadence>1)Invalidate(12);
                bool padded=shot && cam.targetTexture && w==cam.pixelWidth && h==cam.pixelHeight;
                Ensure(w,h,shot,!shot && policy!=null && poolAllowed?policy.tier:-1,padded);
                Vector4 eq=new Vector4(n.x,n.y,n.z,-Vector3.Dot(n,pos));
                var reflection=Reflection(eq);
                mirror.CopyFrom(cam); mirror.enabled=false; mirror.targetTexture=frame;
                if(depthWrite)mirror.SetTargetBuffers(frame.colorBuffer,(captureDepth?captureDepth:depthWrite).depthBuffer);
                mirror.rect=new Rect(0,0,1,1);mirror.allowHDR=true;mirror.allowMSAA=false;
                if(padded)mirror.aspect=cam.aspect;
                mirror.renderingPath=RenderingPath.Forward; mirror.cullingMask=cam.cullingMask & layers;
                mirror.useOcclusionCulling=false; mirror.depthTextureMode=DepthTextureMode.None;
                mirror.clearFlags=cam.clearFlags==CameraClearFlags.Skybox?CameraClearFlags.Skybox:CameraClearFlags.SolidColor;
                var sky=cam.GetComponent<Skybox>(); var ms=mirror.GetComponent<Skybox>();
                ms.material=sky && sky.enabled?sky.material:null;
                if(shot && captureClear!=null)captureClear.Apply(cam,mirror,ms);
                var view=cam.worldToCameraMatrix*reflection;
                if(hasRange){
                    var inv=view.inverse;captureEye=inv.MultiplyPoint3x4(Vector3.zero);
                    mirror.transform.SetPositionAndRotation(captureEye,Quaternion.LookRotation(inv.MultiplyVector(Vector3.back),inv.MultiplyVector(Vector3.up)));
                }else if(!shot && testDistance>0){
                    // Axial layer limits offset the oblique far plane, not a plane at D metres.
                    // Use the capture view's eye even when the source overrides its Transform.
                    var inv=view.inverse;
                    mirror.transform.SetPositionAndRotation(inv.MultiplyPoint3x4(Vector3.zero),
                        Quaternion.LookRotation(inv.MultiplyVector(Vector3.back),inv.MultiplyVector(Vector3.up)));
                    mirror.layerCullSpherical=true;
                    var limits=mirror.layerCullDistances;
                    for(int i=0;i<limits.Length;i++)
                        limits[i]=limits[i]>0?Math.Min(limits[i],testDistance):testDistance;
                    mirror.layerCullDistances=limits;
                }else{
                    mirror.transform.SetPositionAndRotation(reflection.MultiplyPoint(eye),
                        Quaternion.LookRotation(reflection.MultiplyVector(forward),reflection.MultiplyVector(up)));
                }
                mirror.worldToCameraMatrix=view;
                var p=view.MultiplyPoint(pos+n*bias);var cn=view.MultiplyVector(n).normalized;
                mirror.projectionMatrix=cam.projectionMatrix;
                var proj=mirror.CalculateObliqueMatrix(new Vector4(cn.x,cn.y,cn.z,-Vector3.Dot(cn,p)));
                logicalProjection=proj;
                mirror.projectionMatrix=proj;mirror.cullingMatrix=proj*view;
                if(rangeMetres.y>0)CullRange(ctx.Id,proj,view);
                bool seed=hasRange && depth && pyramidScratch && pyramid && pyramid.passCount>=2;
                if(seed!=seedActive){seedActive=seed;++tapRevision;RecordTap();}
                if(seed){
                    pyramid.SetTexture("_PlanarSeedColor",color);pyramid.SetTexture("_PlanarSeedDepth",depth);
                    pyramid.SetVector("_PlanarSeedRange",rangeMetres);pyramid.SetVector("_PlanarSeedEye",captureEye);
                    pyramid.SetVector("_PlanarSeedSize",new Vector4(1f/w,1f/h,SystemInfo.usesReversedZBuffer?0:1,0));
                    pyramid.SetMatrix("_PlanarSeedInverse",(GL.GetGPUProjectionMatrix(proj,true)*view).inverse);
                }
                if(content!=null){
                    bool supported=depth && pyramidScratch && pyramid.passCount>=8 && SystemInfo.supportedRenderTargetCount>=2 && SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RHalf);
                    LayerDraws=supported?content.Prepare(mirror,pyramid.shader,depth,rangeMetres,includeAlpha,includeParticles,particleRoot):0;
                    LayerStatus=supported?(LayerDraws>0?"composited":"empty"):"missing-helper-depth-or-mrt";
                }
                if(padded){var expanded=proj;expanded.SetRow(0,proj.GetRow(0)*((float)w/frame.width));
                    mirror.projectionMatrix=expanded;}
                if(content!=null)RecordTap(LayerDraws>0);
                if(shot){lastShotWorkWidth=frame.width;lastShotWorkHeight=frame.height;}
                // Take names before the nested camera can change/destroy scene objects;
                // expose the trace only after this packet was actually published.
                var witness=traceNext?(content!=null && LayerDraws>0?content.Witness():new LayerWitness[0]):null;
                var old=GL.invertCulling; var active=RenderTexture.active;
                rendering=true;childId=completedChild=0;
                if(gpu!=null)gpu.BindMirror(mirror);
                if(gpu!=null)gpu.Mark(PlanarGpuTimer.MirrorIn);
                bool sparseSample=!shot && sampleNow && sparse!=null;
                if(sparseSample)sparse.Mark(PlanarGpuTimer.Start);
                bool shadows=!shot && testNoShadows,lights=!shot && testPixelLights>=0;
                int bufferParams=0;Vector4 parentBuffers=Vector4.zero;
                if(content!=null){bufferParams=Shader.PropertyToID("_TomBSDFBufferParams");parentBuffers=Shader.GetGlobalVector(bufferParams);}
                ShadowQuality priorShadow=shadows?QualitySettings.shadows:ShadowQuality.Disable;
                int priorLights=lights?QualitySettings.pixelLightCount:0;
                try { GL.invertCulling=!old; ++mirrorRenders;
                    if(content!=null)Shader.SetGlobalVector(bufferParams,Vector4.zero);
                    if(shadows)QualitySettings.shadows=ShadowQuality.Disable;
                    if(lights)QualitySettings.pixelLightCount=Math.Min(priorLights,testPixelLights);
                    bool trace=cpuTrace!=null && cam==source && !shot;
                    if(trace)cpuTrace.Enter(mirror);
                    long t=times!=null && timingId==ctx.Id?Clock():0;
                    try{mirror.Render();}finally{if(t!=0)childTicks=Clock()-t;if(trace)cpuTrace.Leave();}
                }
                finally { GL.invertCulling=old; RenderTexture.active=active; rendering=false;
                    if(content!=null)Shader.SetGlobalVector(bufferParams,parentBuffers);
                    if(lights)QualitySettings.pixelLightCount=priorLights;
                    if(shadows)QualitySettings.shadows=priorShadow;
                    if(sparseSample)sparse.Mark(PlanarGpuTimer.Finish);
                    if(gpu!=null)gpu.Mark(PlanarGpuTimer.MirrorOut); }
                if(childId==0 || completedChild!=childId || ctx.TargetId!=(cam.targetTexture?cam.targetTexture.GetInstanceID():0) ||
                    ctx.Frame!=Time.frameCount)throw new InvalidOperationException("Stale mirror/source invocation");
                ++copies;bool mipped=pyramidScratch && Unity56.Mips(color)>1;
                if(mipped)++mipGenerations;
                if(retirePending)return;
                if(selected!=null && !selected.Enabled){Invalidate(9);return;}
                if(shot && CaptureJobs.RejectOwnedPublication(cam)){Invalidate(12);return;}
                var vp=GL.GetGPUProjectionMatrix(proj,true)*view;
                if(float.IsNaN(vp.determinant)||Mathf.Abs(vp.determinant)<1e-10f)throw new InvalidOperationException("Invalid projection");
                Publish(ctx,cam,eq,vp,childId,shot,mirror.clearFlags==CameraClearFlags.Skybox,mipped);
                if(witness!=null){traceNext=false;LayerTraceInvocation=ctx.Id;LayerTrace=witness;}
                if(!shot && testDistance>0){limitedInvocation=ctx.Id;limitedFar=testDistance;limitedEye=mirror.transform.position;}
                ++freshFrames;++reasonCount[why];lastCause=why;lastAge=0;reuseLast=false;
                if(!shot){
                    cachedFrame=ctx.Frame;
                    if(cadence>1){
                        cached=Current;atEquation=eq;atEye=eye;atRotation=rotation;
                        atPlane=pos;atNormal=n;atBias=bias;atTolerance=tolerance;atLayers=cam.cullingMask & layers;atDistance=testDistance;
                        atProjection=cam.projectionMatrix;atWidth=cam.pixelWidth;atHeight=cam.pixelHeight;
                    }
                }
                if(testCadence && !shot){lastRefresh=Time.frameCount;previousView=cam.worldToCameraMatrix;previousProjection=cam.projectionMatrix;}
            } catch(Exception ex) { Invalidate(16);++faults; reason=ex.GetBaseException().Message; End(ctx,true); }
        }
        // Unity's spherical layer test drops straddling renderers by their centre.
        // Use an enclosing axial slab in the native bounds/frustum culler instead:
        // view depth <= Euclidean radius. The shader rejects off-axis survivors.
        void CullRange(long id,Matrix4x4 proj,Matrix4x4 view){
            var row=proj.GetRow(3);
            bool perspective=row.Equals(new Vector4(0,0,-1,0));
            bool count=countDue;
            if(count){countDue=false;countedAt=id;farCount=0;}
            if(!perspective && !row.Equals(new Vector4(0,0,0,1)))return;
            if(!mirror.layerCullSpherical){
                var caps=mirror.layerCullDistances;
                for(int i=0;i<caps.Length;i++)if(caps[i]>0)return; // do not reinterpret an existing axial layer limit
            }
            float radius=rangeMetres.y+rangeMetres.w;
            Vector3 axis=-((Vector3)view.GetRow(2));
            float end=radius*axis.magnitude;
            if(!(end>.0001f))return;
            end+=Mathf.Max(.001f,end*.0002f);
            if(count)GeometryUtility.CalculateFrustumPlanes(mirror.cullingMatrix).CopyTo(rangePlanes,0);
            // Keep the raster VP completely untouched. Widen lateral culling only;
            // the new culling near plane is behind the eye, never across a valid hit.
            float k=perspective?1f/256:1/end;
            if(perspective)row.w+=k*end;
            proj.SetRow(3,row);proj.SetRow(2,row-k*new Vector4(0,0,1,end));
            mirror.cullingMatrix=proj*view;
            if(!count)return;
            Vector3 abs=new Vector3(Mathf.Abs(axis.x),Mathf.Abs(axis.y),Mathf.Abs(axis.z));
            foreach(var r in SceneDiscovery.Renderers()){
                if(!r || !r.enabled || !r.gameObject.activeInHierarchy || (mirror.cullingMask & (1<<r.gameObject.layer))==0)continue;
                var b=r.bounds;
                if(Vector3.Dot(axis,b.center-captureEye)-Vector3.Dot(abs,b.extents)>end &&
                    GeometryUtility.TestPlanesAABB(rangePlanes,b))++farCount;
            }
        }
        void Publish(RenderContext ctx,Camera cam,Vector4 eq,Matrix4x4 vp,long child,bool shot,bool sky,bool mipped){
                foreach(var lease in activeGroup)lease.Bind(ctx);
                int w=color.width,h=color.height;
                var scope=Push(ctx.Id);
                Current=new Packet(ctx,child,vp,color,depth,shot,sky,mipped);
                lastCamera=Current.camera;lastGeneration=Current.generation;lastTarget=Current.target;lastFrame=Current.frame;
                lastQuality=Current.quality;lastFlags=Current.flags;lastChild=child;lastSourceWidth=cam.pixelWidth;lastSourceHeight=cam.pixelHeight;
                if(shot){lastShotWidth=w;lastShotHeight=h;lastShotSourceWidth=cam.pixelWidth;lastShotSourceHeight=cam.pixelHeight;
                    lastShotTarget=ctx.TargetId;lastShotInvocation=ctx.Id;}
                Shader.SetGlobalMatrix(Ids.VP,vp);Shader.SetGlobalMatrix(Ids.InvVP,Current.inverse);
                Shader.SetGlobalVector(Ids.Plane,eq);
                // Each contributor already underwent the authored fade. The existing
                // ranged receiver resolves (premultiplied RGB, confidence) to probe.
                // Gate this packet only by finite support, not by another surface's
                // distance or by alpha (pure additive radiance can have zero alpha).
                Shader.SetGlobalVector(Ids.RangeId,LayerDraws>0 && hasRange?new Vector4(1e-6f,0,0,0):rangeMetres);
                Shader.SetGlobalVector(Ids.EyeId,captureEye);
                Shader.SetGlobalTexture(Ids.DepthId,depth);
                Shader.SetGlobalVector(Ids.SizeId,new Vector4(1f/w,1f/h,w,h));
                Shader.SetGlobalVector(Ids.DepthParams,new Vector4(depth && (!hasRange || seedActive)?1:0,SystemInfo.usesReversedZBuffer?1:0,0,1));
                Shader.SetGlobalVector(Ids.Extent,selected!=null?selected.extent:new Vector4(0,0,tolerance,0));
                if(selected!=null){Shader.SetGlobalVector(Ids.AxisX,selected.x);Shader.SetGlobalVector(Ids.AxisZ,selected.z);}
                Shader.SetGlobalVector(Ids.UV,new Vector4(.5f,-.5f,.5f,.5f));
                Shader.SetGlobalInt(Ids.Mips,mipped?Unity56.Mips(color):1);
                Shader.SetGlobalTexture(Ids.ColorId,color);
                Shader.SetGlobalVector(Ids.Params,new Vector4(1,1,selected==null?0:selected.Material.GetFloat("_PlanarPlaneGroup"),Current.quality));
                foreach(var pair in targets) Set(scope,pair.Key,true,pair.Value);
                ++publications; lastInvocation=ctx.Id; reason="ready";
        }
        Scope Push(long id)
        {
            var s=new Scope{id=id,oldColor=Shader.GetGlobalTexture(Ids.ColorId),oldParams=Shader.GetGlobalVector(Ids.Params),
                oldPlane=Shader.GetGlobalVector(Ids.Plane),oldVP=Shader.GetGlobalMatrix(Ids.VP),oldInverse=Shader.GetGlobalMatrix(Ids.InvVP),
                oldRange=Shader.GetGlobalVector(Ids.RangeId),oldEye=Shader.GetGlobalVector(Ids.EyeId),
                oldDepth=Shader.GetGlobalTexture(Ids.DepthId),oldSize=Shader.GetGlobalVector(Ids.SizeId),oldDepthParams=Shader.GetGlobalVector(Ids.DepthParams),
                oldMips=Shader.GetGlobalInt(Ids.Mips),oldExtent=Shader.GetGlobalVector(Ids.Extent),oldX=Shader.GetGlobalVector(Ids.AxisX),oldZ=Shader.GetGlobalVector(Ids.AxisZ),oldUV=Shader.GetGlobalVector(Ids.UV),parent=Current};scopes.Push(s);return s;
        }
        void Set(Scope s,Material m,bool enabled,float weight)
        {
            s.materials.Add(new Saved{material=m,weight=m.GetFloat(Weight),keyword=m.IsKeywordEnabled(Key)});
            if(enabled){if(m.GetFloat(Weight)!=weight)m.SetFloat(Weight,weight);m.EnableKeyword(Key);}
            else m.DisableKeyword(Key);
            ++scopedWrites;
        }
        void Suspend(long id)
        {
            var parent=scopes.Peek(); var child=Push(id);
            Current=null;
            Shader.SetGlobalVector(Ids.Params,Vector4.zero);
            foreach(var saved in parent.materials) if(saved.material) Set(child,saved.material,false,saved.material.GetFloat(Weight));
        }
        void End(RenderContext ctx,bool aborted) {
            if(rendering && ctx.Id==childId && !aborted)completedChild=childId;
            if(scopes.Count!=0 && scopes.Peek().id==ctx.Id)Restore();
            if(retirePending && !rendering && scopes.Count==0)Disarm();
        }
        void Restore()
        {
            var s=scopes.Pop();
            foreach(var v in s.materials) if(v.material) {
                if(v.material.GetFloat(Weight)!=v.weight)v.material.SetFloat(Weight,v.weight);
                if(v.keyword)v.material.EnableKeyword(Key);else v.material.DisableKeyword(Key);
            }
            Shader.SetGlobalTexture(Ids.ColorId,s.oldColor);Shader.SetGlobalVector(Ids.Params,s.oldParams);
            Shader.SetGlobalVector(Ids.Plane,s.oldPlane);Shader.SetGlobalMatrix(Ids.VP,s.oldVP);
            Shader.SetGlobalVector(Ids.RangeId,s.oldRange);Shader.SetGlobalVector(Ids.EyeId,s.oldEye);
            Shader.SetGlobalMatrix(Ids.InvVP,s.oldInverse);Shader.SetGlobalTexture(Ids.DepthId,s.oldDepth);Shader.SetGlobalVector(Ids.SizeId,s.oldSize);
            Shader.SetGlobalVector(Ids.DepthParams,s.oldDepthParams);Shader.SetGlobalVector(Ids.Extent,s.oldExtent);Shader.SetGlobalVector(Ids.UV,s.oldUV);
            Shader.SetGlobalInt(Ids.Mips,s.oldMips);Current=s.parent;
            Shader.SetGlobalVector(Ids.AxisX,s.oldX);Shader.SetGlobalVector(Ids.AxisZ,s.oldZ);
        }
        public static Matrix4x4 Reflection(Vector4 p)
        {
            var m=Matrix4x4.identity;
            for(int i=0;i<3;++i)for(int j=0;j<4;++j)m[i,j]-=2*p[i]*p[j];
            return m;
        }
        public static void Size(int w,int h,bool shot,float scale,out int x,out int y)
        {
            double pixels=shot?8294400:2073600;
            double k=Math.Min(shot?1:scale,Math.Min(Math.Sqrt(pixels/(Math.Max(1.0,w)*Math.Max(1,h))), (shot?4096.0:2048.0)/Math.Max(1,Math.Max(w,h))));
            x=Math.Max(1,(int)(w*k));y=Math.Max(1,(int)(h*k));
        }
        internal static long BudgetBytes(int w,int h,bool z){
            long pixels=(long)w*h, bytes=pixels*(12+(z?8:0));
            for(;;){bytes+=(long)w*h*16;if(w==1 && h==1)return bytes;w=Math.Max(1,w>>1);h=Math.Max(1,h>>1);}
        }
        public static void RecordPyramid(CommandBuffer cb,RenderTexture rgb,RenderTexture scratch,Material filter){
            int w=rgb.width,h=rgb.height;
            for(int level=1;level<Unity56.Mips(rgb);++level){
                int nextW=Math.Max(1,w>>1),nextH=Math.Max(1,h>>1);
                var props=new MaterialPropertyBlock();props.SetTexture("_PlanarInput",rgb);
                props.SetFloat("_PlanarLevel",level-1);props.SetVector("_PlanarMipSizes",new Vector4(1f/w,1f/h,1f/nextW,1f/nextH));
                cb.SetRenderTarget(scratch,level);cb.SetViewport(new Rect(0,0,nextW,nextH));
                cb.DrawProcedural(Matrix4x4.identity,filter,0,MeshTopology.Triangles,3,1,props);
                cb.CopyTexture(scratch,0,level,rgb,0,level);w=nextW;h=nextH;
            }
        }
        sealed class Parked{
            internal RenderTexture f,c,d,dw,s; internal CommandBuffer cb;internal int rev;internal long bytes;internal RenderResourceLease[] group;
        }
        readonly Parked[] pool=new Parked[3];
        int activeTier=-1,tapRevision;
        long activeBytes;
        RenderResourceLease[] activeGroup;
        static void ReleaseGroup(RenderResourceLease[] group){if(group!=null)foreach(var lease in group)lease.Dispose();}
        void ClearParked(){
            for(int i=0;i<pool.Length;i++){
                var p=pool[i];if(p==null)continue;
                p.cb.Release();ReleaseGroup(p.group);
                estimatedBytes-=p.bytes;pool[i]=null;
            }
        }
        void Park(){
            mirror.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,tap);mirror.targetTexture=null;
            pool[activeTier]=new Parked{f=frame,c=color,d=depth,dw=depthWrite,s=pyramidScratch,cb=tap,rev=tapRevision,bytes=activeBytes,group=activeGroup};activeGroup=null;
            frame=color=depth=depthWrite=pyramidScratch=null;tap=null;width=height=0;activeTier=-1;activeBytes=0;
        }
        bool ValidTargets(){
            return frame && color && frame.IsCreated() && color.IsCreated()
                && (ReferenceEquals(depthWrite,null) && ReferenceEquals(depth,null) ||
                    depthWrite && depth && depthWrite.IsCreated() && depth.IsCreated())
                && (!pyramid || (pyramidScratch && pyramidScratch.IsCreated()));
        }
        void Ensure(int w,int h,bool shot,int tier,bool padded)
        {
            if(!mirror){
                // A destroyed child also lost its command buffers; do not reuse its tap.
                if(role!=null){role.Dispose();role=null;DropTargets();ClearParked();}
                var go=new GameObject("Tom Planar B Mirror",typeof(Camera),typeof(Skybox));
                go.hideFlags=HideFlags.HideAndDontSave;
                mirror=go.GetComponent<Camera>();mirror.enabled=false;
                role=CameraRoles.Claim(mirror,CameraRole.Reflection|Planar);
            }
            int workWidth=checked(w+(padded?2:0));
            if(width==w && height==h && tier==activeTier && ValidTargets() && frame.width==workWidth &&
                (!padded || (depthWindow && (!depthWrite || (captureDepth && captureDepth.IsCreated())))))return;
            if(activeTier>=0 && tier!=activeTier && ValidTargets())Park();else DropTargets();
            if(tier>=0 && pool[tier]!=null){
                var p=pool[tier];pool[tier]=null;frame=p.f;color=p.c;depth=p.d;depthWrite=p.dw;pyramidScratch=p.s;
                tap=p.cb;activeBytes=p.bytes;activeTier=tier;activeGroup=p.group;
                if(ValidTargets() && frame.width==w && frame.height==h){
                    width=w;height=h;if(p.rev!=tapRevision)RecordTap();mirror.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,tap);return;
                }
                DropTargets();
            }
            try {
                bool z=SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.Depth) &&
                    (SystemInfo.copyTextureSupport&CopyTextureSupport.Basic)!=0;
                long extra=padded?(long)2*h*12:0;
                long reserved=BudgetBytes(w,h,z)+(content!=null?(long)w*h*6:0)+extra;
                if(estimatedBytes+reserved>(shot?384L:128L)*1048576)ClearParked();
                if(workWidth>SystemInfo.maxTextureSize || h>SystemInfo.maxTextureSize || reserved>(shot?384L:128L)*1048576)
                    throw new InvalidOperationException("Planar target exceeds admission budget");
                tap=new CommandBuffer{name="Tom Planar B opaque and sky"};
                if(!pyramid && (SystemInfo.copyTextureSupport&CopyTextureSupport.Basic)!=0){
                    var shader=Unity56.Helper("PlanarPyramid");
                    if(shader && shader.name=="Hidden/TomPlanar/Pyramid" && shader.isSupported)
                        pyramid=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                }
                if(padded&&!depthWindow)depthWindow=PlanarDepthWindow.Create();
                var desc=new List<RenderResourceDescriptor>{Surface(workWidth,h,"frame",padded&&z?0:24,false,false),Surface(w,h,"color",0,true,false)};
                if(z){desc.Add(Surface(w,h,"depth write",24,false,true));desc.Add(Surface(w,h,"depth copy",24,false,true));}
                if(pyramid)desc.Add(Surface(w,h,"mip scratch",0,true,false));
                if(padded&&z)desc.Add(Surface(workWidth,h,"capture depth",24,false,true));
                activeGroup=RenderResourceLease.CreateGroup(this,desc.ToArray(),(shot?384L:128L)*1048576,content!=null?(long)w*h*6:0);
                allocations+=activeGroup.Length;frame=activeGroup[0].Texture;color=activeGroup[1].Texture;
                if(z){depthWrite=activeGroup[2].Texture;depth=activeGroup[3].Texture;}
                if(pyramid)pyramidScratch=activeGroup[z?4:2].Texture;
                if(padded&&z)captureDepth=activeGroup[activeGroup.Length-1].Texture;
                RecordTap();
                mirror.AddCommandBuffer(CameraEvent.BeforeForwardAlpha,tap);width=w;height=h;activeBytes=reserved;activeTier=tier;
                estimatedBytes+=reserved;peakReservedBytes=Math.Max(peakReservedBytes,estimatedBytes);
            } catch {DropTargets();throw;}
        }
        void RecordTap(bool layered=false){
            tap.Clear();
            bool padded=frame.width!=color.width;
            var logical=new Rect(0,0,color.width,color.height);
            if(padded){
                tap.CopyTexture(frame,0,0,1,0,color.width,color.height,color,0,0,0,0);
                if(captureDepth){tap.SetRenderTarget(color,depthWrite);tap.SetViewport(logical);
                    PlanarDepthWindow.Copy(tap,depthWindow,captureDepth,1);}
            }else tap.Blit(BuiltinRenderTextureType.CameraTarget,color);
            if(depthWrite)tap.CopyTexture(depthWrite,depth);
            if(!pyramidScratch){
                if(padded){tap.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);tap.SetViewport(new Rect(0,0,frame.width,frame.height));}
                return;
            }
            if(gpu!=null)gpu.Record(tap,PlanarGpuTimer.MipIn);
            if(seedActive){
                tap.SetRenderTarget(pyramidScratch,0);tap.SetViewport(new Rect(0,0,color.width,color.height));
                tap.DrawProcedural(Matrix4x4.identity,pyramid,1,MeshTopology.Triangles,3,1);
                tap.CopyTexture(pyramidScratch,0,0,color,0,0);
            }
            if(layered){
                if(padded)tap.SetViewProjectionMatrices(mirror.worldToCameraMatrix,logicalProjection);
                content.Record(tap,pyramid,color,pyramidScratch,frame,depthWrite,depth,seedActive,captureDepth,depthWindow);
                if(padded)tap.SetViewProjectionMatrices(mirror.worldToCameraMatrix,mirror.projectionMatrix);
            }
            RecordPyramid(tap,color,pyramidScratch,pyramid);
            if(gpu!=null)gpu.Record(tap,PlanarGpuTimer.MipOut);
            tap.SetRenderTarget(BuiltinRenderTextureType.CameraTarget);tap.SetViewport(new Rect(0,0,frame.width,frame.height));
        }
        static RenderResourceDescriptor Surface(int w,int h,string purpose,int z,bool mips,bool depthOnly){
            return new RenderResourceDescriptor{width=w,height=h,depth=z,useMipMap=mips,depthOnly=depthOnly,
                linear=true,format=depthOnly?RenderTextureFormat.Depth:RenderTextureFormat.ARGBHalf,filter=depthOnly?FilterMode.Point:FilterMode.Trilinear,
                purpose="Tom Planar "+purpose,stage="BeforeForwardAlpha"};
        }
        static void Drop(UnityEngine.Object o){if(Application.isPlaying)Destroy(o);else DestroyImmediate(o);}
        void DropTargets()
        {
            if(tap!=null){if(mirror)mirror.RemoveCommandBuffer(CameraEvent.BeforeForwardAlpha,tap);tap.Release();tap=null;}
            if(mirror)mirror.targetTexture=null;
            ReleaseGroup(activeGroup);activeGroup=null;frame=color=depthWrite=depth=pyramidScratch=captureDepth=null;
            width=height=0;estimatedBytes-=activeBytes;activeBytes=0;activeTier=-1;
        }
        void ReleaseSurfaces(){
            DropTargets();ClearParked();if(gpu!=null)gpu.DetachChild();
            if(role!=null){role.Dispose();role=null;}
            if(mirror){Drop(mirror.gameObject);mirror=null;}
        }
        public void Disarm()
        {
            if(rendering || (scopes.Count!=0 && UnityCameraHub.Coordinator.ActiveDepth>0)){retirePending=true;return;}
            retirePending=false;
            suspended=false;resumeReceivers=null;contributors.Clear();SceneManager.sceneLoaded-=Loaded;SceneManager.sceneUnloaded-=Unloaded;SceneManager.activeSceneChanged-=Changed;
            if(captureClear!=null){captureClear.Dispose();captureClear=null;}
            SetRefreshInterval(1);
            if(registration!=null){registration.Dispose();registration=null;}
            while(scopes.Count>0)Restore();
            interest=null;
            ReleaseSurfaces();ResetLane();policy=null;sourceW=sourceH=0;
            if(content!=null && content!=prepared)content.Dispose();content=null;
            if(prepared!=null){prepared.Dispose();prepared=null;}selected=null;
            LayerDraws=0;LayerStatus="disabled";
            traceNext=false;LayerTrace=null;LayerTraceInvocation=0;
            targets.Clear();shared.Clear();lastTargets=0;reason="disabled";
            if(pyramid){Drop(pyramid);pyramid=null;}
            if(depthWindow){Drop(depthWindow);depthWindow=null;}
            SetGpuTiming(false);SetFrameTrace(false);SetTiming(false);
        }
        void OnDisable(){Disarm();}
    }

    // Never override the source camera's clear: it is input to Screencap's alpha equation.
    sealed class CaptureClear : IDisposable {
        readonly TomPlanarReflectionControl owner;
        readonly Type alpha;
        readonly System.Reflection.EventInfo pre,post;
        readonly Stack<State> jobs=new Stack<State>();
        struct State {
            internal Camera cam; internal Color color; internal CameraClearFlags flags; internal Material sky;
            internal State(Camera c){
                cam=c;color=c.backgroundColor;flags=c.clearFlags;
                var s=c.GetComponent<Skybox>();sky=s && s.enabled?s.material:null;
            }
        }
        CaptureClear(TomPlanarReflectionControl o,Type t,Type a){
            owner=o;alpha=a;pre=t.GetEvent("OnPreCapture");post=t.GetEvent("OnPostCapture");
        }
        internal static CaptureClear Connect(TomPlanarReflectionControl o){
            foreach(var asm in AppDomain.CurrentDomain.GetAssemblies()){
                var t=asm.GetType("Screencap.ScreenshotManager",false);
                var a=t==null?null:asm.GetType("alphaShot.AlphaShot2",false);
                if(a==null)continue;
                var c=new CaptureClear(o,t,a);
                if(c.pre==null || c.post==null || c.pre.EventHandlerType!=typeof(Action) || c.post.EventHandlerType!=typeof(Action))continue;
                c.pre.AddEventHandler(null,(Action)c.Begin);
                try{c.post.AddEventHandler(null,(Action)c.End);}catch{c.pre.RemoveEventHandler(null,(Action)c.Begin);throw;}
                return c;
            }
            return null;
        }
        internal void Begin(){var c=owner.source;jobs.Push(c?new State(c):default(State));}
        void End(){if(jobs.Count>0)jobs.Pop();}
        internal void Apply(Camera c,Camera mirror,Skybox sky){
            if(jobs.Count==0 || jobs.Peek().cam!=c)return;
            var s=jobs.Peek();
            // An outer VideoExport lease can span an animated environment. Only the
            // two synchronous AlphaShot helpers synthesize a background. None, depth
            // exports and regular views always retain their current source settings.
            bool temporary=false;
            if(c.clearFlags==CameraClearFlags.SolidColor && c.targetTexture &&
               (c.backgroundColor==Color.red || c.backgroundColor==Color.green || c.backgroundColor==Color.black)){
                var trace=new System.Diagnostics.StackTrace(false);
                for(int i=0;i<trace.FrameCount;i++){
                    var f=trace.GetFrame(i);var m=f==null?null:f.GetMethod();
                    if(m!=null && m.DeclaringType==alpha && (m.Name=="PerformRgCapture" || m.Name=="PerformCapture")){temporary=true;break;}
                }
            }
            if(!temporary){jobs.Pop();jobs.Push(new State(c));return;}
            mirror.clearFlags=s.flags==CameraClearFlags.Skybox?s.flags:CameraClearFlags.SolidColor;
            mirror.backgroundColor=s.color;sky.material=s.sky;
        }
        public void Dispose(){pre.RemoveEventHandler(null,(Action)Begin);post.RemoveEventHandler(null,(Action)End);jobs.Clear();}
    }
}
