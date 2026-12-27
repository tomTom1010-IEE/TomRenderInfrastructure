using UnityEngine;

public sealed partial class TomKKCheck
{
    System.Collections.IEnumerator CheckLivePolicy(Color[] planar) {
        var defaults=items["a_PlanarReflectionSurface"].GetComponent<Renderer>().sharedMaterial;
        Expect(defaults.GetFloat("_PlanarAdaptive")==1 && defaults.GetFloat("_PlanarUpdateInterval")==1 &&
            defaults.GetFloat("_PlanarContentMode")==1 && defaults.GetFloat("_PlanarIncludeRain")==0 &&
            defaults.GetFloat("_PlanarNear")==0 && defaults.GetFloat("_PlanarFar")==0,"live carrier defaults");
        planeControls.SetFloat("_PlanarAdaptive",1);
        long first=plane.mirrorRenders;
        int count=0,drift=0;
        for(;count<68;) {
            yield return null;
            var next=Draw(null);
            if(plane.width==W/2)drift+=Changes(planar,next);
            ++count;
            if(count>=40 && plane.ReadScale().acceptedSamples>=8)break;
        }
        var state=plane.ReadScale();
        Expect(state.enabled && state.acceptedSamples>=8 && state.medianMirrorMs>0 &&
            plane.mirrorRenders==first+count && drift==0 && plane.faults==0,
            "adaptive N1 frames="+count+" samples="+state.acceptedSamples+" state="+state.state+" drift="+drift);
        planeControls.SetFloat("_PlanarAdaptive",0);
        planeControls.SetFloat("_PlanarUpdateInterval",2);
        yield return null;
        var a=Draw(null);
        long now=plane.mirrorRenders;
        yield return null;
        var b=Draw(null);
        var refresh=plane.ReadRefresh();
        Expect(refresh.interval==2 && refresh.lastDecisionAge==1 && now==plane.mirrorRenders &&
            Changes(a,b)==0,"cadence N2 age="+refresh.lastDecisionAge+" reason="+refresh.lastReason);
        shot=true;
        var full=Draw(null);
        shot=false;
        Expect(plane.mirrorRenders==now+1 && plane.lastShotWidth==W && plane.lastShotWorkWidth==W+2 &&
            Changes(full,b,H/3)>0,"cadence capture fresh");
        yield return null;
        var resumed=Draw(null);
        Expect(plane.mirrorRenders==now+2 && Changes(a,resumed)==0,"cadence fresh after capture");
        planeControls.SetFloat("_PlanarUpdateInterval",1);
        CheckDifference("cadence reset",planar,Draw(null),true);
    }

    // Interior of the reflected pillar, excluding its two ends and the contact edge.
    // Red is the screen/mirror signal. A rejected tap sees a green local probe.
    int RedMisses(Color[] pixels,int width,int height) {
        int misses=0;
        for(int y=height*3/5;y<height*4/5;y++) {
            var c=pixels[(height-1-y)*width+width/2];
            if(c.r<=Mathf.Max(c.g,c.b)+.22f)misses++;
        }
        return misses;
    }

    void CheckResolutions(Material settings,Color[] reference) {
        var prev=cam.targetTexture;
        float scale=settings.GetFloat("_ScreenReflectionLiveScale");
        float steps=settings.GetFloat("_ScreenReflectionSteps");
        float distance=settings.GetFloat("_ScreenReflectionDistance");
        float planar=road.GetFloat("_PlanarReflectionWeight");
        bool capture=shot;
        try {
            road.SetFloat("_PlanarReflectionWeight",0);
            int reduced=RedMisses(reference,W,H);
            settings.SetFloat("_ScreenReflectionLiveScale",1);
            int full=RedMisses(Draw("R1-full"),W,H);
            Expect(screens.LastTraceWidth==W && full==0,"SSR line 180p half="+reduced+" full="+full);
            settings.SetFloat("_ScreenReflectionLiveScale",scale);
            foreach(int height in new[]{720,1080,2160}) {
                int width=height*16/9;
                var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
                try {
                    target.Create();cam.targetTexture=target;
                    shot=height==2160;
                    if(shot) {
                        settings.SetFloat("_ScreenReflectionSteps",8);
                        settings.SetFloat("_ScreenReflectionDistance",3);
                    }
                    int w=shot?width:width/2;
                    int h=shot?height:height/2;
                    long before=screens.RenderCount;
                    var rgb=Draw("R"+height+"-ssr");
                    int gaps=RedMisses(rgb,width,height);
                    Expect(screens.RenderCount==before+1 && screens.LiveCount==0 && screens.LastTraceWidth==w &&
                        screens.LastTraceHeight==h && screens.LastCapture==shot && gaps==0,
                        "SSR line "+height+"p misses="+gaps+"/"+(height/5)+" trace="+
                        screens.LastTraceWidth+"x"+screens.LastTraceHeight+" steps="+screens.LastSteps);
                    if(!shot)continue;
                    road.SetFloat("_PlanarReflectionWeight",1);
                    long count=plane.mirrorRenders;
                    var both=Draw("R2160-combined");
                    int misses=RedMisses(both,width,height);
                    Expect(misses==0 && plane.mirrorRenders==count+1 && plane.lastShotWorkWidth==width+2 &&
                        plane.lastShotWorkHeight==height && plane.lastShotWidth==width && plane.lastShotHeight==height &&
                        screens.LastSteps==128 && screens.LastDistance==100 && screens.LastTraceWidth==width &&
                        screens.LiveCount==0,"4K mirror="+plane.lastShotWidth+"x"+plane.lastShotHeight+
                        " work="+plane.lastShotWorkWidth+"x"+plane.lastShotWorkHeight+" misses="+misses);
                } finally {
                    cam.targetTexture=prev;
                    target.Release();Destroy(target);
                }
            }
        } finally {
            cam.targetTexture=prev;
            settings.SetFloat("_ScreenReflectionLiveScale",scale);
            settings.SetFloat("_ScreenReflectionSteps",steps);
            settings.SetFloat("_ScreenReflectionDistance",distance);
            road.SetFloat("_PlanarReflectionWeight",planar);
            shot=capture;
        }
    }
}
