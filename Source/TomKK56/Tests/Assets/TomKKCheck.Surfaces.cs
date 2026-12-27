using System;
using System.Collections;
using TomBSDFRuntime;
using TomProbeRuntime;
using TomRenderInfrastructure;
using UnityEngine;

public sealed partial class TomKKCheck
{
    IEnumerator CheckSH(Color[] baseline) {
        var before=new Material(road);
        var volume=Instantiate(items["a_TomSHVolumeStandard"]);
        var renderer=volume.GetComponent<Renderer>();
        var m=new Material(renderer.sharedMaterial);renderer.sharedMaterial=m;
        var sh=volume.GetComponent<TomSHProbeVolume>();
        var block=new MaterialPropertyBlock();
        surface.GetPropertyBlock(block);block.SetFloat("_TestOwner",.625f);surface.SetPropertyBlock(block);
        try {
            foreach(var axis in new[]{"X","Y","Z"}) {
                m.SetFloat("_ProbeSize"+axis,20);
                m.SetFloat("_ProbeOffset"+axis,0);
            }
            m.SetFloat("_ProbeSkybox",0);m.SetColor("_ProbeBackground",Color.red);
            m.SetFloat("_ProbeCapturePreset",2);m.SetFloat("_ProbeMaskLow",0);m.SetFloat("_ProbeMaskHigh",0);
            road.SetFloat("_Metallic",0);
            road.SetFloat("_CustomSHVolumeBlend",1);
            SceneDiscovery.NotifyRenderer(surface);
            for(int frame=0;frame<300 && !sh.IsReady;frame++)yield return null;
            yield return null;
            surface.GetPropertyBlock(block);
            Expect(sh.IsReady && block.GetVector("_TomSHVolumeParams").x==1 && block.GetFloat("_TestOwner")==.625f,
                   "SH assignment "+block.GetVector("_TomSHVolumeParams"));
            var red=Draw("31-sh");
            road.SetFloat("_CustomSHVolumeBlend",0);
            var native=Draw("32-sh-disabled");
            int signalPixels=0,wrong=0;
            for(int i=0;i<W*H/3;++i) {
                if(red[i].r>native[i].r+.1f)signalPixels++;
                if(red[i].g!=native[i].g || red[i].b!=native[i].b)wrong++;
            }
            Expect(signalPixels>1000 && wrong==0,"SH red diffuse="+signalPixels+" otherChannels="+wrong);
        } finally {
            road.CopyPropertiesFromMaterial(before);
            volume.SetActive(false);Destroy(volume);Destroy(m);Destroy(before);
        }
        yield return null;yield return null;
        surface.GetPropertyBlock(block);
        Expect(block.GetVector("_TomSHVolumeParams").x==0 && block.GetFloat("_TestOwner")==.625f,"SH removed without stomping other overrides");
        CheckDifference("SH restored",baseline,Draw(null),true);
    }

    static Texture2D Bands(Func<float,float,Color> value) {
        const int n=64;
        var texture=new Texture2D(n,n,TextureFormat.RGBA32,false,true);
        texture.filterMode=FilterMode.Point;
        texture.wrapMode=TextureWrapMode.Clamp;
        for(int y=0;y<n;++y)
            for(int x=0;x<n;++x)texture.SetPixel(x,y,value((x+.5f)/n,(y+.5f)/n));
        texture.Apply(false);
        return texture;
    }

