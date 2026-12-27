"""Read actual 5.6 bundle metadata; never count assets just from the source tree."""
import argparse
import json
from pathlib import Path
import sys
import struct
import xml.etree.ElementTree as ET
from identity import BASE, MODS, check, compare, digest
from variants import audit_variants

ME_IDS = {"a_PlanarReflectionSurface":"m_PlanarReflectionControl",
          "a_ScreenReflectionSettings":"m_ScreenReflectionControl", "a_RectAreaLight":"m_RectAreaLight"}
NEUTRALS = {"LiquidNeutralNormal":"ff80ff80", "SkinNeutralControl":"ffff00ff", "SkinNeutralDetail":"ff0000ff",
            "SkinTransparentOverlay":"00000000", "DisplacementNeutral":struct.pack("<4f",.5,.5,.5,1).hex(),
            "HairHighlightNeutral":"0000003f0000003f0000803f0000803f"}
PHYSICAL = {"TomBSDFEnergyV1":("Energy",65,65,1), "TomBSDFAnisotropyEnergyV1":("AnisoEnergy",65,33,1089),
            "TomBSDFFilmEnergyV1":("FilmEnergy",65,17,1224),"TomBSDFRectLTCV1":("RectLTC",128,64,1)}
FOG = {"FOG_LINEAR","FOG_EXP","FOG_EXP2"}
PLANAR = {"tom/BSDF", "tom/BSDFCutout", "tom/BSDFTess", "tom/BSDFCutoutTess"}
DEFAULTS = {d["name"]:d for d in json.loads((BASE/"Inputs/KKS-defaults.json").read_text(encoding="utf8"))["definitions"]}
NEUTRAL_BY_KEY = {"_HairHighlightMap":"HairHighlightNeutral", "_Texture3":"LiquidNeutralNormal",
                  "_DisplacementMap":"DisplacementNeutral", "_DetailMask":"SkinNeutralDetail",
                  "_SkinControlMap":"SkinNeutralControl", "_overtex1":"SkinTransparentOverlay",
                  "_overtex2":"SkinTransparentOverlay", "_overtex3":"SkinTransparentOverlay"}

def check_defaults(material, objects):
    name=material["m_Name"]
    ref=DEFAULTS[name]
    check(material["m_CustomRenderQueue"]==ref["queue"], name+" render queue")
    shader=objects[material["m_Shader"]["m_PathID"]].read_typetree()["m_ParsedForm"]
    props={p["m_Name"] for p in shader["m_PropInfo"]["m_Props"]}
    summary={"floats":0,"colors":0,"textures":0,"globalTables":0,"unused":[]}
    def same(x,y):
        return struct.pack("<f",x)==struct.pack("<f",y)
    for kind,slot in (("floats","m_Floats"),("colors","m_Colors"),("textures","m_TexEnvs")):
        actual=dict(material["m_SavedProperties"][slot])
        for entry in ref[kind]:
            key=entry["key"]
            if key not in props:
                if kind=="textures" and key in {"_TomBSDFEnergyLUT","_TomBSDFAnisoEnergyLUT","_TomBSDFFilmEnergyLUT","_TomBSDFRectLTC"}:
                    summary["globalTables"]+=1
                    continue
                # Old KKS .mat files also carry orphaned Standard/toon fields.
                check(name in {"m_TomBSDF","m_TomBSDFBase","m_TomBSDFAlpha"} or
                      (name in {"m_TomMainOpaqueX","m_TomMainOpaqueXTess"} and key in {"_RimPower","_SpecularPower"}),
                      name+" lost "+key)
                summary["unused"].append(key)
                continue
            value=actual[key]
            if kind=="floats":
                ok=same(value,entry["value"])
            elif kind=="colors":
                ok=all(same(value[c],entry["value"][c]) for c in "rgba")
            else:
                ok=all(same(value["m_"+f.title()][axis],entry[f][axis])
                       for axis in "xy" for f in ("offset","scale"))
                path=value["m_Texture"]["m_PathID"]
                ok=ok and bool(path)==bool(entry["texture"])
                if path:
                    ok=ok and objects[path].read_typetree()["m_Name"]==NEUTRAL_BY_KEY[key]
            check(ok,name+" serialized default drift "+key)
            summary[kind]+=1
    return summary


