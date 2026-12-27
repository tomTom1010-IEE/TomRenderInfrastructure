"""Package only the audited KK assets. This does not target a game directory."""
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_STORED, ZIP_DEFLATED
from argparse import ArgumentParser
import json
from identity import BASE, MODS, check, digest, compare

PLUGIN_FILES = ("TomRender.Core", "TomBSDF.Runtime", "TomProbe.Runtime", "TomPlanarReflections.Runtime",
                "KK_TomProbe", "KK_TomBSDF", "KK_TomPlanarReflections",
                "TomTessellation", "TomSkinSDF", "TomHairFeather")
BUNDLE_IDS = {"TomBSDF":"tom_shaders_bsdf", "TomLightingProbes":"tom_lightingprobes"}
DISPLAY = {"TomBSDF":"TomBSDF", "TomX":"TomShadersX", "TomLightingProbes":"Tom-Lighting-Probes"}
PACKAGES = {"TomBSDF":"TomBSDF", "TomX":"TomShadersX", "TomLightingProbes":"TomRenderInfrastructure"}


def write(z, key, data, method=ZIP_DEFLATED):
    check(key not in z.namelist() and "\\" not in key and not key.startswith("/") and ".." not in key.split("/"),key)
    info=ZipInfo(key, date_time=(2026,12,26,0,0,0))
    info.create_system=0
    info.external_attr=32
    z.writestr(info,data,compress_type=method)


def publish_part(output, name, payload):
    folder = output / name
    folder.mkdir(parents=True, exist_ok=True)
    files = dict(payload)
    root = BASE.parents[1]
    for doc in ("INSTALL.md", "INSTALL.zh-CN.md"):
        files[doc] = (BASE / doc).read_bytes()
    for notice in ("LICENSE", "LICENSES/TomBSDF-module.txt", "LICENSES/TomShadersX-MIT-Upstream.txt",
                   "LICENSES/LTC-LICENSE.txt", "LICENSES/Scope.md"):
        files[notice] = (root / notice).read_bytes()
    files["SHA256SUMS.txt"] = "".join(digest(v)+"  "+k+"\n" for k,v in sorted(files.items())).encode()
    archive = folder / (name+"-KK-Unity5.6-Beta.1.zip")
    with ZipFile(archive, "w") as z:
        for key, data in sorted(files.items()):
            write(z, key, data, ZIP_STORED if key.endswith(".zipmod") else ZIP_DEFLATED)
    with ZipFile(archive) as z:
        check(z.testzip() is None and sorted(files)==sorted(z.namelist()), "Archive structure/CRC")
        for line in z.read("SHA256SUMS.txt").decode().splitlines():
            fingerprint, key = line.split("  ", 1)
            check(digest(z.read(key))==fingerprint, "Checksum failure: "+key)
    row = digest(archive.read_bytes())+"  "+archive.name
    (folder/"SHA256SUMS.txt").write_text(row+"\n",encoding="utf-8")
    print(row)


def package(content,runtime,report,qa,output):
    schema=compare()
    meta=json.loads(report.read_text(encoding="utf-8"))
    check(meta["shaders"]==29 and len(meta["bundles"])==7, "Incomplete content audit")
    audited={entry["name"]:entry["sha256"] for entry in meta["bundles"]}
    proof=json.loads(qa.read_text(encoding="utf-8-sig"))
    check(proof["result"]=="PASS" and proof["bundles"]==audited,"QA must use the audited bundles")
    check(not any(n.lower() in ("userdata","bepinex","mods","charastudio_data","koikatu_data") for n in output.resolve().parts),
          "Refusing to deploy to a game or mods directory")
    output.mkdir(parents=True,exist_ok=True)
    parts = {mod: {} for mod in PACKAGES}
    for key in PLUGIN_FILES:
        path=runtime/(key+".dll")
        data=path.read_bytes()
        check(data[:2]==b"MZ" and proof["runtime"][path.name]==digest(data),"Runtime was rebuilt since the test: "+key)
        parts["TomLightingProbes"]["BepInEx/plugins/TomRendering/"+path.name]=data
    for mod,contract in schema.items():
        filename=DISPLAY[mod]+"-KK-"+contract["version"]+"-lab.zipmod"
        target=output/filename
        src=MODS/mod
        with ZipFile(target,"w") as z:
            write(z,"manifest.xml",(src/"manifest.xml").read_bytes())
            for rel in sorted(contract["lists"]):
                path=src/rel
                key="abdata/studio/info/"+BUNDLE_IDS[mod]+"/"+path.parent.name+"/"+path.name
                write(z,key,path.read_bytes())
            paths={s["bundle"] for s in contract["shaders"].values()}|{i["Bundle Path"] for i in contract["items"]}
            for rel in sorted(paths):
                data=(content/mod/rel).read_bytes()
                check(digest(data)==audited[rel],"Bundle changed after audit "+rel)
                write(z,"abdata/"+rel,data,ZIP_STORED)
        with ZipFile(target) as z:
            check(z.testzip() is None,filename+" CRC")
            for rel in paths:
                entry=z.getinfo("abdata/"+rel)
                check(entry.compress_type==ZIP_STORED and digest(z.read(entry))==audited[rel],"Invalid stored member")
        parts[mod]["mods/"+filename]=target.read_bytes()
    check(len({p for part in parts.values() for p in part})==len(PLUGIN_FILES)+3, "Incomplete or overlapping parts")
    for mod, name in PACKAGES.items():
        publish_part(output, name, parts[mod])


if __name__=="__main__":
    parser=ArgumentParser()
    for key in ("content","runtime","report","qa","output"):
        parser.add_argument(key,type=Path)
    a=parser.parse_args()
    package(a.content,a.runtime,a.report,a.qa,a.output)
