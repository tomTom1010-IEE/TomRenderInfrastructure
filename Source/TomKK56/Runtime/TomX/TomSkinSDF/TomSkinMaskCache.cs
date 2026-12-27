using System;
using System.Collections.Generic;
using TomRenderInfrastructure;
using UnityEngine;

namespace TomShadersX
{
    // Seven independent R controls in two derived textures. ME continues to
    // save the original properties and each shader lookup applies its own ST.
    public sealed class TomSkinMaskCache : IDisposable
    {
        static readonly string[][] Inputs = {
            new[] {"_MetallicMap","_RoughnessMap","_SpecularMask","_ReflectionMask"},
            new[] {"_OcclusionMap","_LiquidCoverageMap","_FaceSDFMask"}
        };
        static readonly string[] Outputs = {"_TomKKSurfaceR","_TomKKSkinR"};
        static readonly string[] Channels = {"_R","_G","_B","_A"};
        readonly List<Material> materials = new List<Material>();
        readonly Dictionary<Material,Pair> entries = new Dictionary<Material,Pair>();
        readonly List<Material> stale = new List<Material>();
        Material blit;
        int epoch;
        bool missing;
        public int Count { get { return entries.Count; } }
        sealed class Pair {
            public int seen;
            public readonly Texture[] previous = new Texture[8];
            public readonly RenderTexture[] packs = new RenderTexture[2];
        }

        public void Refresh(RendererInterest targets) {
            ++epoch;
            for (int i=0; i<targets.Count; ++i) {
                var r = targets[i];
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                r.GetSharedMaterials(materials);
                foreach (var m in materials) {
                    if (!m) continue;
                    TomXDefaults.Fill(m);
                    if (m.HasProperty(Outputs[0])) UpdateMaterial(m);
                }
            }
            materials.Clear();
            stale.Clear();
            foreach (var kv in entries) if (!kv.Key || kv.Value.seen != epoch) stale.Add(kv.Key);
            foreach (var m in stale) { Release(m,entries[m]); entries.Remove(m); }
            stale.Clear();
        }

        public void UpdateMaterial(Material m) {
            Pair pair;
            if (!entries.TryGetValue(m,out pair)) {
                pair = new Pair();
                entries.Add(m,pair);
            }
            pair.seen = epoch;
            for (int group=0; group<2; ++group) {
                string[] inputs=Inputs[group];
                int width=1,height=1;
                bool needed=false,dirty=false;
                for (int i=0;i<inputs.Length;++i) {
                    Texture t=m.GetTexture(inputs[i]);
                    if (!t || t==Texture2D.whiteTexture) t=null;
                    int slot=group*4+i;
                    if (!ReferenceEquals(t,pair.previous[slot])) { pair.previous[slot]=t; dirty=true; }
                    if (!t) continue;
                    needed=true;
                    if (t is RenderTexture || t is MovieTexture) dirty=true;
                    width=Math.Max(width,t.width);height=Math.Max(height,t.height);
                }
                var packed=pair.packs[group];
                if (!needed) {
                    if (packed) ReleaseOne(m,pair,group);
                    // A material copied by Studio may have inherited another
                    // instance's derived RT. The hidden property defaults to white.
                    if (m.GetTexture(Outputs[group]) is RenderTexture) m.SetTexture(Outputs[group],null);
                    continue;
                }
                if (!blit) {
                    var shader=Unity56.Helper("HiddenPackMasks");
                    if (!shader || !shader.isSupported) {
                        if (!missing) Debug.LogWarning("TomX: KK mask packer unavailable. Check TomRender.Core.");
                        missing=true; return;
                    }
                    blit=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                }
                if (!packed || !packed.IsCreated() || packed.width!=width || packed.height!=height) {
                    ReleaseOne(m,pair,group);
                    packed=new RenderTexture(width,height,0,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear) {
                        name=Outputs[group],hideFlags=HideFlags.HideAndDontSave,
                        wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear,useMipMap=true,autoGenerateMips=true
                    };
                    if (!packed.Create()) { Drop(packed); continue; }
                    pair.packs[group]=packed;
                    dirty=true;
                }
                if(dirty) {
                    for(int i=0;i<4;i++) {
                        var src=pair.previous[group*4+i];
                        blit.SetTexture(Channels[i],src?src:Texture2D.whiteTexture);
                    }
                    var before=RenderTexture.active;
                    try { Graphics.Blit(null,packed,blit,0); }
                    finally {
                        RenderTexture.active=before;
                        for(int i=0;i<4;i++) blit.SetTexture(Channels[i],null);
                    }
                }
                if(m.GetTexture(Outputs[group])!=packed) m.SetTexture(Outputs[group],packed);
            }
        }

        static void Drop(UnityEngine.Object obj) {
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj);
            else UnityEngine.Object.DestroyImmediate(obj);
        }
        static void ReleaseOne(Material m,Pair pair,int i) {
            var t=pair.packs[i]; if (!t) return;
            if (m && m.HasProperty(Outputs[i]) && m.GetTexture(Outputs[i])==t) m.SetTexture(Outputs[i],null);
            pair.packs[i]=null;
            t.Release(); Drop(t);
        }
        static void Release(Material m,Pair pair) {
            ReleaseOne(m,pair,0); ReleaseOne(m,pair,1);
        }
        public void Dispose() {
            foreach (var kv in entries) Release(kv.Key,kv.Value);
            entries.Clear();
            if(blit)Drop(blit);
        }
    }
}
