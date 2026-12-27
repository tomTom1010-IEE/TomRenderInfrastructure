using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TomKK56.Editor;
using System.Xml;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using TomBSDFRuntime;
using TomProbeRuntime;
using TomShadersX;
using Object = UnityEngine.Object;

// Run only in the isolated 5.6 project. Never open/save an artist's scene here.
public static class KKContentBuild
{
    const string Generated="Assets/Generated/";
    const string Mods="Assets/Mods/";
    const string Lighting="TomLightingProbes";
    const string Bsdf="TomBSDF";
    const string TomX="TomX";

#pragma warning disable 0649
    [Serializable] class Scalar { public string key; public float value; }
    [Serializable] class Tint { public string key; public Color value; }
    [Serializable] class Map { public string key,texture; public Vector2 offset,scale; }
    [Serializable] class Definition {
        public string name;
        public int queue;
        public Scalar[] floats;
        public Tint[] colors;
        public Map[] textures;
    }
    [Serializable] class Defaults { public Definition[] definitions; }
#pragma warning restore 0649

    static Dictionary<string,Definition> defaults;
    static readonly Dictionary<string,Shader> shaders=new Dictionary<string,Shader>();
    static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
    static readonly Dictionary<string,List<string>> groups=new Dictionary<string,List<string>>();
    static readonly Dictionary<string,string> moduleFor=new Dictionary<string,string>();
    static readonly HashSet<string> sourceObjects=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly HashSet<string> studioObjects=new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    static Shader Get(string name)
    {
        Shader sh;
        if (!shaders.TryGetValue(name,out sh) || !sh) throw new InvalidOperationException("Shader missing: "+name);
        return sh;
    }
    static void Add(string module,string bundle,string asset)
    {
        List<string> paths;
        if (!groups.TryGetValue(bundle,out paths)) {
            groups.Add(bundle,paths=new List<string>()); moduleFor.Add(bundle,module);
        }
        if (!paths.Contains(asset)) paths.Add(asset);
    }

    static Material MakeMaterial(string name,string shader)
    {
        Material mat;
        if (materials.TryGetValue(name,out mat)) {
            if(mat.shader.name!=shader) throw new InvalidOperationException("Mismatched material "+name);
            return mat;
        }
        var path=Generated+name+".mat";
        mat=AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat) { mat=new Material(Get(shader)); AssetDatabase.CreateAsset(mat,path); }
        else mat.shader=Get(shader);
        mat.name=name;
        Definition def;
        if (!defaults.TryGetValue(name,out def)) throw new InvalidOperationException("KKS material not found: "+name);
        foreach(var e in def.floats) if(mat.HasProperty(e.key)) mat.SetFloat(e.key,e.value);
        foreach(var e in def.colors) if(mat.HasProperty(e.key)) mat.SetColor(e.key,e.value);
        mat.renderQueue=def.queue;

