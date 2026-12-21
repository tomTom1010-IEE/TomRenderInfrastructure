using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace TomRenderInfrastructure.Planar {
    [Serializable] public sealed class LayerWitness {
        public string root,renderer,path,material,shader;
        public int rendererId,materialId,queue,submesh,face;
        public bool particle;
    }
    // Independent of the source camera's transparent queue, depth texture, and scene-color router.
    sealed class PlanarLayers : IDisposable {
        readonly RendererInterest visible;
        readonly IDisposable queueLease;
        readonly List<Material> materials=new List<Material>();
        readonly List<ReflectionProbeBlendInfo> probes=new List<ReflectionProbeBlendInfo>();
        readonly Plane[] planes=new Plane[6];
        readonly List<Draw> draws=new List<Draw>();
        readonly List<Material> proxies=new List<Material>();
        readonly Dictionary<ParticleSystemRenderer,Mesh> baked=new Dictionary<ParticleSystemRenderer,Mesh>();
        readonly List<ParticleSystemRenderer> expired=new List<ParticleSystemRenderer>();
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        bool needsPrime=true;
        internal PlanarLayers(){queueLease=SceneDiscovery.WatchTransparentQueue(out visible);SceneManager.sceneUnloaded+=Unloaded;PrimeIfNeeded();}
        internal void PrimeIfNeeded(){if(needsPrime && SceneDiscovery.PrimeLoadedHierarchy())needsPrime=false;}
        static readonly int accept=Shader.PropertyToID("_TomS2TransientAcceptance");
        static readonly int nativeDepth=Shader.PropertyToID("_TomS2NativeDepth");
        struct Draw {
            public Renderer r;public Mesh mesh;public Material mat,native,source;public int sub,queue,layer,order,id,pass,nativePass;public float distance;public bool glass;
            public Matrix4x4 particleToWorld;
            public int face;
        }
        static bool Eligible(Material m){return m && m.renderQueue>2500 && m.renderQueue<4000;}
        static bool Under(Transform t,string name){
            if(string.IsNullOrEmpty(name))return true;
            while(t){if(t.name==name)return true;t=t.parent;}return false;
        }
        static float F(Material m,string n,float alt){return m.HasProperty(n)?m.GetFloat(n):alt;}
        static Color C(Material m,string n,Color alt){return m.HasProperty(n)?m.GetColor(n):alt;}
        static void Map(Material dst,string slot,Material src,string name,Texture fallback){
            bool have=src.HasProperty(name);var tex=have?src.GetTexture(name):null;
            dst.SetTexture(slot,tex?tex:fallback);
            var s=have?src.GetTextureScale(name):Vector2.one;var b=have?src.GetTextureOffset(name):Vector2.zero;
            dst.SetVector(slot+"_ST",new Vector4(s.x,s.y,b.x,b.y));
        }
        public int Prepare(Camera c,Shader shader,RenderTexture depth,Vector4 range,bool alpha,bool rain,string root){
            draws.Clear();GeometryUtility.CalculateFrustumPlanes(c.projectionMatrix*c.worldToCameraMatrix,planes);
            var eye=c.worldToCameraMatrix.inverse.MultiplyPoint3x4(Vector3.zero);
            var inv=(GL.GetGPUProjectionMatrix(c.projectionMatrix,true)*c.worldToCameraMatrix).inverse;
            var sort=c.transparencySortMode;var axis=c.transparencySortAxis;
            if(sort==TransparencySortMode.Default){sort=GraphicsSettings.transparencySortMode;axis=GraphicsSettings.transparencySortAxis;}
            bool axial=sort==TransparencySortMode.Orthographic || (sort==TransparencySortMode.Default && c.orthographic);
            expired.Clear();foreach(var x in baked)if(!x.Key)expired.Add(x.Key);
            foreach(var k in expired){Drop(baked[k]);baked.Remove(k);}
            for(int i=0;i<visible.Count;i++){
                var r=visible[i];if(!r || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy ||
                    (c.cullingMask & (1<<r.gameObject.layer))==0 || !GeometryUtility.TestPlanesAABB(planes,r.bounds))continue;
                var ps=r as ParticleSystemRenderer;
                if(ps?(!rain || !Under(ps.transform,root)):!alpha)continue;
                r.GetSharedMaterials(materials);Mesh mesh=null;var particleToWorld=Matrix4x4.identity;
                if(ps){
                    var main=ps.GetComponent<ParticleSystem>().main;
                    if(main.simulationSpace==ParticleSystemSimulationSpace.Local)particleToWorld=ps.localToWorldMatrix;
                    else if(main.simulationSpace==ParticleSystemSimulationSpace.Custom && main.customSimulationSpace)
                        particleToWorld=main.customSimulationSpace.localToWorldMatrix;
                    if(!baked.TryGetValue(ps,out mesh)){mesh=new Mesh{name="Planar particle snapshot",hideFlags=HideFlags.HideAndDontSave};baked.Add(ps,mesh);}
                    mesh.Clear();ps.BakeMesh(mesh,c,false);if(mesh.vertexCount==0)continue;
                }
                for(int sub=0;sub<materials.Count;sub++){
                    var m=materials[sub];if(!Eligible(m) || (mesh && sub>=mesh.subMeshCount))continue;
                    int j=draws.Count;
                    if(proxies.Count<=j)proxies.Add(new Material(shader){hideFlags=HideFlags.HideAndDontSave});
                    Material p=proxies[j];
                    bool glass=m.shader.name=="tom/BSDFGlass";
                    Map(p,"_S2Main",m,"_MainTex",Texture2D.whiteTexture);
                    Map(p,"_S2Mask",m,"_AlphaMask",Texture2D.whiteTexture);
                    Map(p,"_S2Emission",m,"_EmissionMask",Texture2D.whiteTexture);
                    p.SetColor("_S2Tint",C(m,"_BaseColor",C(m,"_TintColor",C(m,"_Color",Color.white))));
                    p.SetColor("_S2Glow",C(m,"_EmissionColor",Color.black)*F(m,"_EmissionIntensity",1));
                    p.SetVector("_S2Range",range);p.SetVector("_S2Eye",eye);p.SetMatrix("_S2Inverse",inv);
                    p.SetTexture("_S2Opaque",depth);p.SetVector("_S2Size",new Vector4(1f/depth.width,1f/depth.height,SystemInfo.usesReversedZBuffer?0:1,0));
                    p.SetFloat("_S2Cull",F(m,"_CullOption",F(m,"_Cull",ps?0:2)));
                    p.SetFloat("_S2Cutoff",F(m,"_AlphaClip",0)>.5f?F(m,"_Cutoff",.5f):0);
                    bool add=F(m,"_DstBlend",-1)==1 || m.shader.name.IndexOf("Additive",StringComparison.OrdinalIgnoreCase)>=0;
                    int nativePass=m.FindPass("ForwardBase");if(nativePass<0)nativePass=m.FindPass("FORWARD");
                    if(nativePass<0)nativePass=m.FindPass("FORWARD_BASE");
                    if(nativePass<0)nativePass=m.FindPass("ForwardBaseFront");
                    if(nativePass<0 && m.passCount==1)nativePass=0;
                    bool native=!glass && !ps && !add && nativePass>=0;
                    p.SetVector("_S2Data",new Vector4(F(m,"_Coverage",F(m,"_Alpha",1)),ps?Mathf.Max(.001f,F(m,"_InvFade",2)):0,ps?1:0,native?1:0));
                    p.SetVector("_S2Optics",new Vector4(glass?Mathf.Max(1,F(m,"_IOR",1.5f)):0,F(m,"_Roughness",.1f),
                        F(m,"_GlassThickness",.01f)/Mathf.Max(.0001f,F(m,"_GlassAbsorptionDistance",.1f)),F(m,"_ReflectionIntensity",1)));
                    if(glass){
                        Map(p,"_S2Thickness",m,"_GlassThicknessMap",Texture2D.whiteTexture);
                        Map(p,"_S2Roughness",m,"_RoughnessMap",Texture2D.whiteTexture);
                        p.SetColor("_S2Absorb",C(m,"_GlassAbsorptionColor",Color.white));
                        Texture cube=ReflectionProbe.defaultTexture;Vector4 hdr=ReflectionProbe.defaultTextureHDRDecodeValues;
                        if(r.reflectionProbeUsage!=ReflectionProbeUsage.Off){
                            probes.Clear();r.GetClosestReflectionProbes(probes);
                            ReflectionProbe best=null;float weight=-1;
                            foreach(var b in probes)if(b.probe && b.probe.texture && b.weight>weight){best=b.probe;weight=b.weight;}
                            if(best){cube=best.texture;hdr=best.textureHDRDecodeValues;}
                        }
                        p.SetTexture("_S2Probe",cube);p.SetVector("_S2Decode",hdr);
                    }
                    var draw=new Draw{r=r,mesh=mesh,particleToWorld=particleToWorld,mat=p,source=m,glass=glass,native=native?m:null,nativePass=nativePass,sub=sub,queue=m.renderQueue,layer=SortingLayer.GetLayerValueFromID(r.sortingLayerID),
                        order=r.sortingOrder,id=r.GetInstanceID(),distance=sort==TransparencySortMode.CustomAxis?Vector3.Dot(axis,r.bounds.center-eye):
                            axial?-c.worldToCameraMatrix.MultiplyPoint(r.bounds.center).z:(r.bounds.center-eye).sqrMagnitude,pass=add?4:3};
                    if(native && m.shader.name=="tom/BSDFAlphaBackFront"){
                        int back=m.FindPass("ForwardBaseBack");
                        if(back>=0){
                            if(proxies.Count<=j+1)proxies.Add(new Material(shader){hideFlags=HideFlags.HideAndDontSave});
                            var opposite=draw;opposite.mat=proxies[j+1];opposite.mat.CopyPropertiesFromMaterial(p);
                            opposite.mat.SetFloat("_S2Cull",1);opposite.nativePass=back;draw.face=1;p.SetFloat("_S2Cull",2);
                            draws.Add(opposite);
                        }
                    }
                    draws.Add(draw);
                }
            }
            draws.Sort(Compare);
            return draws.Count;
        }
        static int Compare(Draw a,Draw b){
            int v=a.layer.CompareTo(b.layer);if(v==0)v=a.order.CompareTo(b.order);if(v==0)v=a.queue.CompareTo(b.queue);
            if(v==0)v=b.distance.CompareTo(a.distance);if(v==0)v=a.id.CompareTo(b.id);if(v==0)v=a.sub.CompareTo(b.sub);
            return v==0?a.face.CompareTo(b.face):v;
        }
        internal LayerWitness[] Witness(){
            var rows=new LayerWitness[draws.Count];
            for(int i=0;i<rows.Length;i++){var d=draws[i];var t=d.r.transform;
                var path=t.name;for(var a=t.parent;a;a=a.parent)path=a.name+"/"+path;
                rows[i]=new LayerWitness{root=t.root.name,renderer=d.r.name,path=path,rendererId=d.id,
                    material=d.source.name,materialId=d.source.GetInstanceID(),shader=d.source.shader.name,
                    submesh=d.sub,face=d.face,queue=d.queue,particle=d.r is ParticleSystemRenderer};}
            return rows;
        }
        public void Record(CommandBuffer cb,Material helper,RenderTexture rgb,RenderTexture scratch,RenderTexture frame,RenderTexture dsv,RenderTexture capturedDepth,bool ranged,RenderTexture wideDepth=null,Material depthWindow=null){
            if(draws.Count==0)return;
            var vp=new Rect(0,0,rgb.width,rgb.height);
            cb.GetTemporaryRT(accept,rgb.width,rgb.height,0,FilterMode.Point,RenderTextureFormat.RHalf,RenderTextureReadWrite.Linear);
            bool hasNative=false;foreach(var d in draws)if(d.native){hasNative=true;break;}
            if(hasNative)cb.GetTemporaryRT(nativeDepth,rgb.width,rgb.height,24,FilterMode.Point,RenderTextureFormat.Depth,RenderTextureReadWrite.Linear);
            block.Clear();block.SetTexture("_S2RGB",rgb);block.SetFloat("_S2Ranged",ranged?1:0);
            cb.SetRenderTarget(accept);cb.SetViewport(vp);cb.DrawProcedural(Matrix4x4.identity,helper,2,MeshTopology.Triangles,3,1,block);
            var targets=new RenderTargetIdentifier[]{rgb,accept};
            var nativeZ=new RenderTargetIdentifier(nativeDepth);
            foreach(var d in draws){
                if(d.glass){
                    cb.CopyTexture(rgb,0,0,scratch,0,0);d.mat.SetTexture("_S2Backdrop",scratch);
                }
                if(d.native){
                    // Do not let a material's ZWrite corrupt either the soft-depth snapshot
                    // or the published nearest hit. Both color solves see the same occluders.
                    cb.CopyTexture(capturedDepth,nativeZ);cb.SetRenderTarget(scratch,nativeZ);
                    cb.SetViewport(vp);cb.ClearRenderTarget(false,true,Color.clear);cb.DrawRenderer(d.r,d.native,d.sub,d.nativePass);
                    if(wideDepth){
                        // The padded color surface can still serve as the white scratch at x=0.
                        cb.SetRenderTarget(frame,wideDepth);cb.SetViewport(vp);
                        PlanarDepthWindow.Copy(cb,depthWindow,capturedDepth,0);
                    }else{cb.CopyTexture(capturedDepth,nativeZ);cb.SetRenderTarget(frame,nativeZ);cb.SetViewport(vp);}
                    cb.ClearRenderTarget(false,true,Color.white);cb.DrawRenderer(d.r,d.native,d.sub,d.nativePass);
                    d.mat.SetTexture("_S2Black",scratch);d.mat.SetTexture("_S2White",frame);
                }
                cb.SetRenderTarget(targets,dsv);cb.SetViewport(vp);
                if(d.mesh)cb.DrawMesh(d.mesh,d.particleToWorld,d.mat,d.sub,d.pass);
                else cb.DrawRenderer(d.r,d.mat,d.sub,d.pass);
                // Do not depth-test subsequent color against transparent layers. Only
                // this depth-only draw selects the nearest covered, accepted hit.
                if(d.mesh)cb.DrawMesh(d.mesh,d.particleToWorld,d.mat,d.sub,6);
                else cb.DrawRenderer(d.r,d.mat,d.sub,6);
            }
            cb.SetRenderTarget(scratch,0);cb.SetViewport(vp);
            cb.SetGlobalTexture("_S2Acceptance",accept);cb.DrawProcedural(Matrix4x4.identity,helper,5,MeshTopology.Triangles,3,1,block);
            cb.SetGlobalTexture("_S2Acceptance",Texture2D.blackTexture);
            cb.CopyTexture(scratch,0,0,rgb,0,0);
            if(ranged){
                block.SetFloat("_S2ClearZ",SystemInfo.usesReversedZBuffer?0:1);
                cb.SetRenderTarget(scratch,dsv);cb.SetViewport(vp);cb.DrawProcedural(Matrix4x4.identity,helper,7,MeshTopology.Triangles,3,1,block);
            }
            cb.CopyTexture(dsv,capturedDepth);cb.ReleaseTemporaryRT(accept);
            if(hasNative)cb.ReleaseTemporaryRT(nativeDepth);
        }
        static void Drop(UnityEngine.Object o){if(Application.isPlaying)UnityEngine.Object.Destroy(o);else UnityEngine.Object.DestroyImmediate(o);}
        void Unloaded(Scene scene){ClearResources();}
        void ClearResources(){foreach(var p in proxies)Drop(p);foreach(var m in baked.Values)Drop(m);
            draws.Clear();proxies.Clear();baked.Clear();materials.Clear();probes.Clear();block.Clear();}
        public void Dispose(){SceneManager.sceneUnloaded-=Unloaded;queueLease.Dispose();ClearResources();}
    }
}