def programs(tree, verify_fog):
    name = tree["m_Name"]
    counts, features, max_tex, max_samplers = {}, {}, 0, 0
    bindings = {}
    for sub in tree["m_SubShaders"]:
        for p in sub["m_Passes"]:
            passname = p["m_State"]["m_Name"].upper()
            ids = {v:k for k,v in p["m_NameIndices"]}
            for kind in ("progVertex","progFragment","progHull","progDomain","progGeometry"):
                variants = p[kind]["m_SubPrograms"]
                if not variants:
                    continue
                counts[kind] = counts.get(kind,0)+len(variants)
                for pg in variants:
                    bound = pg["m_TextureParams"]
                    # 0xffff is the absence of an independent sampler.
                    samplers = {t["m_SamplerIndex"] for t in bound if 0 <= t["m_SamplerIndex"] < 0xffff}
                    max_tex = max(max_tex,len(bound))
                    max_samplers = max(max_samplers,len(samplers))
                    if kind=="progFragment":
                        keys = {ids[k] for k in pg["m_KeywordIndices"]}
                        features.setdefault(passname,set()).update(keys)
                        textures = {ids[t["m_NameIndex"]] for t in bound}
                        bindings.setdefault(passname,set()).update(textures)
                        # 5.6 may report a valid variant but compile the additive
                        # branch if UNITY_PASS_FORWARDBASE was not set explicitly.
                        if name.startswith("tom/BSDF") and passname.startswith("FORWARDBASE"):
                            required_inputs = {"unity_SpecCube0", "_TomBSDFEnergyLUT"}
                            if name != "tom/BSDFGlass":
                                required_inputs.add("_TomSHVolumeTex")
                            elif "_TOM_ENV_CONTROLS" in keys:
                                check(any(ids[t["m_NameIndex"]]=="_TomEnvSky" and 0 <= t["m_SamplerIndex"] < 0xffff for t in bound),
                                      f"{name} {passname} {sorted(keys)} unbound sky sampler")
                            if "TOM_BSDF_PLANAR_REFLECTION" in keys:
                                required_inputs.update({"_TomPlanarColor", "_TomPlanarDepth", "_PlanarReflectionMask"})
                            if "_TOM_ENV_CONTROLS" in keys:
                                required_inputs.add("_TomEnvSky")
                            # Reference integrates 128 samples directly; only the
                            # realtime approximation performs an LTC texture lookup.
                            if "TOM_BSDF_AREA_REALTIME" in keys:
                                required_inputs.add("_TomBSDFRectLTC")
                            missing = required_inputs - textures
                            check(not missing, f"{name} {passname} {sorted(keys)} unbound {sorted(missing)}")
                            # A 5.6 IPC timeout can return the previous keyword's program on the next
                            # request. An unexpected lookup matters as much as a missing one.
                            for flag, tex in (("TOM_BSDF_AREA_REALTIME","_TomBSDFRectLTC"),
                                              ("SHADOWS_SCREEN","_ShadowMapTexture"),
                                              ("TOM_BSDF_PLANAR_REFLECTION","_TomPlanarColor"),
                                              ("_TOM_ENV_CONTROLS","_TomEnvSky")):
                                check((flag in keys) == (tex in textures), f"{name} {passname} {sorted(keys)} unexpected {tex}")
    check(counts.get("progFragment") and counts.get("progVertex"), name+" has no executable programs")
    check(max_tex <= 32 and max_samplers <= 16, name+" binding limit exceeded")
    if name in PLANAR:
        check({"TOMSCREENRECEIVER","TOMSCREENRESOLVE","SHADOWCASTER"} <= features.keys(), name+" passes lost")
        check({"_TomSSRSourceDepth","_PlanarReflectionMask"} <= bindings["TOMSCREENRECEIVER"],name+" SSR inputs lost")
        check({"_TomSSRBaseHit","_TomSSRCoatHit","_TomSSRSky","_TomPlanarColor"} <= bindings["TOMSCREENRESOLVE"],name+" SSR resolve lost")
        required={"_TOM_ENV_CONTROLS","TOM_BSDF_PLANAR_REFLECTION","TOM_BSDF_AREA_REALTIME",
                  "TOM_BSDF_AREA_REFERENCE","UNITY_SPECCUBE_BLENDING","UNITY_SPECCUBE_BOX_PROJECTION"}
        if verify_fog:
            required.update(FOG)
        check(required<=features["FORWARDBASE"],name+" missing "+str(required-features["FORWARDBASE"]))
    if name.endswith("Tess"):
        check(counts.get("progHull") and counts.get("progDomain"), name+" tessellation lost")
    return dict(name=name, programs=counts, maxTextures=max_tex, maxSamplers=max_samplers,
                inputs={k:sorted(v) for k,v in bindings.items()},
                passes={k:sorted(v) for k,v in features.items()})


