using System;
using BepInEx;
using TomRenderInfrastructure.Planar;
using UnityEngine;
using System.Reflection;
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("LocalPlanarTestControl")]

namespace TomRenderInfrastructure.Planar.KK
{
    [BepInPlugin("com.tomtom1010.planarreflections","Tom Planar and Screen Reflections","0.1.0")]
    [BepInDependency("com.tomtom1010.tombsdf.scene")]
    [BepInDependency("marco.kkapi")]
    [BepInProcess("CharaStudio.exe")]
    public sealed class Plugin : BaseUnityPlugin
    {
        internal TomPlanarReflectionControl service;
        internal bool armed;
        internal bool authoring;
        HarmonyLib.Harmony hooks;
        EventInfo shotBegin;
        internal StudioScreenSettings screenSettings;
        void PrepareShot(){
            if(!enabled || !service || UnityCameraHub.Coordinator.ActiveDepth!=0)return;
            if(screenSettings)screenSettings.Sync();
            bool wasArmed=service.Armed;
            SyncCarriers(true);
            if(!wasArmed && service.Armed)service.JoinCaptureAtPre();
            if(StudioCarriers.PendingShotPrime && service.Armed && (service.TransparentEnabled || service.RainEnabled || authoring)){
                if(SceneDiscovery.PrimeLoadedHierarchy())StudioCarriers.PendingShotPrime=false;
            }
        }
        IDisposable reflectionEditors;
        void Awake()
        {
            var cap=typeof(TomRenderInfrastructure.UnityCameraHub).GetProperty("PlanarProtocol");
            if(cap==null || (int)cap.GetValue(null,null)<2){Logger.LogWarning("Planar disabled: compatible Core discovery required");enabled=false;return;}
            var host=new GameObject("Tom planar reflection service");host.hideFlags=HideFlags.HideAndDontSave;
            DontDestroyOnLoad(host);service=host.AddComponent<TomPlanarReflectionControl>();
            service.holdNativeLoad=()=>service.Registry!=null && StudioCarriers.Loading;
            service.screenshot=c=>TomBSDFRuntime.TomBSDFCaptureQuality.IsReferenceCamera(c) ||
                (c==service.source && TomBSDFRuntime.TomBSDFCaptureQuality.ActiveCount>0);
            hooks=HarmonyLib.Harmony.CreateAndPatchAll(typeof(StudioCarriers),"com.tomtom1010.planarreflections.carriers");
            KKAPI.Studio.SaveLoad.StudioSaveLoadApi.RegisterExtraBehaviour<CarrierScene>("com.tomtom1010.planar.scene");
            KKAPI.Studio.SaveLoad.StudioSaveLoadApi.SceneLoad+=StudioCarriers.Committed;
            StudioCarriers.Changed=SyncCarriers;StudioCarriers.LayerDemand=()=>service && service.Armed && (service.TransparentEnabled || service.RainEnabled);
            StudioCarriers.ScreenSetting=(item,r)=>{
                if(!screenSettings){
                    screenSettings=host.AddComponent<StudioScreenSettings>();
                    screenSettings.source=c=>c==StudioView();
                    screenSettings.capture=c=>TomBSDFRuntime.TomBSDFCaptureQuality.IsReferenceCamera(c) ||
                        (c==StudioView() && TomBSDFRuntime.TomBSDFCaptureQuality.ActiveCount>0);
                }
                screenSettings.Add(item,r);
            };
            foreach(var a in AppDomain.CurrentDomain.GetAssemblies()){
                var t=a.GetType("Screencap.ScreenshotManager",false);if(t==null)continue;
                var e=t.GetEvent("OnPreCapture");if(e!=null && e.EventHandlerType==typeof(Action)){shotBegin=e;e.AddEventHandler(null,(Action)PrepareShot);}break;
            }
        }
        void Start(){
            if(enabled){
                try{reflectionEditors=new MaterialReflectionAuthoring();}
                catch(Exception e){Logger.LogWarning("Optional reflection property editors unavailable: "+e.GetBaseException().Message);}
            }
        }
        internal static Camera StudioView(){
            if(!Studio.Studio.IsInstance())return null;
            var studio=Studio.Studio.Instance;
            var ctrl=studio?studio.cameraCtrl:null;
            if(!ctrl)return null;
            var cam=ctrl.GetComponent<Camera>();
            if(cam)return cam;
            var main=Camera.main;return main && main.GetComponentInParent<Studio.CameraControl>()==ctrl?main:null;
        }
        void SyncCarriers(){SyncCarriers(false);}
        void SyncCarriers(bool capture){
            if(!enabled || (!authoring && StudioCarriers.Registry.Count==0))return;
            if(service && (!armed || authoring) && !measuring){
                bool layers;var reg=StudioCarriers.Registry;var demand=reg.Demand(out layers);
                if(demand && StudioCarriers.Gate.Admit(StudioCarriers.Loading,capture)){
                    var cam=StudioView();service.Registry=reg;service.SwitchSource(cam);
                    if(cam){if(!authoring){service.receiver="";service.overrideWeight=-1;service.testNoShadows=service.testCadence=false;service.testDistance=0;service.testPixelLights=-1;}
                        service.Arm();service.PrepareCarrierLayers(layers);authoring=armed=true;}
                }else if(authoring){Stop();}
            }
        }
        void LateUpdate(){
            if(StudioSky.Current!=null)StudioSky.Current.Tick();
            SyncCarriers();
            if(armed || measuring)service.SwitchSource(StudioView());
            if(armed && !service.Armed && !service.WaitingForSource){Stop();}
        }
        internal bool measuring;
        internal void Stop(){service.Disarm();service.Registry=null;armed=authoring=measuring=false;service.SetContent(false,false);}
        void OnEnable(){if(screenSettings)screenSettings.enabled=true;}
        void OnDisable(){if(StudioSky.Current!=null)StudioSky.Current.Dispose();if(screenSettings)screenSettings.enabled=false;if(service)Stop();}
        void OnDestroy(){if(reflectionEditors!=null)reflectionEditors.Dispose();if(shotBegin!=null)shotBegin.RemoveEventHandler(null,(Action)PrepareShot);KKAPI.Studio.SaveLoad.StudioSaveLoadApi.SceneLoad-=StudioCarriers.Committed;StudioCarriers.Changed=null;StudioCarriers.LayerDemand=null;
            StudioCarriers.ScreenSetting=null;if(screenSettings)screenSettings.enabled=false;
            if(hooks!=null)hooks.UnpatchSelf();StudioSky.Reset();StudioCarriers.Reset();if(service){Stop();Destroy(service.gameObject);}}
    }

}
