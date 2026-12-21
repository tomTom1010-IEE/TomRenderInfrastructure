using System;
using System.Collections.Generic;
using UnityEngine;
using Studio;

namespace TomRenderInfrastructure.Planar.KKS {
    // Attached to the provider host only after the native Studio item was
    // encountered. Unmodified scenes never install an SSR update/render pump.
    public sealed class StudioScreenSettings : MonoBehaviour {
        const string Bundle="chara/tom/renderinfrastructure/ssr.unity3d";
        readonly SortedDictionary<int,Renderer> items=new SortedDictionary<int,Renderer>();
        readonly List<int> dead=new List<int>();
        internal Func<Camera,bool> source,capture;
        Renderer current;
        ScreenReflectionService service;
        internal ScreenReflectionService Active {get{return service;}}
        internal void Add(OCIItem item,Renderer r){items[item.itemInfo.dicKey]=r;}
        internal void Sync(){
            if(StudioCarriers.Loading){Stop();return;}
            Renderer choice=null;
            foreach(var p in items){
                var r=p.Value;if(!r){dead.Add(p.Key);continue;}
                var m=r.sharedMaterial;
                if(!choice && r.enabled && r.gameObject.activeInHierarchy && m && m.GetFloat("_ScreenReflectionEnabled")>=.5f)choice=r;
            }
            foreach(int k in dead)items.Remove(k);dead.Clear();
            if(!choice){Stop();if(items.Count==0)Destroy(this);return;}
            if(current==choice)return;
            Stop();current=choice;
            try{
                var sh=CommonLib.LoadAsset<ComputeShader>(Bundle,"TomReflectionTrace",false,string.Empty);
                var depth=CommonLib.LoadAsset<Shader>(Bundle,"TomScreenDepth",false,string.Empty);
                service=new ScreenReflectionService(choice,sh,depth,source,capture,()=>StudioCarriers.Loading);
                foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()){
                    if(assembly.GetType("Screencap.ScreenshotManager",false)==null)continue;
                    service.IsCoveragePass=ScreenReflectionService.CoverageDetector(assembly.GetType("alphaShot.AlphaShot2",false));
                    break;
                }
            }catch(Exception e){Debug.LogWarning("Tom screen reflections unavailable: "+e.Message);}
        }
        void LateUpdate(){Sync();}
        void Stop(){if(service!=null){service.Dispose();service=null;}current=null;}
        void OnDisable(){Stop();}
        void OnDestroy(){Stop();items.Clear();}
    }
}
