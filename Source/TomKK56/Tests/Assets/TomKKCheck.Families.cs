using System;
using TomRenderInfrastructure;
using TomRenderInfrastructure.Planar.KK;
using TomShadersX;
using UnityEngine;

public sealed partial class TomKKCheck
{
    // Exercise the distinct geometry and depth passes, not just SetPass().
    void CheckFamilySheets(Renderer front,Renderer eye) {
        Material original=front.sharedMaterial;
        eye.enabled=false;
        try {
            foreach(string name in new[]{"MainOpaqueX","MainOpaqueXTess","MainAlphaX","MainAlphaXTess",
                    "MainAlphaX2Pass","MainAlphaXBackFront","SkinX","SkinXTess","EyeWX","EyeX","HairX","LiquidX"}) {
                var mat=new Material(palette["tom/"+name]);
                front.sharedMaterial=mat;
                TomXDefaults.Fill(mat);
                var center=(H/2)*W+W/2;
                if(name=="LiquidX") {
                    mat.SetFloat("_LiquidCoverageMode",1);
                    mat.SetFloat("_LiquidDebugView",6);
                    mat.SetTexture("_LiquidCoverageMap",Texture2D.whiteTexture);
                    var white=Draw(null);
                    mat.SetTexture("_LiquidCoverageMap",Texture2D.blackTexture);
                    var black=Draw(null);
                    Expect(white[center].g>.95f && black[center].g<.05f && Changes(white,black)>1000,
                        "sheet LiquidX coverage="+white[center].g+","+black[center].g);
                } else {
                    mat.SetFloat("_DebugView",6);
                    mat.SetTexture("_EmissionMask",Texture2D.whiteTexture);
                    mat.SetFloat("_EmissionIntensity",1);
                    mat.SetColor("_EmissionColor",Color.green);
                    var g=Draw(null);
                    mat.SetColor("_EmissionColor",Color.red);
                    var r=Draw(null);
                    int count=Changes(g,r);
                    Expect(count>1000 && g[center].g>.9f && g[center].r<.01f && r[center].r>.9f && r[center].g<.01f,
                        "sheet "+name+" "+count+" samples g="+g[center].ToString("F3")+" r="+r[center].ToString("F3"));
                }
                Destroy(mat);
            }
            front.sharedMaterial=original;
            CheckAlphaSheets(front);
        } finally {front.sharedMaterial=original;eye.enabled=true;}
    }

    void CheckAlphaSheets(Renderer sheet) {
        var original=sheet.sharedMaterial;
        var rotation=sheet.transform.rotation;
        try {
            sheet.enabled=false;
            var empty=Draw(null);
            sheet.enabled=true;
            int center=(H/2)*W+W/2;
            foreach(string name in new[]{"BSDFAlpha","BSDFAlphaBackFront"}) {
                Material template;
                if(!palette.TryGetValue("tom/"+name,out template))continue;
                var mat=new Material(template);
                sheet.sharedMaterial=mat;
                mat.SetColor("_BaseColor",Color.black);
                mat.SetFloat("_ReflectionIntensity",0);
                mat.SetTexture("_EmissionMask",Texture2D.whiteTexture);
                mat.SetColor("_EmissionColor",Color.red);
                mat.SetFloat("_EmissionIntensity",1);
                foreach(bool back in new[]{false,true}) {
                    sheet.transform.rotation=back?rotation*Quaternion.Euler(0,180,0):rotation;
                    mat.SetFloat("_Coverage",1);
                    var full=Draw(null);
                    mat.SetFloat("_Coverage",.5f);
                    var half=Draw(null);
                    mat.SetFloat("_Coverage",0);
                    var zero=Draw(null);
                    float signal=full[center].r-empty[center].r;
                    float mid=half[center].r-empty[center].r;
                    int changed=Changes(full,empty);
                    bool visible=!back || name=="BSDFAlphaBackFront";
                    bool ok=visible?signal>.9f && Mathf.Abs(signal*.5f-mid)<.001f && changed>1000:
                        changed==0 && Changes(half,empty)==0;
                    Expect(ok && Changes(zero,empty)==0,name+(back?" back":" front")+" full="+signal+
                        " half="+mid+" pixels="+changed+" zero="+Changes(zero,empty));
                }
                Destroy(mat);
            }
        } finally {
            sheet.transform.rotation=rotation;
            sheet.sharedMaterial=original;
            sheet.enabled=true;
        }
    }