def inspect(path, sid, mod, verify_fog):
    import UnityPy
    env = UnityPy.load(str(path))
    exports = {Path(key).stem.lower():v.path_id for key,v in env.container.items() if key.endswith(".prefab")}
    objects = {o.path_id:o for o in env.objects}
    shaders,matnames,mono,stats = {},{},[],[]
    manifest = ET.parse(MODS/mod/"manifest.xml")
    for catalog in manifest.findall(".//TooltipCatalog"):
        if catalog.get("AssetBundle") != sid:
            continue
        name = catalog.attrib["Asset"]
        entries = [v for k,v in env.container.items() if Path(k).name == name+".xml"]
        check(len(entries)==1, "Tooltip export missing: "+name)
        entry = objects[entries[0].path_id].read_typetree()
        text = entry["m_Script"]
        if isinstance(text,bytes):
            text = text.decode("utf-8-sig")
        source = (MODS/mod/"Tooltips"/(name+".xml")).read_text(encoding="utf-8-sig")
        check(entry["m_Name"] == name and text.lstrip("\ufeff").replace("\r\n","\n")==source, "Tooltip asset drift: "+name)
    declarations = {s.attrib["Name"]:s for s in manifest.findall(".//Shader") if s.attrib["AssetBundle"]==sid}
    itemrows = [i for i in SCHEMA[mod]["items"] if i["Bundle Path"]==sid]
    expected = {v.get("Asset").lower() for v in declarations.values()} | {r["File Name"].lower() for r in itemrows}
    check(expected==exports.keys(), "Wrong exports "+sid+": "+str(expected^exports.keys()))
    found_tables = set()
    defaults = {}
    neutral = set()
    for oid,obj in objects.items():
        typ = obj.type.name
        if typ=="AssetBundle":
            tree=obj.read_typetree()
            check(tree["m_AssetBundleName"]==sid and not tree["m_Dependencies"], "Bundle name or dependency: "+sid)
        elif typ=="MonoScript":
            script = obj.read_typetree()
            mono.append(script["m_AssemblyName"]+":"+script["m_Namespace"]+"."+script["m_ClassName"])
        elif typ=="Material":
            mat=obj.read_typetree()
            matnames[oid]=(mat["m_Name"],mat["m_Shader"]["m_PathID"])
            defaults[mat["m_Name"]]=check_defaults(mat,objects)
        elif typ=="Shader":
            parsed=obj.read_typetree()
            tree=parsed["m_ParsedForm"]
            name=tree["m_Name"]
            shaders[oid]=name
            if name in declarations:
                props={f["m_Name"] for f in tree["m_PropInfo"]["m_Props"]}
                missing={"_"+p.attrib["Name"] for p in declarations[name]}-props
                check(not missing, name+" absent fields "+str(missing))
                code = audit_variants(parsed,verify_fog)
                stats.append(dict(programs(tree, verify_fog), dxbc=code))
            del parsed
        elif typ in ("Texture2D","Texture3D"):
            texture=obj.read_typetree()
            name=texture["m_Name"]
            if name in NEUTRALS:
                check(bytes(texture["image data"]).hex()==NEUTRALS[name],"Incorrect TomX neutral: "+name)
                neutral.add(name)
            if name in PHYSICAL:
                key,w,h,d=PHYSICAL[name]
                check((texture["m_Width"],texture["m_Height"],texture.get("m_Depth",1))==(w,h,d),"Invalid LUT: "+name)
                data=(BASE/"Inputs"/"LUT"/(key+".bin")).read_bytes()
                if key=="FilmEnergy":
                    output=bytearray(len(data)//2)
                    for n,rgba in enumerate(struct.iter_unpack("<4f",data)):
                        struct.pack_into("<4e",output,n*8,*rgba)
                    data=bytes(output)
                raw=bytes(texture["image data"])
                check(raw==data,"Physical lookup data mismatch %s (%d / %d bytes)"%(name,len(raw),len(data)))
                found_tables.add(name)
    if sid.endswith("/tombsdf.unity3d"):
        check(found_tables==PHYSICAL.keys(),"Physical lookup tables missing")
    if sid.endswith("/tomx.unity3d"):
        check(neutral==NEUTRALS.keys(),"TomX defaults missing")
    if sid.endswith(("/ssr.unity3d","/planar.unity3d")):
        check(mono==["Assembly-CSharp.dll:Studio.ItemComponent"],"Scene support item depends on a plugin")
    if sid.endswith("/ssr.unity3d"):
        check(any(o.type.name=="ComputeShader" and o.read_typetree()["variants"] for o in env.objects),"SSR kernel missing")
        check("Hidden/TomRender/ScreenReflectionDepth" in shaders.values(),"SSR depth missing")
    check(set(declarations)=={p["name"] for p in stats},"Compiled ME shaders missing in "+sid)

    def root(asset):
        go=objects[exports[asset.lower()]].read_typetree()
        check(go["m_Name"]==asset,"Case mismatch in "+asset)
        components=[objects[x["component"]["m_PathID"]] for x in go["m_Component"]]
        r=next(o.read_typetree() for o in components if o.type.name=="MeshRenderer")
        mat,shader=matnames[r["m_Materials"][0]["m_PathID"]]
        types=[objects[c.read().m_Script.path_id].read_typetree()["m_ClassName"] for c in components if c.type.name=="MonoBehaviour"]
        return mat,shaders[shader],types
    for key, s in declarations.items():
        _,shader,scripts=root(s.get("Asset"))
        check(shader==key and not scripts,"ME carrier mismatch: "+key)
    for row in itemrows:
        asset=row["File Name"]
        material,_,scripts=root(asset)
        check(material==ME_IDS.get(asset,"m_"+asset) and "ItemComponent" in scripts,"Studio item mismatch: "+asset)
        if asset.startswith("a_Tom"):
            required="TomReflectionProbeController" if "ReflectionProbe" in asset else "TomSHProbeVolume"
            check(required in scripts and "TomProbeControl" in scripts, "Missing probe driver "+asset)
        if asset=="a_RectAreaLight":
            check("TomRectAreaLightControl" in scripts, "Rectangle control missing")
        if asset=="a_PlanarReflectionSurface":
            check("All Rain" in [a for a,_ in matnames.values()],"Rain selector lost")
    return dict(name=sid, bytes=path.stat().st_size, sha256=digest(path.read_bytes()), me=stats, defaults=defaults,
                exports=sorted(expected), scripts=sorted(mono), tables=sorted(found_tables), neutral=sorted(neutral))


if __name__=="__main__":
    cli=argparse.ArgumentParser()
    cli.add_argument("root", type=Path)
    cli.add_argument("--library", type=Path)
    cli.add_argument("--report",type=Path, required=True)
    args=cli.parse_args()
    if args.library:
        sys.path.insert(0,str(args.library))
    SCHEMA=compare()
    results=[]
    for mod,schema in SCHEMA.items():
        bundle_keys={s["bundle"] for s in schema["shaders"].values()}|{r["Bundle Path"] for r in schema["items"]}
        for key in sorted(bundle_keys):
            results.append(inspect(args.root/mod/key,key,mod,True))
    programs_list=[x for b in results for x in b["me"]]
    siblings=sum(x["dxbc"]["siblingGroups"] for x in programs_list)
    check(siblings==2544,"Unexpected probe alias group count: "+str(siblings))
    materials={n:v for b in results for n,v in b["defaults"].items()}
    check(materials.keys()==DEFAULTS.keys(),"Incomplete KKS material set")
    totals={k:sum(v[k] for v in materials.values()) for k in ("floats","colors","textures","globalTables")}
    totals["orphanFields"]=sum(len(v["unused"]) for v in materials.values())
    check(totals==dict(floats=2122,colors=203,textures=23,globalTables=27,orphanFields=62),"Defaults mismatch "+str(totals))
    report=dict(bundles=results, programEntries=sum(sum(p["programs"].values()) for p in programs_list),
                shaders=len(programs_list),siblingGroups=siblings,maxTextures=max(x["maxTextures"] for x in programs_list),
                maxSamplers=max(x["maxSamplers"] for x in programs_list),materials=len(materials),defaults=totals)
    args.report.parent.mkdir(parents=True,exist_ok=True)
    args.report.write_text(json.dumps(report,indent=2)+"\n",encoding="utf8")
    print({k:v for k,v in report.items() if k!="bundles"})
