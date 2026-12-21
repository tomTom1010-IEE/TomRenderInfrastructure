using System;
using HarmonyLib;
using MaterialEditorAPI;
using UnityEngine;

namespace TomRenderInfrastructure.Planar.KKS {
    // External authoring clients may keep using this facade. Normal ME edits,
    // load, copy, and reset all converge on MaterialAPI's applied-value methods.
    public static class ScreenReflectionAuthoring {
        public static bool SetAcceptance(GameObject root,object storageContext,Material material,string property,float value,bool reset){
            if(!root || !material || !material.HasProperty("_ReflectionsEnabled") ||
                !(ReflectionAppliedValues.NativeField(property) || property=="SSRWeight") ||
                !material.HasProperty("_"+property) || float.IsNaN(value) || float.IsInfinity(value))return false;
            var edit=MaterialEditorExtensionApi.GetEditService(root,storageContext);if(edit==null)return false;
            if(reset)edit.ResetFloat(material,property);else edit.SetFloat(material,property,Mathf.Clamp01(value));
            return true;
        }
    }

    internal sealed class MaterialReflectionAuthoring : IDisposable {
        readonly Harmony observer=new Harmony("com.tomtom1010.planarreflections.applied-values");
        internal MaterialReflectionAuthoring(){
            try {
                foreach(var pair in new[]{new[]{"SetFloat","FloatApplied"},new[]{"SetKeyword","KeywordApplied"}}){
                    var method=AccessTools.Method(typeof(MaterialAPI),pair[0],new[]{typeof(GameObject),typeof(string),typeof(string),pair[0]=="SetFloat"?typeof(float):typeof(bool)});
                    if(method==null || method.ReturnType!=typeof(bool))throw new MissingMethodException("MaterialAPI."+pair[0]);
                    observer.Patch(method,postfix:new HarmonyMethod(typeof(MaterialReflectionAuthoring),pair[1]));
                }
            }catch{observer.UnpatchSelf();throw;}
        }
        // Observe only completed, successful writes. Never alter the ME call's
        // arguments, result, repository, serialized overrides, or original code on disk.
        static void FloatApplied(GameObject __0,string __2,bool __result){
            if(__result && ReflectionAppliedValues.NativeField(__2))ReflectionAppliedValues.Refresh(__0);
        }
        static void KeywordApplied(GameObject __0,string __2,bool __result){
            if(__result && __2=="TOM_ENV_CONTROLS")ReflectionAppliedValues.Refresh(__0);
        }
        public void Dispose(){observer.UnpatchSelf();ReflectionAppliedValues.Release();}
    }
}
