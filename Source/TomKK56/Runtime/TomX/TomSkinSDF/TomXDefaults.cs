using UnityEngine;

namespace TomShadersX
{
    // Same texels as KKS Material/*.asset. Shader assignment does not copy
    // the source material or the editor's defaultTextures in a 5.6 player.
    public static class TomXDefaults
    {
        static Texture2D detail, control, liquid, overlay, shift, height;

        static void Neutral(Material m, string key, ref Texture2D pixel, string name, Color color, bool precise)
        {
            if (!m.HasProperty(key) || m.GetTexture(key)) return;
            if (!pixel)
            {
                pixel = new Texture2D(1,1,precise ? TextureFormat.RGBAFloat : TextureFormat.RGBA32,false,true);
                pixel.name = name;
                pixel.hideFlags = HideFlags.HideAndDontSave;
                pixel.SetPixel(0,0,color);
                pixel.Apply(false,true);
            }
            m.SetTexture(key,pixel);
        }

        public static void Fill(Material m)
        {
            if (!m || !m.shader) return;
            switch (m.shader.name)
            {
                case "tom/HairX":
                    Neutral(m,"_HairHighlightMap",ref shift,"HairHighlightNeutral",new Color(.5f,.5f,1,1),true);
                    return;
                case "tom/SkinXTess":
                case "tom/SkinX":
                    Neutral(m,"_DetailMask",ref detail,"SkinNeutralDetail",Color.red,false);
                    Neutral(m,"_SkinControlMap",ref control,"SkinNeutralControl",new Color(1,1,0,1),false);
                    Neutral(m,"_overtex1",ref overlay,"SkinTransparentOverlay",Color.clear,false);
                    Neutral(m,"_overtex2",ref overlay,"SkinTransparentOverlay",Color.clear,false);
                    Neutral(m,"_overtex3",ref overlay,"SkinTransparentOverlay",Color.clear,false);
                    break;
                case "tom/LiquidX":
                case "tom/MainAlphaX":
                case "tom/MainAlphaXTess":
                case "tom/MainAlphaX2Pass":
                case "tom/MainAlphaXBackFront":
                case "tom/MainOpaqueX":
                case "tom/MainOpaqueXTess":
                    break;
                default:
                    return;
            }
            Neutral(m,"_Texture3",ref liquid,"LiquidNeutralNormal",new Color32(255,128,255,128),false);
            Neutral(m,"_DisplacementMap",ref height,"DisplacementNeutral",new Color(.5f,.5f,.5f,1),true);
        }
    }
}
