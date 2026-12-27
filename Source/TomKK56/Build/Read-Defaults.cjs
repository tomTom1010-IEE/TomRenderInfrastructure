// Optional refresh from KKS authoring files. Not part of the offline KK build.
const path = require("path"), fs = require("fs");
const [bsdf, tomx, infra, parser] = process.argv.slice(2);
if (!infra) throw Error("Usage: node Read-Defaults.cjs <KKS BSDF mod> <KKS TomX mod> <Infrastructure root> [js-yaml path]");
const yaml = require(parser || "js-yaml");
const lighting = path.join(infra,"resources/lighting-probes/Assets");
const directories = [path.join(bsdf,"Material"), path.join(bsdf,"../../TomMEControlSources"),
    path.join(tomx,"Material"), path.join(infra,"authoring/Assets/Mods/TomLightingProbes/Material"),
    ...["PlanarS5","TomSSRControls","TomMEControlSources"].map(dir=>path.join(lighting,dir))];
function entries(groups) {
    return groups.flatMap(t => Object.entries(t)).sort(([a],[b])=>a<b?-1:a>b?1:0);
}
const definitions = [];
for (const dir of directories) for (const file of fs.readdirSync(dir).filter(x=>x.endsWith(".mat")).sort()) {
    const raw = fs.readFileSync(path.join(dir,file),"utf8");
    const {Material:m} = (yaml.safeLoad || yaml.load)(raw.replace(/^%.*$/gm,"").replace(/^--- !u!.*$/gm,"---"));
    const p = m.m_SavedProperties;
    if (definitions.some(d=>d.name===m.m_Name)) throw Error("Duplicate material "+m.m_Name);
    const textures = entries(p.m_TexEnvs).filter(([k,t])=>t.m_Texture.fileID || t.m_Offset.x || t.m_Offset.y ||
        t.m_Scale.x!==1 || t.m_Scale.y!==1).map(([key,t])=>({key,texture:t.m_Texture.guid||"",scale:t.m_Scale,offset:t.m_Offset}));
    definitions.push({name:m.m_Name,queue:m.m_CustomRenderQueue,
        floats:entries(p.m_Floats).map(([key,value])=>({key,value})),
        colors:entries(p.m_Colors).map(([key,value])=>({key,value})),textures});
}
const out = path.join(__dirname,"../Inputs/KKS-defaults.json");
fs.writeFileSync(out,JSON.stringify({definitions}).replace(/\},\{"name"/g,'},\n{"name"')+"\n");
console.log("KKS controls & source materials:",definitions.length);

