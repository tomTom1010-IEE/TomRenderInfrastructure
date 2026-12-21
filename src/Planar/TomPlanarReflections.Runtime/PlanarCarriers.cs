using System;
using System.Collections.Generic;
using UnityEngine;

namespace TomRenderInfrastructure.Planar {
    // Dormant admission must not advance shared discovery (especially while a
    // probe is acquiring its first faces). Observe shared materials, never clone them.
    public sealed class PlanarLoadDemand {
        readonly HashSet<GameObject> roots=new HashSet<GameObject>();
        readonly HashSet<Renderer> candidates=new HashSet<Renderer>();
        readonly List<Renderer> scratch=new List<Renderer>();
        readonly List<Material> slots=new List<Material>();
        int cursor; bool initial=true;
        public void Queue(GameObject root){if(root)roots.Add(root);}
        public void Reset(){roots.Clear();candidates.Clear();scratch.Clear();slots.Clear();cursor=0;initial=true;}
        bool Check(Renderer r,bool remember){
            if(!r || !r.gameObject.scene.IsValid())return false;
            r.GetSharedMaterials(slots);
            foreach(var m in slots){
                if(!m || !m.HasProperty("_PlanarReflectionWeight"))continue;
                var s=m.shader.name;
                if(s!="tom/BSDF" && s!="tom/BSDFCutout" && s!="tom/BSDFTess" && s!="tom/BSDFCutoutTess")continue;
                if(remember)candidates.Add(r);
                if(r.enabled && !r.forceRenderingOff && r.gameObject.activeInHierarchy && m.GetFloat("_PlanarReflectionWeight")>0 && MaterialReflectionPolicy.AcceptsPlanar(m))return true;
            }
            return false;
        }
        public bool Admit(bool loading,bool exhaustive){
            if(loading)return false;
            foreach(var root in roots){
                if(!root)continue;
                var parent=root.transform.parent;while(parent && !roots.Contains(parent.gameObject))parent=parent.parent;
                if(parent)continue;
                root.GetComponentsInChildren(true,scratch);foreach(var r in scratch)Check(r,true);
            }
            roots.Clear();scratch.Clear();
            foreach(var r in candidates)if(Check(r,false))return true;
            candidates.RemoveWhere(Dead);
            // Complement Studio object notifications with the already indexed
            // renderer list for late plugin-created objects or shader replacements.
            var list=SceneDiscovery.Renderers() as IList<Renderer>;
            if(list!=null && list.Count!=0){
                int n=initial||exhaustive?list.Count:Math.Min(32,list.Count);
                initial=false;
                for(int i=0;i<n;i++){if(cursor>=list.Count)cursor=0;if(Check(list[cursor++],true))return true;}
            }
            return false;
        }
        static bool Dead(Renderer r){return !r;}
    }
    // Only an instantiated Studio item is admitted. Neither a prefab nor ME's
    // discovery object registers through Awake/OnEnable.
    public sealed class PlanarCarriers {
        public sealed class Item {
            public string id;
            public Transform pose;
            public Renderer controls, rainName;
            public Material Material {get{return controls?controls.sharedMaterial:null;}}
            public bool Enabled {get{var m=Material;return pose && controls && pose.gameObject.activeInHierarchy && controls.enabled &&
                m && m.shader.name=="tom/PlanarReflectionControl" && m.GetFloat("_PlanarPlaneEnabled")>=.5f;}}
            public string RainRoot(){
                var m=rainName?rainName.sharedMaterial:null;if(!m)return "";
                var name=m.name;while(name.EndsWith(" (Instance)",StringComparison.Ordinal))name=name.Substring(0,name.Length-11);
                return name=="All Rain"?"":name;
            }
            public Vector4 extent,x,z;public Vector3 normal;
            public bool Frame(Material m){
                var M=pose.localToWorldMatrix;
                var a=M.MultiplyVector(Vector3.right);var b=M.MultiplyVector(Vector3.forward);
                normal=pose.worldToLocalMatrix.transpose.MultiplyVector(Vector3.up).normalized;
                var w=a.magnitude*m.GetFloat("_PlanarPlaneWidth")*.5f;var h=b.magnitude*m.GetFloat("_PlanarPlaneLength")*.5f;
                a.Normalize();b.Normalize();var p=pose.position;
                if(!(w>0 && h>0 && w<float.MaxValue && h<float.MaxValue && normal.sqrMagnitude>.99f &&
                    Mathf.Abs(Vector3.Dot(a,b))<.001f && M.determinant!=0))return false;
                x=new Vector4(a.x,a.y,a.z,-Vector3.Dot(a,p));z=new Vector4(b.x,b.y,b.z,-Vector3.Dot(b,p));
                extent=new Vector4(w,h,Mathf.Clamp(m.GetFloat("_PlanarHeightTolerance"),.001f,2),
                    Mathf.Clamp(m.GetFloat("_PlanarEdgeFade"),0,Mathf.Min(w,h)));return true;
            }
            public bool Touches(Bounds b){
                Vector3 e=b.extents,p=b.center-pose.position;
                return Touch(p,e,x,extent.x) && Touch(p,e,z,extent.y) && Touch(p,e,normal,extent.z);
            }
            public bool InView(Plane[] frustum){
                foreach(var side in frustum){
                    var n=side.normal;
                    float r=Mathf.Abs(Vector3.Dot(n,x))*extent.x+Mathf.Abs(Vector3.Dot(n,z))*extent.y+Mathf.Abs(Vector3.Dot(n,normal))*extent.z;
                    if(side.GetDistanceToPoint(pose.position)<-r)return false;
                }
                return true;
            }
            public bool Accepts(Renderer r){
                if(!Touches(r.bounds))return false;
                var mf=r.GetComponent<MeshFilter>();var mesh=mf?mf.sharedMesh:null;if(!mesh)return true;
                var size=mesh.bounds.size;float eps=Mathf.Max(size.x,Mathf.Max(size.y,size.z))*1e-5f;
                var axis=size.x<=eps?Vector3.right:size.y<=eps?Vector3.up:size.z<=eps?Vector3.forward:Vector3.zero;
                return axis==Vector3.zero || Mathf.Abs(Vector3.Dot(r.worldToLocalMatrix.transpose.MultiplyVector(axis).normalized,normal))>=.70710678f;
            }
            static bool Touch(Vector3 p,Vector3 e,Vector3 a,float half){
                return Mathf.Abs(Vector3.Dot(a,p))<=half+Mathf.Abs(a.x)*e.x+Mathf.Abs(a.y)*e.y+Mathf.Abs(a.z)*e.z;
            }
        }
        readonly List<Item> items=new List<Item>();
        public int Count{get{return items.Count;}}
        readonly Dictionary<Camera,Item> last=new Dictionary<Camera,Item>();
        readonly List<Camera> dead=new List<Camera>();
        public bool Add(Item v){
            foreach(var i in items)if(i.pose==v.pose || i.id==v.id)return false;
            items.Add(v);return true;
        }
        public bool HasId(string id){foreach(var i in items)if(i.pose && i.id==id)return true;return false;}
        public void Remove(Item v){items.Remove(v);}
        public bool Demand(out bool layers){
            bool any=false;layers=false;
            for(int i=items.Count-1;i>=0;--i){
                var v=items[i];if(!v.pose){items.RemoveAt(i);continue;}
                if(!v.Enabled)continue;any=true;var m=v.Material;
                layers|=m.GetFloat("_PlanarContentMode")>=.5f || m.GetFloat("_PlanarIncludeRain")>=.5f;
            }
            dead.Clear();foreach(var p in last)if(!p.Key || !p.Value.pose || !p.Value.Enabled)dead.Add(p.Key);
            foreach(var c in dead)last.Remove(c);return any;
        }
        public Item Select(Camera cam,TomPlanarReflectionControl service){
            Item old;last.TryGetValue(cam,out old);Item best=null;int priority=int.MinValue;
            var eye=cam.worldToCameraMatrix.inverse.MultiplyPoint3x4(Vector3.zero);
            foreach(var v in items){
                if(!v.Enabled)continue;var m=v.Material;int rank=Mathf.RoundToInt(m.GetFloat("_PlanarPlanePriority"));
                if(rank<priority || !v.Frame(m) || Vector3.Dot(v.normal,eye-v.pose.position)<=m.GetFloat("_PlanarClipBias") ||
                    !TomPlanarReflectionControl.ValidRange(Range(m)) || !service.HasReceiver(cam,v))continue;
                if(best==null || rank>priority || v==old || (best!=old && string.CompareOrdinal(v.id,best.id)<0)){best=v;priority=rank;}
            }
            if(best!=null){
                // Nearby parallel floors can share a material and both be within
                // the artist's tolerance. Do not let the losing floor reuse this packet.
                foreach(var v in items){
                    if(v==best || !v.Enabled || v.Material.GetFloat("_PlanarPlaneGroup")!=best.Material.GetFloat("_PlanarPlaneGroup") ||
                        !v.Frame(v.Material) || Vector3.Dot(v.normal,best.normal)<.99999f)continue;
                    Vector3 delta=v.pose.position-best.pose.position;
                    if(Mathf.Abs(Vector3.Dot(delta,best.x))>best.extent.x+v.extent.x*Mathf.Abs(Vector3.Dot((Vector3)best.x,(Vector3)v.x))+v.extent.y*Mathf.Abs(Vector3.Dot((Vector3)best.x,(Vector3)v.z)) ||
                       Mathf.Abs(Vector3.Dot(delta,best.z))>best.extent.y+v.extent.x*Mathf.Abs(Vector3.Dot((Vector3)best.z,(Vector3)v.x))+v.extent.y*Mathf.Abs(Vector3.Dot((Vector3)best.z,(Vector3)v.z)))continue;
                    float separation=Mathf.Abs(Vector3.Dot(delta,best.normal));
                    if(separation>1e-5f)best.extent.z=Mathf.Min(best.extent.z,.5f*separation);
                }
                last[cam]=best;
            }else last.Remove(cam);return best;
        }
        public static Vector4 Range(Material m){return new Vector4(m.GetFloat("_PlanarNear"),m.GetFloat("_PlanarFar"),m.GetFloat("_PlanarNearFade"),m.GetFloat("_PlanarFarFade"));}
    }
}