    void CheckSurfaceMaps(Color[] planar) {
        var before=new Material(road);
        var rough=Bands((x,y)=>x<.5f ? new Color(.08f,.5f,.5f,1) : Color.white);
        var wet=Bands((x,y)=>x<.5f ? Color.white : Color.black);
        var wave=Bands((x,y)=>new Color(.5f+.085f*Mathf.Sin(27*x),.5f+.08f*Mathf.Cos(31*y),1,1));
        try {
            road.SetFloat("_Roughness",.9f);
            road.SetFloat("_DataTextureRestore",0);
            road.SetFloat("_UseORM",0);
            road.SetTexture("_RoughnessMap",rough);
            road.SetFloat("_DebugView",3);
            var sample=Draw("23-roughness-data");
            road.SetFloat("_DebugView",0);
            var uncoated=Draw("24-uncoated");
            road.SetFloat("_CoatWeight",1);
            road.SetFloat("_CoatRoughness",.03f);
            road.SetTexture("_CoatMask",Texture2D.blackTexture);
            var zeroMask=Draw(null);
            road.SetTexture("_CoatMask",wet);
            var coated=Draw("25-coat-mask");
            road.SetFloat("_PlanarNormalDistortion",1);
            var noRipple=Draw(null);
            road.SetFloat("_CoatNormalEncoding",1);
            road.SetTexture("_CoatNormalMap",wave);
            var ripple=Draw("26-coat-normal");
            int smooth=0,dry=0,changed=0,moved=0,leaks=0;
            int branch=0,warp=0;float maxBranch=0;
            for(int i=0;i<W*H/3;i++) {
                var s=sample[i];
                if(s.r<.98f || s.b<.98f)continue;
                if(Mathf.Abs(s.g-.072f)<.004f) {
                    smooth++;
                    if(!zeroMask[i].Equals(coated[i]))changed++;
                    if(!noRipple[i].Equals(ripple[i]))moved++;
                }
                if(Mathf.Abs(s.g-.9f)<.004f) {
                    dry++;
                    if(!zeroMask[i].Equals(coated[i]) || !noRipple[i].Equals(ripple[i]))leaks++;
                    if(!coated[i].Equals(noRipple[i]))warp++;
                    if(!uncoated[i].Equals(zeroMask[i])) {
                        branch++;
                        for(int k=0;k<4;k++)maxBranch=Mathf.Max(maxBranch,Mathf.Abs(uncoated[i][k]-zeroMask[i][k]));
                    }
                }
            }
            Log("zero mask vs non-layered pixels="+branch+" max="+maxBranch+" separate base distortion="+warp);
            Expect(smooth>1000 && dry>1000 && changed>100 && moved>40 && leaks==0,
                "wet and dry smooth="+smooth+" rough="+dry+" maskedCoat="+changed+" waves="+moved+" dryLeaks="+leaks);
            road.SetTexture("_RoughnessMap",null);
            road.SetFloat("_Roughness",.5f);
            road.SetFloat("_CoatWeight",0);
            var iso=Draw(null);
            road.SetFloat("_Anisotropy",.8f);
            var aniso=Draw("27-anisotropy");
            CheckDifference("anisotropic energy",iso,aniso,false);
            // Thin film is the substrate interface of the coat, not a bare-surface effect.
            road.SetFloat("_Metallic",.45f);
            road.SetFloat("_Anisotropy",0);
            road.SetFloat("_CoatWeight",1);
            road.SetTexture("_CoatMask",Texture2D.whiteTexture);
            road.SetFloat("_CoatNormalScale",0);
            road.SetFloat("_ThinFilmIOR",2);
            var plain=Draw(null);
            road.SetFloat("_ThinFilmWeight",1);
            road.SetFloat("_ThinFilmThickness",425);
            var film=Draw("28-film");
            CheckDifference("thin film",plain,film,false);
            road.SetFloat("_ThinFilmThickness",760);
            CheckDifference("film thickness",film,Draw(null),false);
        }finally{
            road.CopyPropertiesFromMaterial(before);
            Destroy(rough);Destroy(wet);Destroy(wave);Destroy(before);
        }
        CheckDifference("surface state restored",planar,Draw(null),true);
    }

    void CheckArea(Color[] baseline) {
        var before=new Material(road);
        var lamp=Instantiate(items["a_RectAreaLight"]);
        var carrier=lamp.GetComponent<Renderer>();
        var ctrl=new Material(carrier.sharedMaterial);
        carrier.sharedMaterial=ctrl;
        try {
            lamp.transform.position=new Vector3(0,2,1);
            lamp.transform.rotation=Quaternion.Euler(90,0,0);
            ctrl.SetColor("_AreaLightColor",Color.red);
            ctrl.SetFloat("_AreaLightTwoSided",1);
            ctrl.SetFloat("_AreaLightWidth",2.25f);
            ctrl.SetFloat("_AreaLightHeight",1.3f);
            ctrl.SetFloat("_AreaLightRadiance",6);
            ctrl.SetFloat("_AreaLightEnabled",0);
            road.SetFloat("_Metallic",0);
            road.SetFloat("_Roughness",.46f);
            road.SetFloat("_SceneLighting",1);
            road.SetFloat("_AreaLightIntensity",1);
            road.SetFloat("_AreaLightQuality",0);
            SceneDiscovery.NotifyRenderer(surface);
            var unlit=Draw(null);
            ctrl.SetFloat("_AreaLightEnabled",1);
            var lit=Draw("29-rect-ltc");
            int red=0;
            for(int i=0;i<W*H/3;i++)if(lit[i].r>unlit[i].r+.015f)red++;
            Expect(red>500 && TomBSDFSceneService.EnsureInstance().selectedLights==1,"rect lights pixels="+red);
            Color[] reference;
            using(TomBSDFCaptureQuality.Begin(cam,false))reference=Draw("30-rect-reference");
            int referenceRed=0;
            for(int i=0;i<W*H/3;i++)if(reference[i].r>unlit[i].r+.015f)referenceRed++;
            Expect(referenceRed>500,"rect reference pixels="+referenceRed);
            CheckDifference("rect quality promotion",lit,reference,false);
            CheckDifference("rect live restored",lit,Draw(null),true);
            road.SetFloat("_AreaLightQuality",1);
            CheckDifference("rect reference path",reference,Draw(null),true);
            Expect(TomBSDFCaptureQuality.ActiveCount==0 && !road.IsKeywordEnabled("TOM_BSDF_AREA_REFERENCE") &&
                !road.IsKeywordEnabled("TOM_BSDF_AREA_REALTIME"),"rect leases released");
        }finally{
            road.CopyPropertiesFromMaterial(before);lamp.SetActive(false);
            Destroy(before);Destroy(lamp);Destroy(ctrl);
        }
        CheckDifference("rect off",baseline,Draw(null),true);
    }
}
