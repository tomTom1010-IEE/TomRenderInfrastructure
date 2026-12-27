"""Seal a complete Play Mode run against the exact modules and bundles used."""
import argparse
import json
from pathlib import Path
import re

from identity import check, digest
from pack import PLUGIN_FILES


def collect(log, images, runtime, audit, report):
    lines = log.read_text(encoding="utf-8", errors="replace").splitlines()
    prefix = "[KK56 QA] "
    qa = [s[len(prefix):].strip() for s in lines if s.startswith(prefix)]
    check((images/"complete.txt").read_text(encoding="utf-8-sig").strip()=="PASS", "Missing successful run")
    check(qa[-2:]==["result=PASS","editor end: PASS"] and "mode=all" in qa, "Requires full 5.6 bundle run")
    check(any(re.fullmatch(r"unity=5\.6\.2f1 api=Direct3D11 color=Linear",s) for s in qa), "Wrong API/host")
    check(not any(s.startswith(("FAIL ","EXCEPTION ","CLEANUP ")) for s in qa), "QA failure")
    for line in lines:
        if re.match(r"^(?:Shader error|.+Exception: |Compute shader .+ not set|Material .+ pass .+invalid|.*texture count .+ exceed)",line):
            raise ValueError(line[:350])
    for expected in ["ME=29 items=8 bundles=7", "BSDF physical tables", "SkinX pack=", "layer10 preset=0",
                     "layer10 preset=1", "SH ready=True", "AA changed=0", "probe -> sky", "sky -> off",
                     "zero plane changed=0", "no zero-weight mirror", "planar ready", "plane changed=",
                     "wrong group changed=0", "zero SSR changed=0", "SSR changed=", "trace=", "plane over SSR",
                     "SSR shot=", "mirror shot=", "restored changed=0", "depth and keyword cleanup",
                     "SSR line 180p", "SSR line 720p", "SSR line 1080p", "SSR line 2160p", "4K mirror=",
                     "live carrier defaults", "adaptive N1", "cadence N2", "cadence capture fresh",
                     "cadence fresh after capture", "cadence reset changed=0",
                     "HairX Feather status=", "Feather AA changed=0", "Feather reset changed=0", "Feather released",
                     "SkinX tracked head", "SkinX block restored", "Tess bounds", "half probe and half sky",
                     "ME acceptance reset changed=0", "local green", "sky blue", "planar red", "SSR red",
                     "alpha sorted back to front", "alpha overlaps reverse channels", "padded alpha",
                     "mirror glass with local probe", "glass local/sky signals=", "glass reset changed=0",
                     "receiver restored after glass changed=0", "rain layer=", "rain shot AA changed=0",
                     "rain shot and simulation", "layers restored changed=0", "separate roughness", "coat lobe",
                     "green mask selects SSR", "red mask selects mirror", "black mask selects probe",
                     "filtered far RGB8=0 FP16=0", "far recolor floor=0", "far reject changed=0", "SSR fills rejected taps=",
                     "SkinX user maps retained", "SkinX independent UV", "SkinX matched UV changed=0",
                     "SkinX reset to white", "SkinX release", "EyeLayerX + EyeCorneaX",
                     "SH red diffuse=", "SH removed without stomping", "SH restored changed=0",
                     "wet and dry", "anisotropic energy", "thin film", "film thickness", "surface state restored changed=0",
                     "rect lights pixels=", "rect reference pixels=", "rect quality promotion", "rect live restored changed=0",
                     "rect reference path changed=0", "rect leases released", "rect off changed=0",
                     "atlas valid entries=1 paired=0", "atlas valid entries=8 paired=4", "alpha shadow dimmed=",
                     "shadow stability changed=0", "shadow repeats=50 drift=0 hooks=0", "alpha restored changed=0",
                     "shadow resources released"]:
        check(any(s.startswith("OK "+expected) for s in qa), "Check not performed: "+expected)
    for material in ("MainOpaqueX","MainOpaqueXTess","MainAlphaX","MainAlphaXTess","MainAlphaX2Pass",
                     "MainAlphaXBackFront","SkinX","SkinXTess","EyeWX","EyeX","HairX","LiquidX"):
        check(any(s.startswith(f"OK sheet {material} ") for s in qa), "Missing TomX draw: "+material)
    for material in ("BSDFAlpha","BSDFAlphaBackFront"):
        for side in ("front","back"):
            check(any(s.startswith(f"OK {material} {side} full=") for s in qa), "Missing coverage: "+material+" "+side)
    for material in ("BSDFCutout","BSDFTess","BSDFCutoutTess"):
        for signal in ("probe", "sky", "SSR", "mirror", "independent planar/SSR"):
            check(any(s.startswith(f"OK {material} {signal}") for s in qa), "Missing receiver: "+material+" "+signal)
        if "Cutout" in material:
            check(f"OK {material} rejected holes changed=0" in qa, "Missing cutout rejection: "+material)
    bundles = {x["name"]:x["sha256"] for x in json.loads(audit.read_text(encoding="utf-8"))["bundles"]}
    loaded = {name:sha for _,name,sha in (s.split() for s in qa if s.startswith("bundle "))}
    check(len(loaded)==7 and {Path(p).name:h for p,h in bundles.items()}==loaded, "Play Mode loaded different bundles")
    files = {name+".dll":digest((runtime/(name+".dll")).read_bytes()) for name in PLUGIN_FILES}
    active = {name:sha for _,name,sha in (s.split() for s in qa if s.startswith("runtime "))}
    required = {"TomRender.Core.dll","TomBSDF.Runtime.dll","TomPlanarReflections.Runtime.dll","TomProbe.Runtime.dll"}
    check(set(active)==required and all(files[k]==v for k,v in active.items()), "Runtime check failed")
    frames = {f.name:digest(f.read_bytes()) for f in sorted(images.glob("*.png"))}
    expected = {s[3:].split()[0]+".png" for s in qa if s.startswith("OK ") and " lower RGB=" in s}
    check(len(expected)>=49 and set(frames)==expected,"Missing frames or stale output")
    proof = dict(result="PASS", environment=qa[0], scope="Unity Editor Play Mode, not a KK installation",
                 compiledOnly=sorted(set(files)-required), loadedModules=sorted(required),
                 runtime=files, bundles=bundles, frames=frames, checks=[s[3:] for s in qa if s.startswith("OK ")])
    report.parent.mkdir(parents=True,exist_ok=True)
    report.write_text(json.dumps(proof,ensure_ascii=False,indent=2)+"\n",encoding="utf8")
    print(f"PASS: {len(proof['checks'])} checks, {len(bundles)} bundles, {len(frames)} frames")


if __name__=="__main__":
    cli = argparse.ArgumentParser()
    for key in ("log","images","runtime","audit","report"):
        cli.add_argument(key,type=Path)
    collect(**vars(cli.parse_args()))
