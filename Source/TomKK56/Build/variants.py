"""Unity 5.6 standalone D3D11 bundle checks. Check the cross product, not a union of flags."""
from itertools import product
from struct import unpack_from
from functools import lru_cache

from identity import check, digest

STAGES = {"progFragment": 0, "progVertex": 1, "progGeometry": 2, "progHull": 3, "progDomain": 4}
FOG = ("", "FOG_LINEAR", "FOG_EXP", "FOG_EXP2")
ADD = ("POINT", "DIRECTIONAL", "SPOT", "POINT_COOKIE", "DIRECTIONAL_COOKIE", "SHADOWS_DEPTH SPOT",
       "SHADOWS_DEPTH SHADOWS_SOFT SPOT", "DIRECTIONAL SHADOWS_SCREEN", "DIRECTIONAL_COOKIE SHADOWS_SCREEN",
       "POINT SHADOWS_CUBE", "POINT SHADOWS_CUBE SHADOWS_SOFT", "POINT_COOKIE SHADOWS_CUBE",
       "POINT_COOKIE SHADOWS_CUBE SHADOWS_SOFT")
SPECS = (("", "UNITY_SPECCUBE_BOX_PROJECTION"), ("", "UNITY_SPECCUBE_BLENDING"))
BASE = ("FORWARDBASE", "FORWARDADD")
SHADOW = ("SHADOWCASTER",)
COVERAGE = ("DEPTH_PREPASS", "OUTLINE", "FORWARD", "FORWARDADD") + SHADOW
PASSES = {
    "BSDF": BASE + SHADOW + ("TOMSCREENRECEIVER", "TOMSCREENRESOLVE"),
    "BSDFCutout": BASE + SHADOW + ("TOMSCREENRECEIVER", "TOMSCREENRESOLVE"),
    "BSDFAlpha": ("ALPHADEPTH",) + BASE + SHADOW,
    "BSDFAlphaBackFront": ("ALPHADEPTH", "FORWARDBASEBACK", "FORWARDADDBACK", "FORWARDBASEFRONT", "FORWARDADDFRONT") + SHADOW,
    "BSDFGlass": ("GLASSTRANSMISSION",) + BASE,
    "MainOpaqueX": COVERAGE[1:], "SkinX": COVERAGE[1:], "MainAlphaX": COVERAGE, "MainAlphaX2Pass": COVERAGE,
    "MainAlphaXBackFront": ("FORWARD_BACK", "FORWARDADD_BACK") + COVERAGE[1:],
    "HairX": ("OUTLINE_BODY", "FORWARD_BODY", "FORWARDADD_BODY", "OUTLINE_FRONT",
              "FORWARD_FRONT", "FORWARDADD_FRONT") + SHADOW,
    "EyeX": ("STENCILMASK", "FORWARD", "FORWARDADD"),
    "EyeWX": ("STENCILMASK", "FORWARD", "FORWARDADD"),
    "LiquidX": ("FORWARD", "FORWARDADD"), "EyeCorneaX": ("GLINT",), "EyeLayerX": ("LAYER",)
}


@lru_cache(maxsize=None)
def expected(material, passname, vertex):
    dims = []
    if passname.startswith("FORWARDADD"):
        dims = [ADD, FOG]
    elif passname.startswith("FORWARD"):
        dims = [("DIRECTIONAL",), ("", "SHADOWS_SCREEN"), FOG, *SPECS]
        if passname.startswith("FORWARDBASE"):
            dims += [("", "_TOM_ENV_CONTROLS"), ("", "TOM_BSDF_AREA_REALTIME", "TOM_BSDF_AREA_REFERENCE")]
            if material in ("BSDF", "BSDFCutout"):
                dims.append(("", "TOM_BSDF_PLANAR_REFLECTION"))
        if vertex:
            dims.append(("", "VERTEXLIGHT_ON"))
    elif passname.startswith("OUTLINE"):
        dims = [FOG]
    elif passname == "SHADOWCASTER":
        dims = [("SHADOWS_DEPTH", "SHADOWS_CUBE")]
    elif passname == "TOMSCREENRESOLVE":
        dims = [FOG, *SPECS]
    return {frozenset(" ".join(c).split()) for c in product(*dims)}