        if (name.StartsWith("m_Tom") && shader.StartsWith("tom/")) TomXDefaults.Fill(mat);
        foreach(var tex in def.textures) {
            // Immutable KKS physical tables are bound globally in the player.
            if(tex.key.StartsWith("_TomBSDF")) continue;
            if(!mat.HasProperty(tex.key)) throw new InvalidOperationException(name+" missing "+tex.key);
            if(!String.IsNullOrEmpty(tex.texture)) {
                var t=mat.GetTexture(tex.key);
                if(!t) throw new InvalidOperationException("Unbound default "+name+tex.key);
                if(!AssetDatabase.Contains(t)) {
                    var file=Generated+t.name+".asset";
                    var saved=AssetDatabase.LoadAssetAtPath<Texture2D>(file);
                    if(saved)mat.SetTexture(tex.key,saved);
                    else {t.hideFlags=HideFlags.None; AssetDatabase.CreateAsset(t,file);}
                }
            }
            mat.SetTextureScale(tex.key,tex.scale); mat.SetTextureOffset(tex.key,tex.offset);
        }
        EditorUtility.SetDirty(mat);
        materials.Add(name,mat);
        return mat;
    }

    static Renderer Assign(GameObject go,Material material)
    {
        if(!go.GetComponent<MeshFilter>()) go.AddComponent<MeshFilter>();
        var r=go.GetComponent<MeshRenderer>();
        if(!r) r=go.AddComponent<MeshRenderer>();
        r.sharedMaterial=material;
        r.shadowCastingMode=ShadowCastingMode.Off;
        r.receiveShadows=false;
        r.reflectionProbeUsage=ReflectionProbeUsage.Off;
        r.lightProbeUsage=LightProbeUsage.Off;
        return r;
    }

    static GameObject Create(string name,int layer, bool quad)
    {
        var go=quad?GameObject.CreatePrimitive(PrimitiveType.Quad):new GameObject();
        var collider=go.GetComponent<Collider>();
        if(collider) Object.DestroyImmediate(collider);
        go.name=name;go.layer=layer;
        return go;
    }

    static void Save(string module,string bundle,GameObject go)
    {
        string path=Generated+go.name+".prefab";
        // In 5.6 CreatePrefab on an existing path regenerates the component
        // IDs even with ReplaceNameBased. Reuse the native prefab when present.
        var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var saved=existing?PrefabUtility.ReplacePrefab(go,existing,ReplacePrefabOptions.ReplaceNameBased):
            PrefabUtility.CreatePrefab(path,go);
        if(!saved)throw new InvalidOperationException(path);
        Add(module,bundle,path);
    }

    static void Sources(string module)
    {
        var xml=new XmlDocument();
        xml.Load(Mods+module+"/manifest.xml");
        foreach(XmlElement entry in xml.SelectNodes("//TooltipCatalog")) {
            string file=Mods+module+"/Tooltips/"+entry.GetAttribute("Asset")+".xml";
            if(!AssetDatabase.LoadAssetAtPath<TextAsset>(file)) throw new InvalidOperationException("Missing catalog "+file);
            Add(module,entry.GetAttribute("AssetBundle"),file);
        }
        foreach(XmlElement s in xml.SelectNodes("//Shader")) {
            var shader=s.GetAttribute("Name");
            var asset=s.GetAttribute("Asset");
            var bundle=s.GetAttribute("AssetBundle");
            if(!sourceObjects.Add(asset)) throw new InvalidOperationException("Reused ME asset: "+asset);
            var mat="m_"+asset.Substring(2);
            switch(shader) {
                case "tom/ReflectionProbeControl":
                case "tom/SHVolumeControl":
                case "tom/RectAreaLight": mat="m_"+asset;break;
                case "tom/PlanarReflectionControl": mat="m_PlanarReflectionControl";break;
                case "tom/ScreenReflectionControl": mat="m_ScreenReflectionControl";break;
            }
            var go=Create(asset,module==Lighting?10:0,false);
            try {
                Assign(go,MakeMaterial(mat,shader));
                Save(module,bundle,go);
                Add(module,bundle,AssetDatabase.GetAssetPath(Get(shader)));
            } finally { Object.DestroyImmediate(go); }
        }
    }

    static Mesh Carrier()
    {
        const string path=Generated+"ProbeControlCarrier.asset";
        var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if(!mesh) {
            mesh=new Mesh();
            mesh.name="ProbeControlCarrier";
            mesh.vertices=new[]{Vector3.zero,new Vector3(.01f,0,0),new Vector3(0,.01f,0)};
            mesh.triangles=new[]{0,1,2};mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh,path);
        }
        return mesh;
    }

    static void ConfigureProbe(GameObject go, bool sh)
    {
        var mat=MakeMaterial("m_"+go.name,sh?"tom/SHVolumeControl":"tom/ReflectionProbeControl");
        var renderer=Assign(go,mat);
        renderer.enabled=false;
        go.GetComponent<MeshFilter>().sharedMesh=Carrier();
        if(sh) {
            var volume=go.AddComponent<TomSHProbeVolume>();
            volume.gridResolution=new ProbeGrid((int)mat.GetFloat("_SHGridX"),(int)mat.GetFloat("_SHGridY"),(int)mat.GetFloat("_SHGridZ"));
        } else {
            var controller=go.AddComponent<TomReflectionProbeController>();
            controller.resolution=256<<(int)mat.GetFloat("_ProbeQuality");
            controller.probe=go.GetComponent<ReflectionProbe>();
            controller.probe.enabled=false;
            controller.ApplySettings();
        }
        var control=go.AddComponent<TomProbeControl>();
        control.controlRenderer=renderer;
        control.captureBackgroundShader=Get("Hidden/Tom/ProbeBackground");
    }

    static void Item(string module,string bundle,string name,int slot)
    {
        if(sourceObjects.Contains(name)||!studioObjects.Add(name)) throw new InvalidOperationException("ME/Studio asset collision: "+name);
        bool rect=module==Bsdf;
        var go=Create(name,rect || slot>5?10:0,rect);
        try {
            if(rect) {
                Assign(go,MakeMaterial("m_RectAreaLight","tom/RectAreaLight"));
                go.AddComponent<TomRectAreaLightControl>();
            }
            else if(slot>=1 && slot<=5) ConfigureProbe(go,slot>3);
            else if(slot==6) {
                Assign(go,MakeMaterial("m_PlanarReflectionControl","tom/PlanarReflectionControl"));
                var child=Create("Rain selector",10,false);
                child.transform.SetParent(go.transform,false);
                Assign(child,MakeMaterial("All Rain","Hidden/TomPlanar/RainSelector"));
            }
            else if(slot==7) {
                Assign(go,MakeMaterial("m_ScreenReflectionControl","tom/ScreenReflectionControl"));
                Add(module,bundle,AssetDatabase.GetAssetPath(Get("Hidden/TomRender/ScreenReflectionDepth")));
                Add(module,bundle,Mods+module+"/Shaders/TomReflectionTrace.compute");
            }
            else throw new InvalidOperationException("Unsupported item "+slot);
            var item=go.AddComponent<Studio.ItemComponent>();
            item.rendNormal=go.GetComponentsInChildren<Renderer>(true);
            item.rendAlpha=new Renderer[0];item.rendGlass=new Renderer[0];
            item.VerifyInfo();
            foreach(var info in item.info){info.useColor=false;info.usePattern=false;}
            Save(module,bundle,go);
        } finally { Object.DestroyImmediate(go); }
    }

    public static void Run()
    {
        if (!Environment.GetCommandLineArgs().Contains("-batchmode") || !File.Exists("Inputs/KKS-defaults.json"))
            throw new InvalidOperationException("Not a KK authoring workspace");
        KKBuildSettings.Configure();
        if(!AssetDatabase.IsValidFolder("Assets/Generated")) AssetDatabase.CreateFolder("Assets","Generated");
        string[] modules={Lighting,TomX,Bsdf};
        foreach(string path in Directory.GetFiles(Mods,"*.shader",SearchOption.AllDirectories)) {
            var sh=AssetDatabase.LoadAssetAtPath<Shader>(path.Replace('\\','/'));
            if(!sh)throw new InvalidOperationException("Failed import "+path);
            shaders.Add(sh.name,sh);
        }
        defaults=JsonUtility.FromJson<Defaults>(File.ReadAllText("Inputs/KKS-defaults.json")).definitions.ToDictionary(d=>d.name);
        foreach(var mod in modules) Sources(mod);
        foreach(var mod in new[]{Lighting,Bsdf}) {
            var xml=new XmlDocument();
            xml.Load("Inputs/"+mod+"-items.xml");
            foreach(XmlElement row in xml.SelectNodes("/items/item"))
                Item(mod,row.GetAttribute("bundle"),row.GetAttribute("asset"),int.Parse(row.GetAttribute("id")));
        }
        if(sourceObjects.Count!=29 || studioObjects.Count!=8 || groups.Count!=7 || materials.Count!=defaults.Count)
            throw new InvalidOperationException("Unexpected source/item/bundle/material counts: "+sourceObjects.Count+"/"+studioObjects.Count+"/"+groups.Count+"/"+materials.Count+"/"+defaults.Count);
        for(int i=0;i<TomKK56PhysicalTables.Names.Length;i++) {
            var table=TomKK56PhysicalTables.Read("Inputs/LUT",i);
            string path=Generated+table.name+".asset";
            AssetDatabase.CreateAsset(table,path);
            Add(Bsdf,TomPhysicalTables.Bundle,path);
        }
        AssetDatabase.SaveAssets();
        foreach(var group in groups.OrderBy(a=>moduleFor[a.Key]==Bsdf?1:0).ThenBy(a=>a.Key)) {
            string dir="Out/Content/"+moduleFor[group.Key];
            Directory.CreateDirectory(dir);
            var build=new AssetBundleBuild {assetBundleName=group.Key,assetNames=group.Value.OrderBy(x=>x).ToArray()};
            // Explicitly isolated to avoid cross-zipmod dependencies on shared ME control materials.
            var manifest=BuildPipeline.BuildAssetBundles(dir,new[]{build},
                BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.DeterministicAssetBundle|
                // Re-serialize the container after interrupted builds, retaining Library/ShaderCache.
                BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.StandaloneWindows64);
            if (!manifest || manifest.GetAllAssetBundles().Length!=1 || manifest.GetAllDependencies(group.Key).Length!=0)
                throw new InvalidOperationException("Missing bundle or unexpected dependency: "+group.Key);
            Debug.Log("[KK56 content] "+group.Key+" entries="+group.Value.Count);
        }
        Debug.Log("[KK56 content] PASS sources="+sourceObjects.Count+" items="+studioObjects.Count+" materials="+materials.Count);
    }
}
