using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace TomRenderInfrastructure.Planar.KKS {
    public static class ReflectionAppliedValues {
        internal static readonly HashSet<ReflectionBindingRoot> bindings=new HashSet<ReflectionBindingRoot>();
        internal static bool NativeField(string name){return name=="ReflectionsEnabled" || name=="ProbeWeight" || name=="SkyWeight";}
        internal static bool Supported(Material m){
            if(!m || !m.HasProperty("_ReflectionsEnabled") || !m.HasProperty("_ProbeWeight") || !m.HasProperty("_SkyWeight"))return false;
            switch(m.shader.name){
                case "tom/BSDF":case "tom/BSDFCutout":case "tom/BSDFTess":case "tom/BSDFCutoutTess":
                case "tom/BSDFAlpha":case "tom/BSDFAlphaBackFront":case "tom/BSDFGlass":return true;
                default:return false;
            }
        }
        public static void Refresh(GameObject edited){
            if(!edited)return;
            // Only ME's edited subtree, never enumerate Studio objects or cameras.
            foreach(var r in edited.GetComponentsInChildren<Renderer>(true)){
                bool custom=false;
                foreach(var m in r.sharedMaterials){
                    if(!Supported(m))continue;
                    MaterialReflectionPolicy.Sync(m);custom|=MaterialReflectionPolicy.IsCustom(m);
                }
                ReflectionBindingRoot binding=null;
                foreach(var b in r.GetComponents<ReflectionBindingRoot>())if(b.Target==r){binding=b;break;}
                if(!custom){if(binding)binding.Retire();continue;}
                if(!binding){binding=r.gameObject.AddComponent<ReflectionBindingRoot>();binding.Target=r;bindings.Add(binding);}
                binding.Apply();
            }
        }
        internal static void Release(){
            foreach(var b in new List<ReflectionBindingRoot>(bindings))if(b)b.Retire();
            bindings.Clear();
        }
    }

    // Only nondefault native-acceptance materials need dynamic probe attribution.
    public sealed class ReflectionBindingRoot : MonoBehaviour {
        internal Renderer Target;
        readonly List<ReflectionProbeBlendInfo> probes=new List<ReflectionProbeBlendInfo>();
        readonly List<Material> slots=new List<Material>();
        MaterialPropertyBlock props;
        internal void Apply(){
            var r=Target;if(!r){Retire();return;}
            r.GetSharedMaterials(slots);bool needed=false;
            foreach(var m in slots){if(!ReflectionAppliedValues.Supported(m))continue;MaterialReflectionPolicy.Sync(m);needed|=MaterialReflectionPolicy.IsCustom(m);}
            if(!needed){Retire();return;}
            if(props==null)props=new MaterialPropertyBlock();
            float share=0;probes.Clear();
            if(r.reflectionProbeUsage!=ReflectionProbeUsage.Off)r.GetClosestReflectionProbes(probes);
            foreach(var p in probes)if(p.probe && p.probe.texture && p.weight>0){
                if(r.reflectionProbeUsage==ReflectionProbeUsage.Simple){share=1;break;}share+=p.weight;
            }
            var sky=ReflectionProbe.defaultTexture;var decode=ReflectionProbe.defaultTextureHDRDecodeValues;
            r.GetPropertyBlock(props);MaterialReflectionPolicy.Bind(props,share,sky,decode);r.SetPropertyBlock(props);
            for(int i=0;i<slots.Count;i++)if(ReflectionAppliedValues.Supported(slots[i]) && MaterialReflectionPolicy.IsCustom(slots[i])){
                r.GetPropertyBlock(props,i);if(props.isEmpty)continue;
                MaterialReflectionPolicy.Bind(props,share,sky,decode);r.SetPropertyBlock(props,i);
            }
        }
        void LateUpdate(){Apply();}
        internal void Retire(){enabled=false;Target=null;ReflectionAppliedValues.bindings.Remove(this);if(Application.isPlaying)Destroy(this);else DestroyImmediate(this);}
        void OnDestroy(){ReflectionAppliedValues.bindings.Remove(this);}
    }
}
