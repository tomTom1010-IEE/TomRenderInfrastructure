using System;
using UnityEngine;

namespace TomBSDFRuntime
{
    // ShaderImporter.defaultTextures is an authoring hint, not a player binding
    // for materials created via Material.shader in 5.6. These four values are
    // KKS non-modifiable inputs, never ME overrides or scene color grading.
    public sealed class TomPhysicalTables : IDisposable
    {
        public const string Bundle = "chara/tom/shaders/tombsdf.unity3d";
        static readonly string[] Assets = {
            "TomBSDFEnergyV1", "TomBSDFAnisotropyEnergyV1", "TomBSDFFilmEnergyV1", "TomBSDFRectLTCV1"
        };
        static readonly string[] Globals = {
            "_TomBSDFEnergyLUT", "_TomBSDFAnisoEnergyLUT", "_TomBSDFFilmEnergyLUT", "_TomBSDFRectLTC"
        };
        readonly Texture[] tables = new Texture[4];
        readonly Texture[] prior = new Texture[4];
        bool bound;
        public bool Ready { get { return bound && tables[0] && tables[1] && tables[2] && tables[3]; } }

        public void Bind(Func<string, Texture> load)
        {
            if (!Ready) {
                for (int i = 0; i < tables.Length; i++) {
                    if (!tables[i]) tables[i] = load(Assets[i]);
                    if (!tables[i]) throw new InvalidOperationException("Missing " + Assets[i]);
                }
                Check(0,65,65,1); Check(1,65,33,1089); Check(2,65,17,1224); Check(3,128,64,1);
            }
            for (int i = 0; i < Globals.Length; i++) {
                if (!bound) prior[i] = Shader.GetGlobalTexture(Globals[i]);
                Shader.SetGlobalTexture(Globals[i], tables[i]);
            }
            bound = true;
        }
        void Check(int i, int w, int h, int d)
        {
            var t = tables[i];
            var volume = t as Texture3D;
            if (t.width != w || t.height != h || (d > 1 ? !volume || volume.depth != d : !(t is Texture2D))) {
                tables[i] = null;
                throw new InvalidOperationException("Invalid dimensions: " + Assets[i]);
            }
        }
        public void Dispose()
        {
            if (bound) for (int i = 0; i < Globals.Length; i++)
                if (Shader.GetGlobalTexture(Globals[i]) == tables[i]) Shader.SetGlobalTexture(Globals[i],prior[i]);
            Array.Clear(prior,0,prior.Length);
            Array.Clear(tables,0,tables.Length);
            bound = false;
        }
    }
}
