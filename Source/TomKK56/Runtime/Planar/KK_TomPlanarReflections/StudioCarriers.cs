using System;
using System.Collections.Generic;
using HarmonyLib;
using KKAPI.Studio.SaveLoad;
using KKAPI.Utilities;
using Studio;
using UnityEngine;

namespace TomRenderInfrastructure.Planar.KK {
    public sealed class CarrierScene : SceneCustomFunctionController {
        // Native OIItemInfo + ME still own all carrier values. Only the optional sky needs a scene key.
        protected override void OnSceneSave(){StudioSky.Save(GetExtendedData(),SetExtendedData);}
        protected override void OnSceneLoad(SceneOperationKind op,ReadOnlyDictionary<int,ObjectCtrlInfo> loaded){
            if(op!=SceneOperationKind.Import){StudioCarriers.Reset();StudioSky.Reset();}
            if(op==SceneOperationKind.Load)StudioSky.Load(GetExtendedData(),loaded);
            StudioCarriers.AwaitingCommit=true;
            if(loaded!=null)foreach(var v in loaded.Values)StudioCarriers.Attach(v as OCIItem,op==SceneOperationKind.Import);
            if(StudioCarriers.Registry.Count!=0 && loaded!=null)
                foreach(var v in loaded.Values){var item=v as OCIItem;if(item!=null)StudioCarriers.Gate.Queue(item.objectItem);}
        }
        protected override void OnObjectsCopied(ReadOnlyDictionary<int,ObjectCtrlInfo> copies){
            foreach(var v in copies.Values)StudioCarriers.Attach(v as OCIItem,true);
            StudioCarriers.Prime();
        }
        protected override void OnObjectDeleted(ObjectCtrlInfo info){StudioSky.Remove(info);StudioCarriers.Remove(info as OCIItem);}
    }
    internal static class StudioCarriers {
        internal static PlanarCarriers Registry=new PlanarCarriers();
        static readonly Dictionary<OCIItem,PlanarCarriers.Item> handles=new Dictionary<OCIItem,PlanarCarriers.Item>();
        static string sceneId;
        internal static readonly PlanarLoadDemand Gate=new PlanarLoadDemand();
        internal static bool AwaitingCommit;
        internal static bool Loading {get{return AwaitingCommit || StudioSaveLoadApi.LoadInProgress || StudioSaveLoadApi.ImportInProgress;}}
        internal static void Committed(object sender,SceneLoadEventArgs e){AwaitingCommit=false;PendingShotPrime=true;}
        internal static void Reset(){Registry=new PlanarCarriers();handles.Clear();sceneId=null;Gate.Reset();AwaitingCommit=false;}
        internal static void Remove(OCIItem item){
            PlanarCarriers.Item v;if(item!=null && handles.TryGetValue(item,out v)){handles.Remove(item);Registry.Remove(v);if(Registry.Count==0)Gate.Reset();}
        }
        internal static Action Changed;
        internal static Action<OCIItem,Renderer> ScreenSetting;
        internal static Func<bool> LayerDemand;
        internal static bool PendingShotPrime;
        internal static void Prime(){
            if(Changed!=null)Changed();
            if(!Loading && LayerDemand!=null && LayerDemand())SceneDiscovery.PrimeLoadedHierarchy();
            PendingShotPrime=true; // ME can apply renderer overrides after the native load callback.
        }
        static bool Id(string s){
            if(s==null || s.Length!=32)return false;
            foreach(char c in s)if(!Uri.IsHexDigit(c))return false;
            return true;
        }
        [HarmonyPostfix,HarmonyPatch(typeof(AddObjectItem),"Load",new[]{typeof(OIItemInfo),typeof(ObjectCtrlInfo),typeof(TreeNodeObject),typeof(bool),typeof(int)})]
        static void Loaded(OCIItem __result){
            Attach(__result,false);
            PendingShotPrime=true;
            if(StudioSaveLoadApi.LoadInProgress || StudioSaveLoadApi.ImportInProgress)return;
            if(Registry.Count!=0 && __result!=null)Gate.Queue(__result.objectItem);
            if(!Loading && __result!=null && __result.objectItem && LayerDemand!=null && LayerDemand())
                SceneDiscovery.NotifyHierarchy(__result.objectItem);
        }
        internal static void Attach(OCIItem item,bool remap){
            if(item==null || !item.objectItem)return;
            var go=item.objectItem;var ctl=go.GetComponent<Renderer>();var mat=ctl?ctl.sharedMaterial:null;
            if(mat && mat.shader.name=="tom/ScreenReflectionControl"){if(ScreenSetting!=null)ScreenSetting(item,ctl);return;}
            if(!mat || mat.shader.name!="tom/PlanarReflectionControl" || !go.transform.Find("Rain selector"))return;
            if(handles.ContainsKey(item)){if(!remap)return;Remove(item);}
            var panel=item.itemInfo.panel;if(panel==null || item.checkPanel)return;
            string s=panel.filePath??"";string[] fields=s.Split('_');
            bool stored=fields.Length==3 && fields[0]=="tomplanar1" && Id(fields[1]) && Id(fields[2]);
            if(!stored && s.Length!=0)return;
            if(sceneId==null)sceneId=stored && !remap?fields[1]:Guid.NewGuid().ToString("N");
            string id=stored && !remap?fields[2]:Guid.NewGuid().ToString("N");
            if(Registry.HasId(id))return; // Genuine copies are rekeyed in OnObjectsCopied.
            var v=new PlanarCarriers.Item{id=id,pose=go.transform,controls=ctl,rainName=go.transform.Find("Rain selector").GetComponent<Renderer>()};
            if(Registry.Add(v)){handles[item]=v;if(!stored || remap)panel.filePath="tomplanar1_"+sceneId+"_"+id;}
        }
    }
}