    void CheckGlassEnvironment(Color[] baseline) {
        var glass=new Material(palette["tom/BSDFGlass"]);
        glass.SetFloat("_IOR",2.4f);
        glass.SetFloat("_ReflectionIntensity",2);
        surface.sharedMaterial=glass;
        try {
            SceneDiscovery.NotifyRenderer(surface);
            var probe=Draw("36-glass-probe");
            glass.SetFloat("_ProbeWeight",0);
            ReflectionAppliedValues.Refresh(surface.gameObject);
            var sky=Draw("37-glass-sky");
            glass.SetFloat("_SkyWeight",0);
            ReflectionAppliedValues.Refresh(surface.gameObject);
            var neither=Draw("38-glass-neither");
            int green=0,blue=0;
            for(int i=0;i<W*H/3;i++) {
                var g=probe[i]-neither[i];
                var b=sky[i]-neither[i];
                if(g.g>g.b+.05f && g.g>g.r+.05f)green++;
                if(b.b>b.g+.05f && b.b>b.r+.05f)blue++;
            }
            Expect(green>1000 && blue>1000,"glass local/sky signals="+green+"/"+blue);
            glass.SetFloat("_ProbeWeight",1);
            glass.SetFloat("_SkyWeight",1);
            ReflectionAppliedValues.Refresh(surface.gameObject);
            CheckDifference("glass reset",probe,Draw(null),true);
        } finally {
            surface.sharedMaterial=road;
            SceneDiscovery.NotifyRenderer(surface);
            ReflectionAppliedValues.Refresh(surface.gameObject);
            Destroy(glass);
        }
        CheckDifference("receiver restored after glass",baseline,Draw(null),true);
    }

    void CheckOtherReceivers() {
        var empty=Pixel(0);
        try {
            foreach(string name in new[]{"BSDFCutout","BSDFTess","BSDFCutoutTess"}) {
                Material template;
                if(!palette.TryGetValue("tom/"+name,out template))continue;
                var mat=new Material(template);
                mat.SetFloat("_Roughness",.08f);
                mat.SetFloat("_Metallic",1);
                mat.SetFloat("_PlanarNormalDistortion",0);
                mat.SetFloat("_CustomSHVolumeBlend",0);
                mat.SetFloat("_SSRWeight",0);
                surface.sharedMaterial=mat;
                SceneDiscovery.NotifyRenderer(surface);
                ReflectionAppliedValues.Refresh(surface.gameObject);
                var localFrame=Draw(null);
                RequireSignal(name+" probe",localFrame,1,1000);
                mat.SetFloat("_ProbeWeight",0);
                ReflectionAppliedValues.Refresh(surface.gameObject);
                RequireSignal(name+" sky",Draw(null),2,1000);
                mat.SetFloat("_ProbeWeight",1);
                mat.SetFloat("_SSRWeight",1);
                ReflectionAppliedValues.Refresh(surface.gameObject);
                var screen=Draw(null);
                RequireSignal(name+" SSR",screen,0,80);
                mat.SetFloat("_PlanarReflectionWeight",1);
                mat.SetFloat("_SSRWeight",0);
                ReflectionAppliedValues.Refresh(surface.gameObject);
                long prior=plane.mirrorRenders;
                var mirror=Draw(null);
                RequireSignal(name+" mirror",mirror,0,80);
                Expect(plane.mirrorRenders==prior+1 && Changes(screen,mirror,H/3)>0,
                    name+" independent planar/SSR");
                if(name.Contains("Cutout")) {
                    mat.SetTexture("_AlphaMask",empty);
                    mat.SetFloat("_SSRWeight",1);
                    ReflectionAppliedValues.Refresh(surface.gameObject);
                    var clear=Draw(null);
                    surface.enabled=false;
                    var absent=Draw(null);
                    surface.enabled=true;
                    Expect(Changes(clear,mirror,H/3)>0 && Changes(clear,absent)==0,
                        name+" rejected holes changed="+Changes(clear,absent));
                }
                Destroy(mat);
            }
        } finally {
            surface.enabled=true;
            surface.sharedMaterial=road;
            SceneDiscovery.NotifyRenderer(surface);
            ReflectionAppliedValues.Refresh(surface.gameObject);
            Destroy(empty);
        }
    }
}