def read_code(data, index, count):
    check(0 <= index < count, "Bad shader blob index")
    start, size = unpack_from("<II", data, 4 + 8 * index)
    end = start + size
    check(4 + count * 8 <= start < end <= len(data), "Bad shader subprogram range")
    dx = data.find(b"DXBC", start, end)
    check(start < dx <= end - 32, "D3D11 binary missing")
    length, chunks = unpack_from("<II", data, dx + 24)
    check(dx + length <= end and length >= 32 + 4 * chunks, "Bad DXBC container")
    stage = None
    for n in range(chunks):
        pos = dx + unpack_from("<I", data, dx + 32 + 4*n)[0]
        tag, size = unpack_from("<4sI", data, pos)
        check(pos + 8 + size <= dx + length, "Bad DXBC section")
        if tag in (b"SHDR", b"SHEX"):
            version, words = unpack_from("<II", data, pos+8)
            check(words > 2 and 4 * words == size, "Truncated shader code")
            stage = version >> 16
    check(stage is not None, "No executable shader section")
    return stage, digest(data[dx:dx+length])


def audit_variants(parsed, verify_fog=True):
    import lz4.block
    name = parsed["m_ParsedForm"]["m_Name"]
    check(parsed["platforms"] == [4] and parsed["offsets"] == [0], "Expected one D3D11 blob: "+name)
    raw = lz4.block.decompress(bytes(parsed["compressedBlob"]), uncompressed_size=parsed["decompressedLengths"][0])
    count, = unpack_from("<I", raw)
    check(0 < count <= (len(raw)-4)//8, "Invalid subprogram count: "+name)
    blobs = [read_code(raw, i, count) for i in range(count)]
    material = name.removeprefix("tom/").removesuffix("Tess")
    matrix = verify_fog and material in PASSES
    passes, used, stamps = [], set(), []
    sibling_groups = 0
    for sub in parsed["m_ParsedForm"]["m_SubShaders"]:
        for p in sub["m_Passes"]:
            label = p["m_State"]["m_Name"].upper()
            passes.append(label)
            ids = {v:k for k,v in p["m_NameIndices"]}
            for key, kind in STAGES.items():
                records = p[key]["m_SubPrograms"]
                if matrix and key != "progGeometry" and (kind < 2 or name.endswith("Tess")):
                    actual = {frozenset(ids[i] for i in r["m_KeywordIndices"]) for r in records}
                    needed = expected(material, label, key == "progVertex")
                    if len(records) != len(needed) or actual != needed:
                        def examples(values):
                            return sorted(" ".join(sorted(v)) or "<none>" for v in values)[:4]
                        raise ValueError(f"{name} {label} {key}: {len(records)}/{len(needed)} "
                                         f"missing {examples(needed-actual)}, extra {examples(actual-needed)}")
                peers = {}
                for r in records:
                    index = r["m_BlobIndex"]
                    check(index < count and blobs[index][0] == kind, f"{name} {label} {key} wrong stage {index}")
                    used.add(index)
                    keywords = sorted(ids[i] for i in r["m_KeywordIndices"])
                    words = " ".join(keywords)
                    stamps.append("|".join((label, key, words, blobs[index][1])))
                    # On this 5.6/D3D11 target both probe macros are platform
                    # defines. All four aliases must carry identical DXBC.
                    if matrix:
                        sig = tuple(k for k in keywords if not k.startswith("UNITY_SPECCUBE_"))
                        peers.setdefault(sig, []).append(blobs[index][1])
                for sig, digests in peers.items():
                    if len(digests) > 1:
                        check(len(digests) == 4 and len(set(digests)) == 1,
                              f"{name} {label} {key} {' '.join(sig)}: inconsistent probe aliases {digests}")
                        sibling_groups += 1
    if matrix:
        check(tuple(passes) == PASSES[material], f"{name} missing/reordered passes {passes}")
    check(len(used) == count, name+" contains unreferenced programs")
    return dict(records=len(stamps), blobs=count, distinct=len(set(blobs)), matrix=matrix, siblingGroups=sibling_groups,
                digest=digest("\n".join(sorted(stamps)).encode("utf8")))


def warm_requests():
    # The back/front pair share one ShaderVariantCollection pass type. The
    # final audit checks both independently as well as vertex/hull/domain.
    for material in ("BSDFTess","BSDFCutoutTess","BSDF","BSDFCutout","BSDFAlpha","BSDFAlphaBackFront","BSDFGlass"):
        for kind in ("ForwardBase","ForwardAdd"):
            keys=expected(material.removesuffix("Tess"),kind.upper(),False)
            for variant in sorted(" ".join(sorted(k)) for k in keys):
                yield "\t".join(("tom/"+material,kind,variant))


if __name__=="__main__":
    for request in warm_requests():
        print(request)
