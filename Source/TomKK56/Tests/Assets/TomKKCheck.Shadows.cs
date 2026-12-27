using System;
using System.Collections;
using System.Collections.Generic;
using TomBSDFRuntime;
using TomRenderInfrastructure;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class TomKKCheck
{
    Light ShadowLight(int index) {
        var light=new GameObject("Shadow "+index).AddComponent<Light>();
        light.type=index==0?LightType.Directional:(index==7?LightType.Point:LightType.Spot);
        light.shadows=LightShadows.Hard;
        light.renderMode=LightRenderMode.ForcePixel;
        light.shadowCustomResolution=index%3==0?512:256;
        light.range=20;light.spotAngle=68;
        light.transform.position=new Vector3(-3+index*.85f,4,3+index*.07f);
        light.transform.LookAt(new Vector3(0,0,.5f));
        light.intensity=index==0?1:.65f;
        return light;
    }

    void CheckAtlases(TomBSDFShadowReceivers copies,int expected) {
        RenderTexture meta;
        RenderTexture[] maps;
        var ok=copies.TryGetTextures(cam,out meta,out maps);
        Expect(ok && maps.Length==expected,"shadow copies="+maps.Length+" expected="+expected+" "+copies.Status(cam));
        if(!ok || maps.Length!=expected)return;
        var raw=Pixels(meta);
        var done=new HashSet<int>();
        int paired=0;
        for(int row=0;row<meta.height;++row){
            int p=row*meta.width;
            var info=raw[p+31];
            int slot=(int)info.a;
            if(info.r!=1 || slot<0 || slot>=expected || info.g<=0) continue;
            var target=raw[p+33];
            var shape=raw[p+26];
            var key=raw[p+25];
            var start=raw[p+40].r;
            Log("map row="+row+" info="+info.ToString("F0")+" native="+shape.r+"x"+shape.g+
                " rect="+start+"+"+target.r+"x"+target.g+" key="+key.ToString("F3"));
            if(shape.r<1 || target.r<1 || target.g<1)continue;
            if(slot<4 && start!=0)continue;
            if(slot>=4) {
                if(maps[slot]!=maps[slot-4] || start<=0 || start+target.r!=maps[slot].width)continue;
                paired++;
            }
            done.Add(slot);
        }
        Expect(done.Count==expected && paired==Mathf.Max(0,expected-4),"atlas valid entries="+done.Count+" paired="+paired);
    }

    IEnumerator CheckShadows(Color[] baseline) {
        var service=TomBSDFSceneService.EnsureInstance();
        var alpha=new Material(palette["tom/BSDFAlpha"]);
        var pillar=GameObject.Find("Red pillar").GetComponent<Renderer>();
        var original=pillar.sharedMaterial;
        var opaque=new Material(Shader.Find("Standard"));
        var lights=new List<Light>();
        var shadow=QualitySettings.shadows;
        var count=QualitySettings.pixelLightCount;
        var distance=QualitySettings.shadowDistance;
        try {
            QualitySettings.shadows=ShadowQuality.All;
            QualitySettings.pixelLightCount=10;
            QualitySettings.shadowDistance=35;
            surface.sharedMaterial=alpha;
            alpha.SetFloat("_Coverage",.8f);
            alpha.SetFloat("_ReflectionIntensity",0);
            alpha.SetFloat("_AlphaShadowMode",0);
            alpha.SetFloat("_Metallic",0);
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=true;
            // The signal shader doesn't receive ForwardAdd; 5.6 needs a visible receiver
            // before it will render the local lights' native shadow maps.
            pillar.sharedMaterial=opaque;
            lights.Add(ShadowLight(0));
            SceneDiscovery.PrimeLoadedHierarchy();
            yield return null;yield return null;
            var lit=Draw("33-alpha-shadow");
            CheckAtlases(service.Shadows,1);
            surface.receiveShadows=false;
            var flat=Draw("34-alpha-no-shadow");
            int dimmed=0,wrong=0;
            for(int i=0;i<lit.Length;i++) {
                if(flat[i].r-lit[i].r>.025f)dimmed++;
                if(flat[i].r<lit[i].r-.025f)wrong++;
            }
            Expect(dimmed>10 && wrong==0,"alpha shadow dimmed="+dimmed+" brightened="+wrong);
            surface.receiveShadows=true;
            for(int i=1;i<8;i++)lights.Add(ShadowLight(i));
            SceneDiscovery.PrimeLoadedHierarchy();
            yield return null;yield return null;
            var multi=Draw("35-alpha-multi");
            CheckAtlases(service.Shadows,8);
            CheckDifference("shadow stability",multi,Draw(null),true);
            int drift=0,hooks=0;
            for(int t=0;t<50;t++) {
                if(t%5==0)yield return null;
                drift+=Changes(multi,Draw(null));
                foreach(var l in lights)hooks+=l.commandBufferCount;
            }
            Expect(drift==0 && hooks==0,"shadow repeats=50 drift="+drift+" hooks="+hooks);
        } finally {
            foreach(var l in lights){l.enabled=false;Destroy(l.gameObject);}
            pillar.sharedMaterial=original;
            Destroy(opaque);
            surface.sharedMaterial=road;surface.shadowCastingMode=ShadowCastingMode.On;
            surface.receiveShadows=true;
            QualitySettings.shadows=shadow;
            QualitySettings.pixelLightCount=count;
            QualitySettings.shadowDistance=distance;
            SceneDiscovery.NotifyRenderer(surface);
            Destroy(alpha);
        }
        yield return null;
        CheckDifference("alpha restored",baseline,Draw(null),true);
        Expect(service.Shadows.TextureCount==0,"shadow resources released");
    }
}
