using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using TomRenderInfrastructure;
using TomRenderInfrastructure.Planar;
using TomRenderInfrastructure.Planar.KK;
using TomBSDFRuntime;
using TomProbeRuntime;
using TomShadersX;
using Object=UnityEngine.Object;

// Standalone 5.6 editor play-mode fixture, no Studio, ME, user cards or game files.
public sealed partial class TomKKCheck : MonoBehaviour
{
    public Shader signal;
    const int W=320,H=180;
    string output,source;
    int failures;
    readonly Dictionary<string,AssetBundle> bundles=new Dictionary<string,AssetBundle>();
    readonly Dictionary<string,Material> palette=new Dictionary<string,Material>();
    readonly Dictionary<string,GameObject> items=new Dictionary<string,GameObject>();
    readonly TomPhysicalTables tables=new TomPhysicalTables();
    TomPlanarReflectionControl plane;
    ScreenReflectionService screens;
    Camera cam;
    Material road;
    Material pillar;
    Material planeControls;
    Renderer surface;
    ReflectionProbe local;
    bool shot;
    Texture2D read;
    AssetBundle ssrBundle;

    static void Log(string line) { Debug.Log("[KK56 QA] "+line); }
    static string Hash(string path) {
        using(var hash=new System.Security.Cryptography.SHA256Managed())
        using(var stream=File.OpenRead(path))
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    void Expect(bool ok,string line) { if(!ok)failures++; Log((ok?"OK ":"FAIL ")+line); }
    void Errors(string log,string stack,LogType type) {
        if(type==LogType.Error || type==LogType.Exception || type==LogType.Assert) failures++;
    }
    IEnumerator Start() {
        output=Environment.GetEnvironmentVariable("TOM56_RESULTS");
        source=Environment.GetEnvironmentVariable("TOM56_BUNDLES");
        Directory.CreateDirectory(output);
        Application.logMessageReceived+=Errors;
        var test=Run();
        while(true) {
            object next;
            try { if(!test.MoveNext())break; next=test.Current; }
            catch(Exception e) { Log("EXCEPTION "+e);failures++;break; }
            yield return next;
        }
        try {
            if (screens!=null) screens.Dispose();
            if (plane) plane.Disarm();
            tables.Dispose();
        } catch(Exception e) {Log("CLEANUP "+e);failures++;}
        yield return null;
        Application.logMessageReceived-=Errors;
        string result=failures==0?"PASS":"FAIL "+failures;
        Log("result="+result);
        File.WriteAllText(Path.Combine(output,"complete.txt"),result);
    }

    void Load(bool partial) {
        int sources=0;
        foreach(string path in Directory.GetFiles(source,"*.unity3d",SearchOption.AllDirectories)) {
            if(partial && path.Contains("TomBSDF"))continue;
            Log("bundle "+Path.GetFileName(path)+" "+Hash(path));
            var ab=AssetBundle.LoadFromFile(Path.GetFullPath(path));
            if (!ab)throw new Exception(path);
            bundles.Add(Path.GetFileName(path),ab);
            foreach(string key in ab.GetAllAssetNames()) {
                if(!key.EndsWith(".prefab")) continue;
                var go=ab.LoadAsset<GameObject>(key);
                if(!go || go.GetComponentsInChildren<Component>(true).Any(c=>!c))throw new Exception("Broken prefab: "+key);
                var native=go.GetComponent<Studio.ItemComponent>();
                if(native) {
                    items.Add(go.name,go);
                    Expect(native.info!=null && native.info.Length==3 && native.rendNormal.Length>0,"Studio "+go.name+" material="+go.GetComponent<Renderer>().sharedMaterial.name);
                    continue;
                }
                var mat=go.GetComponentInChildren<Renderer>(true).sharedMaterial;
                if(!mat || !mat.shader || !mat.shader.isSupported || mat.passCount==0)throw new Exception("ME shader "+key);
                palette.Add(mat.shader.name,mat);sources++;
            }
        }
        Expect(sources==(partial?18:29) && items.Count==(partial?7:8) && bundles.Count==(partial?5:7),"ME="+sources+" items="+items.Count+" bundles="+bundles.Count);
        ssrBundle=bundles["ssr.unity3d"];
        if(!partial) {
            tables.Bind(key=>bundles["tombsdf.unity3d"].LoadAsset<Texture>(key));
            Expect(tables.Ready,"BSDF physical tables");
        }
        foreach(var pair in palette) {
            bool valid=pair.Value.passCount>0;
            for(int pass=0;pass<pair.Value.passCount;pass++)valid &= pair.Value.SetPass(pass);
            Expect(valid,pair.Key+" passes="+pair.Value.passCount);
        }
        foreach(var name in new[]{"TomBSDFCopySceneDepth","TomBSDFCopyNativeShadow","PlanarDepthWindow","PlanarPyramid","HiddenHairFeather","ProbeBackground","HiddenPackMasks"}) {
            var shader=Unity56.Helper(name);
            Expect(shader && shader.isSupported,"helper "+name);
        }
    }

    static Texture2D Pixel(float value) {
        var t=new Texture2D(2,2,TextureFormat.RGBAFloat,false,true);
        var c=new Color(value,.876f,.012f,1);
        t.SetPixels(new[]{c,c,c,c});t.Apply(false,false);return t;
    }
    void CheckMasks() {
        var skin=new Material(palette["tom/SkinX"].shader);
        var cache=new TomSkinMaskCache();
        string[] maps={"_MetallicMap","_RoughnessMap","_SpecularMask","_ReflectionMask","_OcclusionMap","_LiquidCoverageMap","_FaceSDFMask"};
        var values=new List<Texture2D>();
        for(int i=0;i<maps.Length;i++){values.Add(Pixel((i+1)/8f));skin.SetTexture(maps[i],values[i]);}
        var custom=Pixel(.9f);skin.SetTexture("_overtex2",custom);
        TomXDefaults.Fill(skin);cache.UpdateMaterial(skin);
        Expect(skin.GetTexture("_overtex1") && skin.GetTexture("_overtex2")==custom && skin.GetTexture("_SkinControlMap"),"SkinX user maps retained");
        var a=Pixels((RenderTexture)skin.GetTexture("_TomKKSurfaceR"))[0];
        var b=Pixels((RenderTexture)skin.GetTexture("_TomKKSkinR"))[0];
        bool match=true;
        for(int i=0;i<7;i++)match &= Mathf.Abs((i<4?a[i]:b[i-4])-(i+1)/8f)<.001f;
        Expect(match,"SkinX pack="+a.ToString("F4")+" / "+b.ToString("F4"));
        skin.SetTexture(maps[1],null);cache.UpdateMaterial(skin);
        Expect(Pixels((RenderTexture)skin.GetTexture("_TomKKSurfaceR"))[0].g>.99f,"SkinX reset to white");
        cache.Dispose();
        Expect(!skin.GetTexture("_TomKKSurfaceR") && !skin.GetTexture("_TomKKSkinR"),"SkinX release");
        foreach(var t in values)Destroy(t);
        Destroy(custom);Destroy(skin);
    }

    static Cubemap Solid(Color c) {
        var cube=new Cubemap(16,TextureFormat.RGBAHalf,true);
        var pixels=Enumerable.Repeat(c,256).ToArray();
        for(int i=0;i<6;i++)cube.SetPixels(pixels,(CubemapFace)i);
        cube.Apply();return cube;
    }

    void Scene() {
        QualitySettings.realtimeReflectionProbes=true;
        QualitySettings.antiAliasing=0;
        RenderSettings.fog=false;
        RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=Color.black;
        RenderSettings.skybox=null;
        RenderSettings.defaultReflectionMode=DefaultReflectionMode.Custom;
        RenderSettings.customReflection=Solid(new Color(.01f,.04f,.92f,1));
        RenderSettings.reflectionIntensity=1;
        local=new GameObject("Green").AddComponent<ReflectionProbe>();
        local.enabled=false;
        local.mode=ReflectionProbeMode.Custom;local.customBakedTexture=Solid(new Color(.01f,.88f,.015f,1));
        local.importance=100;local.size=new Vector3(24,16,24);local.intensity=1;local.enabled=true;
        road=new Material(palette["tom/BSDF"]);
        road.SetFloat("_Metallic",1);road.SetFloat("_Roughness",.08f);road.SetFloat("_PlanarNormalDistortion",0);
        road.SetFloat("_CustomSHVolumeBlend",0);
        var floor=GameObject.CreatePrimitive(PrimitiveType.Plane);floor.name="Receiver";
        surface=floor.GetComponent<Renderer>();surface.sharedMaterial=road;surface.reflectionProbeUsage=ReflectionProbeUsage.Simple;
        var geometry=GameObject.CreatePrimitive(PrimitiveType.Cube);geometry.name="Red pillar";
        geometry.transform.position=new Vector3(0,1.2f,1.7f);geometry.transform.localScale=new Vector3(1.5f,2.2f,.6f);
        pillar=new Material(signal);
        geometry.GetComponent<Renderer>().sharedMaterial=pillar;
        cam=new GameObject("KK sample source").AddComponent<Camera>();cam.enabled=false;
        cam.transform.position=new Vector3(0,2,-4.8f);
        cam.transform.LookAt(new Vector3(0,.85f,.2f));
        cam.fieldOfView=52;cam.nearClipPlane=.1f;cam.farClipPlane=100;
        cam.allowHDR=true;cam.allowMSAA=false;cam.useOcclusionCulling=false;
        cam.renderingPath=RenderingPath.Forward;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.06f,.06f,.06f,1);
        cam.targetTexture=new RenderTexture(W,H,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
        cam.targetTexture.Create();cam.aspect=(float)W/H;
        TomBSDFSceneService.EnsureInstance();
        SceneDiscovery.PrimeLoadedHierarchy();
    }

    void TraceMaterial() {
        Log("inputs albedo="+road.GetColor("_BaseColor")+" enabled="+road.GetFloat("_ReflectionsEnabled")+" intensity="+road.GetFloat("_ReflectionIntensity")
           +" bound="+tables.Ready+" local="+local.texture+" sky="+ReflectionProbe.defaultTexture+" HDR="+ReflectionProbe.defaultTextureHDRDecodeValues+" keys="+String.Join(",",road.shaderKeywords));
        foreach(int i in new[]{1,2,3,8,9,14}) {
            road.SetFloat("_DebugView",i);
            var pix=Draw(null);
            var c=pix[W*H/5+W/2];
            Log("debug "+i+"="+c.ToString("F6"));
            if(i==1) Expect(c.r>.97f && c.g>.97f && c.b>.97f, "base color bound");
            if(i==2) Expect(c.g>.97f, "normal orientation");
            if(i==3) Expect(c.r>.97f && Mathf.Abs(c.g-.08f)<.01f && c.b>.97f,"roughness metallic inputs");
            if(i==8) Expect(c.g>.65f && c.r<.08f,"local radiance bound");
            if(i==14) Expect(c.r+c.g>.5f,"DFG nonzero");
        }
        road.SetFloat("_DebugView",0);
    }

    Color[] Pixels(RenderTexture target) {
        if(!target)throw new Exception("Missing target");
        var old=RenderTexture.active;
        try {
            RenderTexture.active=target;
            var format=target.format==RenderTextureFormat.ARGB32?TextureFormat.RGBA32:TextureFormat.RGBAFloat;
            if(!read || read.width!=target.width || read.height!=target.height || read.format!=format) {
                if(read)Destroy(read);
                read=new Texture2D(target.width,target.height,format,false,true);
            }
            read.ReadPixels(new Rect(0,0,target.width,target.height),0,0);read.Apply(false);
            return read.GetPixels();
        }finally{RenderTexture.active=old;}
    }
    Color[] Draw(string name) {
        cam.Render();
        var pixels=Pixels(cam.targetTexture);
        if(String.IsNullOrEmpty(name))return pixels;
        int width=cam.targetTexture.width,height=cam.targetTexture.height;
        var encoded=new Texture2D(width,height,TextureFormat.RGBA32,false,true);
        var rgb=new Color[pixels.Length];
        int red=0,green=0,blue=0,invalid=0;
        for(int i=0;i<pixels.Length;i++) {
            Color c=pixels[i];
            if(float.IsNaN(c.r+c.g+c.b)||float.IsInfinity(c.r+c.g+c.b))invalid++;
            if(i<width*height/3) {
                if(c.r>c.g+.15f && c.r>c.b+.15f)red++;
                if(c.g>c.r+.15f && c.g>c.b+.15f)green++;
                if(c.b>c.r+.15f && c.b>c.g+.15f)blue++;
            }
            rgb[i]=c.gamma;rgb[i].a=1;
        }
        encoded.SetPixels(rgb);encoded.Apply(false);
        File.WriteAllBytes(Path.Combine(output,name+".png"),encoded.EncodeToPNG());Destroy(encoded);
        Expect(invalid==0,name+" lower RGB="+red+","+green+","+blue+" center="+pixels[width*(height/4)+width/2].ToString("F4"));
        return pixels;
    }
    static int Changes(Color[] a,Color[] b,int rows=H) {
        int n=0;
        for(int i=0;i<W*rows;i++)if(!a[i].Equals(b[i]))n++;
        return n;
    }
    void CheckDifference(string label,Color[] a,Color[] b,bool same) {
        int n=Changes(a,b),floor=Changes(a,b,H/3);
        Expect(same?n==0:floor>0,label+" changed="+n+" lower="+floor);
    }
    void RequireSignal(string kind,Color[] frame,int channel,int minimum){
        int n=0;
        for(int i=0;i<W*H/3;i++) {
            var c=frame[i];
            if(c[channel]>.22f+Mathf.Max(c[(channel+1)%3],c[(channel+2)%3]))n++;
        }
        Expect(n>=minimum,kind+" dominant samples="+n);
    }
    void Mask(Color c) {
        var t=new Texture2D(1,1,TextureFormat.RGBA32,false,true);
        t.SetPixel(0,0,c);t.Apply();road.SetTexture("_PlanarReflectionMask",t);
    }
    void CheckMaterial(Color[] baseline,Color[] sky,Color[] off) {
        road.SetFloat("_ReflectionsEnabled",1);
        road.SetFloat("_SkyWeight",0);ReflectionAppliedValues.Refresh(surface.gameObject);
        CheckDifference("sky disabled",off,Draw(null),true);
        road.SetFloat("_SkyWeight",1);road.SetFloat("_ProbeWeight",.5f);
        ReflectionAppliedValues.Refresh(surface.gameObject);
        Color a=baseline[W*(H/4)+W/2],b=sky[W*(H/4)+W/2],mixed=Draw(null)[W*(H/4)+W/2];
        Expect(Mathf.Abs((a.g+b.g)*.5f-mixed.g)<.002f && Mathf.Abs((a.b+b.b)*.5f-mixed.b)<.002f,"half probe and half sky "+mixed.ToString("F4"));
        road.SetFloat("_ProbeWeight",1);ReflectionAppliedValues.Refresh(surface.gameObject);
        road.SetFloat("_ReflectionIntensity",0);
        CheckDifference("zero total intensity",off,Draw(null),true);
        road.SetFloat("_ReflectionIntensity",1);
        CheckDifference("ME acceptance reset",baseline,Draw(null),true);
    }
    void ArmPlane() {
        var obj=Instantiate(items["a_PlanarReflectionSurface"]);
        var registry=new PlanarCarriers();
        var r=obj.GetComponent<Renderer>();
        r.sharedMaterial=new Material(r.sharedMaterial);
        planeControls=r.sharedMaterial;
        planeControls.SetFloat("_PlanarPlaneWidth",16);
        planeControls.SetFloat("_PlanarPlaneLength",16);
        r.sharedMaterial.SetFloat("_PlanarAdaptive",0);
        r.sharedMaterial.SetFloat("_PlanarRealtimeScale",.5f);
        registry.Add(new PlanarCarriers.Item{id="KK56Proof",pose=obj.transform,controls=r,
            rainName=obj.transform.Find("Rain selector").GetComponent<Renderer>()});
        plane=new GameObject("Planar host").AddComponent<TomPlanarReflectionControl>();
        plane.Registry=registry;plane.source=cam;plane.screenshot=c=>shot&&c==cam;plane.Arm();
        // StudioCarriers installs the queue interest in LateUpdate, not during a nested camera render.
        plane.PrepareCarrierLayers(true);
    }
    Renderer ArmScreen() {
        var control=Instantiate(items["a_ScreenReflectionSettings"]).GetComponent<Renderer>();
        control.sharedMaterial=new Material(control.sharedMaterial);
        screens=new ScreenReflectionService(control,ssrBundle.LoadAsset<ComputeShader>("TomReflectionTrace"),
            ssrBundle.LoadAsset<Shader>("TomScreenDepth"),c=>c==cam,c=>shot&&c==cam,()=>false);
        return control;
    }
    int probeFaces;
    void OnFace(Camera c) { if(Unity56.IsProbeCamera(c)) probeFaces++; }
    IEnumerator Probes() {
        QualitySettings.realtimeReflectionProbes=true;
        var sample=items["a_TomReflectionProbe512"];
        var settings=new Material(sample.GetComponent<Renderer>().sharedMaterial);
        var snapshot=new TomProbeSettings();
        snapshot.ReadControl(settings,Vector3.zero,false);
        int initial=snapshot.mask;
        settings.SetFloat("_ProbeCapturePreset",1);
        snapshot.ReadControl(settings,Vector3.zero,false);
        int included=snapshot.mask;
        Expect(LayerMask.NameToLayer("Chara")==10 && ((initial^included)==((1<<10)|(1<<13)))
             && (included&(1<<11))!=0 && (included&(15<<27))==0,"preset masks "+initial.ToString("X8")+" -> "+included.ToString("X8"));
        settings.SetFloat("_ProbeCapturePreset",2);settings.SetFloat("_ProbeMaskHigh",32768);settings.SetFloat("_ProbeMaskLow",2);
        snapshot.ReadControl(settings,Vector3.zero,false);
        Expect((uint)snapshot.mask==0x80000002,"custom layer mask");
        Destroy(settings);
        var view=new GameObject("Probe witness",typeof(Camera));
        view.transform.position=new Vector3(0,0,-5);
        var marker=GameObject.CreatePrimitive(PrimitiveType.Cube);
        marker.transform.position=new Vector3(0,0,2);marker.layer=10;
        marker.GetComponent<Renderer>().sharedMaterial=new Material(signal);
        Camera.onPreCull+=OnFace;
        for(int mode=0;mode<2;mode++){
            var obj=Instantiate(sample);
            var probe=obj.GetComponent<TomReflectionProbeController>();
            var control=obj.GetComponent<TomProbeControl>();
            var r=obj.GetComponent<Renderer>();
            var m=new Material(r.sharedMaterial);r.sharedMaterial=m;
            m.SetFloat("_ProbeCapturePreset",mode);m.SetFloat("_ProbeSkybox",0);m.SetFloat("_ProbeTimeSlicing",0);
            probeFaces=0;
            for(int i=0;i<300 && control.CompletedCaptures==0;i++)yield return null;
            var target=probe.RuntimeProbe?probe.RuntimeProbe.texture as RenderTexture:null;
            Expect(control.CompletedCaptures>0 && target && target.width==512 && probe.RuntimeProbe.boxProjection,
                "512 preset="+mode+" complete="+control.CompletedCaptures+" faces="+probeFaces+" state="+control.Status);
            if(target){
                var old=RenderTexture.active;Graphics.SetRenderTarget(target,0,CubemapFace.PositiveZ);
                var point=new Texture2D(1,1,TextureFormat.RGBAFloat,false,true);
                point.ReadPixels(new Rect(256,256,1,1),0,0);point.Apply();
                var col=point.GetPixel(0,0);RenderTexture.active=old;Destroy(point);
                Expect(mode==1?col.r>.5f:col.r<.1f,"layer10 preset="+mode+" rgb="+col.ToString("F4"));
            }
            Destroy(obj);Destroy(m);
            yield return null;yield return null;
        }
        Camera.onPreCull-=OnFace;
        var shObj=Instantiate(items["a_TomSHVolumeFast"]);
        var sh=shObj.GetComponent<TomSHProbeVolume>();
        var shControl=shObj.GetComponent<TomProbeControl>();
        for(int i=0;i<300 && !sh.IsReady;i++)yield return null;
        Expect(sh.IsReady && sh.DataVersion>0,"SH ready="+sh.IsReady+" version="+sh.DataVersion+" status="+shControl.Status);
        Destroy(shObj);Destroy(view);Destroy(marker);
        yield return null;yield return null;
        Expect(TomProbeCaptureScheduler.RegisteredCount==0,"probe registration cleanup");
    }
    IEnumerator Run() {
        Log("unity="+Application.unityVersion+" api="+SystemInfo.graphicsDeviceType+" color="+QualitySettings.activeColorSpace);
        Log("mode="+Environment.GetEnvironmentVariable("TOM56_MODE"));
        foreach(var api in new[]{typeof(Unity56),typeof(TomBSDFSceneService),typeof(TomProbeSettings),typeof(TomPlanarReflectionControl)}) {
            var asm=api.Assembly;
            Log("runtime "+asm.GetName().Name+".dll "+Hash(asm.Location));
        }
        Expect(Application.isPlaying && QualitySettings.activeColorSpace==ColorSpace.Linear && SystemInfo.graphicsDeviceType==GraphicsDeviceType.Direct3D11,"target");
        bool partial=Environment.GetEnvironmentVariable("TOM56_MODE")=="probes";
        Load(partial);CheckMasks();
        var character=Character();
        while(character.MoveNext())yield return character.Current;
        var probesTest=Probes();
        while(probesTest.MoveNext())yield return probesTest.Current;
        if(partial)yield break;
        Scene();
        for(int i=0;i<6;i++)yield return null;
        Draw(null);
        TraceMaterial();
        var baseline=Draw("01-local");
        RequireSignal("local green",baseline,1,1000);
        CheckDifference("AA",baseline,Draw(null),true);
        var probes=new List<ReflectionProbeBlendInfo>();surface.GetClosestReflectionProbes(probes);
        Expect(probes.Count>0 && local.texture,"local candidates="+probes.Count);
        road.SetFloat("_ProbeWeight",0);ReflectionAppliedValues.Refresh(surface.gameObject);
        var sky=Draw("02-sky");
        RequireSignal("sky blue",sky,2,1000);
        CheckDifference("probe -> sky",baseline,sky,false);
        road.SetFloat("_ReflectionsEnabled",0);ReflectionAppliedValues.Refresh(surface.gameObject);
        var off=Draw("03-off");CheckDifference("sky -> off",sky,off,false);
        CheckMaterial(baseline,sky,off);
        CheckGlassEnvironment(baseline);
        var irradiance=CheckSH(baseline);
        while(irradiance.MoveNext())yield return irradiance.Current;
        if(items.ContainsKey("a_RectAreaLight"))CheckArea(baseline);
        ArmPlane();
        CheckDifference("zero plane",baseline,Draw("04-zero"),true);
        Expect(plane.mirrorRenders==0,"no zero-weight mirror");
        road.SetFloat("_PlanarReflectionWeight",1);
        var planar=Draw("05-planar");
        Expect(plane.mirrorRenders==1 && plane.faults==0 && plane.width==W/2 && plane.height==H/2,
            "planar "+plane.reason+" mirrors="+plane.mirrorRenders+" dims="+plane.width+"x"+plane.height+" targets="+plane.lastTargets);
        CheckDifference("plane",baseline,planar,false);
        RequireSignal("planar red",planar,0,80);
        var liveTest=CheckLivePolicy(planar);
        while(liveTest.MoveNext())yield return liveTest.Current;
        var layers=Layers(planar);
        while(layers.MoveNext())yield return layers.Current;
        CheckDistance(baseline);
        CheckSurfaceMaps(planar);
        road.SetFloat("_Roughness",.82f);
        var rough=Draw("13-rough");
        CheckDifference("separate roughness",planar,rough,false);
        road.SetFloat("_CoatWeight",1);road.SetFloat("_CoatRoughness",.04f);
        CheckDifference("coat lobe",rough,Draw("14-coat"),false);
        road.SetFloat("_CoatWeight",0);road.SetFloat("_Roughness",.08f);
        road.SetFloat("_PlanarReflectionGroup",5);
        CheckDifference("wrong group",baseline,Draw("06-group"),true);
        road.SetFloat("_PlanarReflectionGroup",0);
        road.SetFloat("_PlanarReflectionWeight",0);
        var owner=ArmScreen();
        road.SetFloat("_SSRWeight",0);
        CheckDifference("zero SSR",baseline,Draw("07-zero-ssr"),true);
        road.SetFloat("_SSRWeight",1);
        var ssr=Draw("08-ssr");
        CheckDifference("SSR",baseline,ssr,false);
        RequireSignal("SSR red",ssr,0,60);
        Expect(screens.RenderCount==1 && screens.LiveCount==0 && screens.LastTraceWidth==W/2,"trace="+screens.LastTraceWidth+"x"+screens.LastTraceHeight+" pending="+screens.LiveCount);
        road.SetFloat("_PlanarReflectionWeight",1);
        var both=Draw("09-both");
        CheckPriority(baseline,planar,ssr,both);
        Mask(Color.green);
        CheckDifference("green mask selects SSR",ssr,Draw("15-mask-g"),true);
        Mask(Color.red);
        CheckDifference("red mask selects mirror",planar,Draw("16-mask-r"),true);
        Mask(Color.black);
        CheckDifference("black mask selects probe",baseline,Draw("17-mask-black"),true);
        road.SetTexture("_PlanarReflectionMask",null);
        CheckOtherReceivers();
        CheckResolutions(owner.sharedMaterial,ssr);
        shot=true;
        owner.sharedMaterial.SetFloat("_ScreenReflectionSteps",8);
        owner.sharedMaterial.SetFloat("_ScreenReflectionDistance",3);
        owner.sharedMaterial.SetFloat("_ScreenReflectionThickness",.375f);
        var capture=Draw("10-capture");
        Expect(screens.LastCapture && screens.LastTraceWidth==W && screens.LastTraceHeight==H && screens.LastSteps==128 &&
            screens.LastDistance==100 && screens.LastThickness==.375f,"SSR shot="+screens.LastTraceWidth+"x"+screens.LastTraceHeight+" steps="+screens.LastSteps+" length="+screens.LastDistance+" thickness="+screens.LastThickness);
        Expect(plane.lastShotWidth==W && plane.lastShotHeight==H && plane.lastShotWorkWidth==W+2 && plane.lastShotWorkHeight==H,
            "mirror shot="+plane.lastShotWidth+"x"+plane.lastShotHeight+" work="+plane.lastShotWorkWidth+"x"+plane.lastShotWorkHeight);
        CheckDifference("capture present",baseline,capture,false);
        shot=false;
        screens.Dispose();screens=null;plane.Disarm();
        road.SetFloat("_PlanarReflectionWeight",0);
        CheckDifference("restored",baseline,Draw("11-restored"),true);
        Expect(cam.depthTextureMode==DepthTextureMode.None && !road.IsKeywordEnabled("TOM_BSDF_PLANAR_REFLECTION") && !plane.Armed,
            "depth and keyword cleanup "+cam.depthTextureMode);
        if(palette.ContainsKey("tom/BSDFAlpha")) {
            var shadow=CheckShadows(baseline);
            while(shadow.MoveNext())yield return shadow.Current;
        }
        yield return null;
    }
}
