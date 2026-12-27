"""Compare the scene-facing contract, not binary assets from different Unity versions."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import xml.etree.ElementTree as ET

BASE = Path(__file__).resolve().parents[1]
MODS = BASE.parents[1] / "Assets" / "Mods"
NAMES = ("TomBSDF", "TomX", "TomLightingProbes")
REFERENCE = BASE / "Inputs" / "KKS-contract.json"
STABLE = ("tom.Shaders.BSDF", "tom.Shaders.X", "tom.lightingprobes")


def check(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def xml_contract(n):
    return n.tag, dict(n.attrib), (n.text or "").strip(), [xml_contract(x) for x in n]


def definitions(root):
    xml = ET.parse(root / "manifest.xml").getroot()
    selected = xml.findall(".//Shader")
    check(len(selected) == len({s.attrib["Name"] for s in selected}), "Duplicate shader")
    check(len(selected) == len({s.attrib["Asset"].lower() for s in selected}), "ME source collision")
    items, lists = [], {}
    for table in sorted((root / "List" / "Studio").rglob("*.csv")):
        lists[table.relative_to(root).as_posix()] = digest(table.read_bytes().replace(b"\r\n", b"\n"))
        if not table.name.startswith("ItemList_"):
            continue
        with table.open(encoding="utf-8-sig", newline="") as f:
            for row in csv.DictReader(f):
                items.append({key: row[key] for key in
                              ("ID", "Group Number", "Category Number", "Name", "Bundle Path", "File Name")})
    check(len(items) == len({i["ID"] for i in items}), "Duplicate item slot")
    names = {s.attrib["Asset"].lower() for s in selected}
    check(not names.intersection(i["File Name"].lower() for i in items), "ME would destroy a Studio item")
    shaders = {}
    for s in selected:
        encoded = json.dumps(xml_contract(s), sort_keys=True, ensure_ascii=False).encode()
        shaders[s.attrib["Name"]] = dict(source=s.attrib["Asset"], bundle=s.attrib["AssetBundle"],
                                            properties=len(s), contract=digest(encoded))
    return dict(guid=xml.findtext("guid"), version=xml.findtext("version"), shaders=shaders, lists=lists, items=items)


def compare():
    ref = json.loads(REFERENCE.read_text(encoding="utf-8-sig"))
    current = {}
    for key, guid in zip(NAMES, STABLE):
        schema = definitions(MODS / key)
        check(schema["guid"] == guid, key + " GUID")
        check(ET.parse(MODS / key / "manifest.xml").findtext("game") == "Koikatu", "Wrong host for " + key)
        manifest = ET.parse(MODS / key / "manifest.xml")
        entries = manifest.findall(".//TooltipCatalog")
        check(len(entries) == 1, "Missing catalog for " + key)
        entry = entries[0]
        check(entry.get("AssetBundle") in {s["bundle"] for s in schema["shaders"].values()} |
              {i["Bundle Path"] for i in schema["items"]}, "Incorrect tooltip bundle: " + key)
        catalog = ET.parse(MODS / key / "Tooltips" / (entry.attrib["Asset"] + ".xml"))
        hints = {s.attrib["Name"]: s for s in catalog.findall("Shader")}
        check(set(hints) == set(schema["shaders"]), "Missing shader tooltips: " + key)
        for shader in manifest.findall(".//Shader"):
            name = shader.attrib["Name"]
            fields = [e.attrib["Name"] for e in hints[name].findall("Property")]
            check(len(fields) == len(set(fields)), "Duplicate tooltip: " + name)
            declared = {p.attrib["Name"] for p in shader}
            check(set(fields) <= declared, "Obsolete tooltip: " + name)
            if name.startswith("tom/"):
                check(declared == set(fields), "Missing tooltip: " + name + " " + str(declared-set(fields)))
        expected = ref[key]
        for field in ("guid", "version", "items", "lists", "shaders"):
            if expected[field] == schema[field]:
                continue
            mismatch = ""
            if isinstance(expected[field], dict):
                mismatch = ", ".join(k for k in expected[field].keys() | schema[field].keys()
                                     if expected[field].get(k) != schema[field].get(k))
            raise ValueError("KKS contract drift %s/%s %s" % (key, field, mismatch))
        current[key] = schema
        print("%s: %d shaders / %d ME fields / %d items" % (key, len(schema["shaders"]),
              sum(s["properties"] for s in schema["shaders"].values()), len(schema["items"])))
    for name, expected in ref["physical"].items():
        check(digest((BASE / "Inputs" / "LUT" / name).read_bytes()) == expected, "Physical table drift " + name)
    check(digest((BASE / "Inputs" / "KKS-defaults.json").read_bytes().replace(b"\r\n", b"\n")) == ref["defaults"], "KKS material defaults drift")
    return current


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--snapshot", nargs=3, type=Path, metavar=("KKS_BSDF", "KKS_X", "KKS_LP"),
                        help="Explicit authoring-time refresh only, never used in a KK build")
    args = parser.parse_args()
    if args.snapshot:
        source = {mod: definitions(path) for mod, path in zip(NAMES, args.snapshot)}
        for key, count, guid in zip(NAMES, (11,14,4), STABLE):
            check(source[key]["guid"] == guid and len(source[key]["shaders"]) == count, "Unexpected reference")
        source["physical"] = {p.name: digest(p.read_bytes()) for p in sorted((BASE / "Inputs/LUT").glob("*.bin"))}
        source["defaults"] = digest((BASE / "Inputs/KKS-defaults.json").read_bytes().replace(b"\r\n", b"\n"))
        REFERENCE.write_text(json.dumps(source, ensure_ascii=False, indent=2) + "\n",encoding="utf-8")
    compare()
