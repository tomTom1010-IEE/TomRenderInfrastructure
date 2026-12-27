using System.Collections;
using System.Linq;
using TomShadersX;
using TomRenderInfrastructure;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TomKKCheck
{
    void CheckEyeAndSkin(Renderer eye,Renderer front) {
        var originalEye=eye.sharedMaterial;
        var originalFront=front.sharedMaterial;
        var layer=new Material(palette["tom/EyeLayerX"]);
        var shell=new Material(palette["tom/EyeCorneaX"]);
        var skin=new Material(palette["tom/SkinX"]);
        var key=new GameObject("Face key").AddComponent<Light>();
        var mask=Bands((x,y)=>x<.5f?Color.white:Color.black);
        var cache=new TomSkinMaskCache();
        try {
            eye.sharedMaterial=layer;
            front.sharedMaterial=shell;
            layer.SetColor("_BaseColor",Color.red);
            shell.SetFloat("_CullOption",2);
            shell.SetColor("_GlintColor",Color.green);
            shell.SetFloat("_GlintX",0);shell.SetFloat("_GlintY",0);
            shell.SetFloat("_GlintStrength",0);
            var iris=Draw("X3-iris");
            shell.SetFloat("_GlintStrength",.5f);
            var cornea=Draw("X4-cornea");
            int p=H/2*W+W/2;
            Expect(iris[p].r>.9f && iris[p].g<.01f && cornea[p].g>.45f && cornea[p].r==iris[p].r,
                "EyeLayerX + EyeCorneaX "+iris[p].ToString("F4")+" -> "+cornea[p].ToString("F4"));
            eye.enabled=false;
            front.sharedMaterial=skin;
            key.type=LightType.Directional;
            key.transform.rotation=Quaternion.Euler(15,30,0);
            skin.SetFloat("_LiquidCoverageMode",1);skin.SetFloat("_SkinLiquidMaterial",1);
            skin.SetVector("_LiquidTiling",new Vector4(0,0,1,1));
            skin.SetFloat("_LiquidDebugView",6);skin.SetFloat("_UseFaceSDF",1);
            skin.SetFloat("_UseRamp",1);skin.SetFloat("_FaceSDFStrength",1);
            skin.SetTexture("_LiquidCoverageMap",mask);skin.SetTexture("_FaceSDFMask",mask);
            skin.SetTextureOffset("_FaceSDFMask",new Vector2(.5f,0));
            cache.UpdateMaterial(skin);
            var liquid=Draw("X5-liquid");
            skin.SetFloat("_LiquidDebugView",0);skin.SetFloat("_FaceSDFDebugView",1);
            var face=Draw("X6-sdf");
            int a=p-42,b=p+42;
            Expect(liquid[a].r>.95f && liquid[b].r<.05f && face[a].r<.05f && face[b].r>.95f,
                "SkinX independent UV liquid="+liquid[a].r+","+liquid[b].r+" face="+face[a].r+","+face[b].r);
            skin.SetTextureOffset("_FaceSDFMask",Vector2.zero);
            cache.UpdateMaterial(skin);
            CheckDifference("SkinX matched UV",liquid,Draw(null),true);
        }finally{
            cache.Dispose();
            eye.enabled=true;eye.sharedMaterial=originalEye;front.sharedMaterial=originalFront;
            Destroy(mask);Destroy(skin);Destroy(shell);Destroy(layer);Destroy(key.gameObject);
        }
    }

    Renderer Sheet(string shader,Vector3 position,Vector3 scale,Color emission) {
        var obj=GameObject.CreatePrimitive(PrimitiveType.Quad);
        obj.layer=24;obj.transform.position=position;obj.transform.localScale=scale;
        var r=obj.GetComponent<Renderer>();
        var m=new Material(palette[shader]);
        m.SetColor("_BaseColor",Color.black);
        m.SetTexture("_EmissionMask",Texture2D.whiteTexture);
        m.SetFloat("_EmissionIntensity",1);m.SetColor("_EmissionColor",emission);
        m.SetFloat("_DebugView",6);
        r.sharedMaterial=m;
        return r;
    }

    IEnumerator Character() {
        var eye=Sheet("tom/EyeX",Vector3.zero,new Vector3(1.4f,.82f,1),Color.cyan);
        var hair=Sheet("tom/HairX",Vector3.back*.18f,new Vector3(2.1f,1.2f,1),Color.red);
        cam=new GameObject("KK Hair and eye witness").AddComponent<Camera>();
        cam.enabled=false;cam.allowMSAA=false;cam.allowHDR=true;
        cam.transform.position=Vector3.back*3;
        cam.orthographic=true;cam.orthographicSize=1;
        cam.renderingPath=RenderingPath.Forward;cam.cullingMask=1<<24;
        cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
        cam.targetTexture=new RenderTexture(W,H,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
        cam.targetTexture.Create();cam.aspect=(float)W/H;
        var field=cam.gameObject.AddComponent<TomHairFeatherCamera>();
        field.sources=new[]{new TomHairFeatherCamera.Source{renderer=eye}};
        field.receivers=new[]{hair};field.fieldShader=Unity56.Helper("HiddenHairFeather");
        var head=hair.sharedMaterial;
        head.SetFloat("_HairFrontOpacity",.25f);
        head.SetFloat("_HairFeatherWidth",12);
        head.SetFloat("_HairFrontMode",1);
        yield return null;
        var hard=Draw("X1-hard");
        head.SetFloat("_HairFrontMode",2);
        var soft=Draw("X2-soft");
        int count=Changes(hard,soft);
        var mask=field.MaskTexture;
        int coverage=mask?Pixels(mask).Count(c=>c.r>.5f):0;
        float ratio=mask?(float)coverage/(mask.width*mask.height):0;
        Expect(field.Active && field.SourceDraws==1 && field.FilterPasses>0 && ratio>.14f && ratio<.18f && count>0,
            "HairX Feather status="+field.Status+" stencil="+coverage+" pixelDelta="+count+" passes="+field.FilterPasses);
        CheckDifference("Feather AA",soft,Draw(null),true);
        head.SetFloat("_HairFrontMode",1);
        CheckDifference("Feather reset",hard,Draw(null),true);
        Expect(!field.Active && Shader.GetGlobalVector("_TomHairFeatherParams")==Vector4.zero,"Feather released");
        field.enabled=false;
        CheckEyeAndSkin(eye,hair);
        CheckFamilySheets(hair,eye);
        var target=cam.targetTexture;cam.targetTexture=null;target.Release();Destroy(target);
        Destroy(cam.gameObject);cam=null;
        Destroy(eye.sharedMaterial);Destroy(eye.gameObject);Destroy(head);
        var skin=new Material(palette["tom/SkinX"]);
        skin.SetFloat("_UseFaceSDF",1);skin.SetFloat("_FaceSDFDirectionSource",1);
        hair.sharedMaterial=skin;
        var block=new MaterialPropertyBlock();
        block.SetFloat("_IndependentControl",.75f);hair.SetPropertyBlock(block);
        var tracker=hair.gameObject.AddComponent<TomSkinSDFHead>();
        var frame=new GameObject("cf_J_Head");
        frame.transform.rotation=Quaternion.Euler(10,33,19);
        tracker.head=frame.transform;tracker.ApplyFrame();
        hair.GetPropertyBlock(block);
        Expect(block.GetFloat("_TomFaceSDFHeadValid")==1 &&
            Vector3.Distance(block.GetMatrix("_TomFaceSDFHeadToWorld").MultiplyVector(Vector3.forward),frame.transform.forward)<.0001f,"SkinX tracked head");
        tracker.enabled=false;hair.GetPropertyBlock(block);
        Expect(block.GetFloat("_TomFaceSDFHeadValid")==0 && block.GetFloat("_IndependentControl")==.75f,"SkinX block restored");
        var tess=new Material(palette["tom/SkinXTess"]);
        tess.SetFloat("_TessellationBoundsPadding",.08f);
        hair.sharedMaterial=tess;
        var original=hair.bounds.size;
        var bounds=hair.gameObject.AddComponent<TomTessellationBounds>();
        bounds.ApplyBounds();
        var expanded=hair.bounds.size;
        bounds.RestoreBounds();
        Expect(expanded.z>original.z && hair.bounds.size==original,"Tess bounds "+original+" -> "+expanded+" -> "+hair.bounds.size);
        Destroy(tess);Destroy(skin);Destroy(frame);Destroy(hair.gameObject);
        yield return null;
    }
}
