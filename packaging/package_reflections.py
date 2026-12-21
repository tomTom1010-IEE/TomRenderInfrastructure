"""Assemble KKS 0.2.0 and the matching TomBSDF edition from reviewed inputs."""
import argparse
from hashlib import sha256
from pathlib import Path
import subprocess
from zipfile import ZipFile

from package_release import REPO, git_commit, package, sha

BASE_SHA = "6c37b6033f1d83fc9f7280e36064c6392f448b2b03a996e656a7967b947bd582"
TESTED_SHA = "507c748f518f09bf903ab71478b9493a208d082f709b50aafc78959b4dadb54c"
PROBE_SHA = "67cbf2a1f6496a49761746f0a957fd19f3105f47cc078ae845d980f3814cbc66"

PROBE = "BepInEx/plugins/TomProbe/KKS_TomProbe.dll"
CORE = "BepInEx/plugins/TomRenderInfrastructure/TomRender.Core.dll"
ENTRY = "BepInEx/plugins/TomPlanarReflections/KKS_TomPlanarReflections.dll"
RUNTIME = "BepInEx/plugins/TomPlanarReflections/TomPlanarReflections.Runtime.dll"
LIGHTS = "mods/Tom-Lighting-Probes-KKS-0.2.6.zipmod"
BSDF = "mods/TomBSDF-KKS-0.2.1.zipmod"
QUALIFIED = {
    CORE: "cccec532e9a97b2951ad99221844497242e542e214378bdbb45ba82bcefccefc",
    ENTRY: "52fec91e6ead5f9ba88b8a20f102b6d9ba7a139d6cf71ec8eb07baacb6ef6a34",
    RUNTIME: "578105c3392f69f96c02ec8212828d96372df0fcdb0d12059b6e3b22deaeb07a",
    LIGHTS: "d9b53b343cf21de348b7c266e56178901e917aed6dfa54d2c238511f5eeb1217",
    BSDF: "bde68759700cd20d084fac69cc2317d8622f545f63c4b5faf47639e53ec73564",
}


def tracked(root, *paths):
    result = subprocess.check_output(["git", "ls-files", "-z", "--", *paths], cwd=root)
    return {name: root / name for name in result.decode().split("\0") if name}


def write_set(folder, items, commit, tag):
    folder.mkdir(parents=True, exist_ok=False)
    lines = []
    for name, payload, purpose in items:
        record = package(folder / name, payload, {
            "tag": tag, "sourceCommit": commit, "purpose": purpose,
            "game": "Koikatsu Sunshine", "infrastructure": "0.2.0",
        }, forbid_helpers=tag.startswith("v0.2.1-"))
        lines.append(f"{record['sha256']}  {name}\n")
        print(record, flush=True)
    (folder / "SHA256SUMS.txt").write_bytes("".join(lines).encode("ascii"))


def main():
    args = argparse.ArgumentParser(description=__doc__)
    for option in ("base", "tested", "probe", "bsdf", "output"):
        args.add_argument("--" + option, type=Path, required=True)
    opt = args.parse_args()
    infra_commit = git_commit(REPO)
    shader_commit = git_commit(opt.bsdf)
    for path, expected in ((opt.base, BASE_SHA), (opt.tested, TESTED_SHA), (opt.probe, PROBE_SHA)):
        if sha(path) != expected:
            raise ValueError(f"Unrecognized input: {path.name}")

    with ZipFile(opt.tested) as reviewed:
        assets = {key: reviewed.read(key) for key in QUALIFIED}
    for key, data in assets.items():
        if sha256(data).hexdigest() != QUALIFIED[key]:
            raise ValueError(f"Unrecognized asset: {key}")
    # The hash-pinned 0.1.1 archive also contains a superseded item pack. Never copy mods/.
    with ZipFile(opt.base) as previous:
        base = {key: previous.read(key) for key in previous.namelist()
                if key.startswith("BepInEx/plugins/") and key not in (CORE, PROBE)}
    if len(base) != 7:
        raise ValueError("Unexpected 0.1.1 helper set")
    base.update({CORE: assets[CORE], PROBE: opt.probe, LIGHTS: assets[LIGHTS]})
    addon = {ENTRY: assets[ENTRY], RUNTIME: assets[RUNTIME]}
    guides = tracked(REPO, "LICENSE", "LICENSES", "INSTALL.md", "CHANGELOG.md",
                     "docs/Reflections-*.md", "docs/Reflection-Parameters.md",
                     "docs/Reference.html", "docs/media/rainline", "docs/Live-Regression.md",
                     "docs/Discovery-Registry.md")
    write_set(opt.output / "infrastructure", [
        ("TomRenderInfrastructure-KKS-0.2.0.zip", {**base, **guides}, "Shared base"),
        ("TomRenderInfrastructure-KKS-Reflections-0.2.0.zip", {**addon, **guides},
         "Optional planar and screen-space reflections; requires base"),
    ], infra_commit, "v0.2.0")

    shader_docs = {"LICENSE": opt.bsdf / "LICENSE",
                   "INSTALL.md": opt.bsdf / "RELEASE-NOTES-0.2.1-infra.2.md"}
    write_set(opt.output / "bsdf", [
        ("TomBSDF-KKS-0.2.1.zip", {BSDF: assets[BSDF], **shader_docs}, "Shader resources"),
        ("TomBSDF-Showcase-0.2.1.zip", {**tracked(opt.bsdf, "docs"), **shader_docs},
         "Offline viewer; open docs/index.html outside the game"),
    ], shader_commit, "v0.2.1-infra.2")


if __name__ == "__main__":
    main()
