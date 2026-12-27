using System.Collections;
using TomRenderInfrastructure;
using UnityEngine;

public sealed partial class TomKKCheck
{
    public Shader glaze;

    Renderer Pane(string name,float z,Color tint) {
        var panel=GameObject.CreatePrimitive(PrimitiveType.Quad);
        panel.name=name;
        // Same centre on the ray from the reflected eye in both depth orders.
        panel.transform.position=new Vector3(0,(4.8f+z)*.59f-2,z);
        panel.transform.localScale=new Vector3(1.45f,1.25f,1);
        var r=panel.GetComponent<Renderer>();
        var m=new Material(glaze);m.color=tint;r.sharedMaterial=m;
        SceneDiscovery.NotifyRenderer(r);
        return r;
    }

    IEnumerator Layers(Color[] original) {
        float initial=planeControls.GetFloat("_PlanarContentMode");
        var near=Pane("near",.1f,new Color(0,0,1,.65f));
        var far=Pane("far",.9f,new Color(0,1,0,.65f));
        var a=near.sharedMaterial;var b=far.sharedMaterial;
        yield return null;
        planeControls.SetFloat("_PlanarContentMode",0);
        var none=Draw(null);
        Expect(plane.LayerDraws==0 && Changes(original,none,H/3)==0,"opaque only");
        planeControls.SetFloat("_PlanarContentMode",1);
        plane.RequestLayerTrace();
        var stack=Draw("18-alpha");
        var trace=plane.LayerTrace;
        Expect(plane.LayerDraws==2 && trace!=null && trace.Length==2 && trace[0].renderer=="far" && trace[1].renderer=="near",
            "alpha sorted back to front count="+plane.LayerDraws+" "+plane.LayerStatus);
        CheckDifference("alpha contributes",none,stack,false);
        near.sharedMaterial=b;far.sharedMaterial=a;
        var swapped=Draw(null);
        int mixed=0;
        for(int i=0;i<W*(H/3);i++)if(stack[i].b>stack[i].g+.1f && swapped[i].g>swapped[i].b+.1f)mixed++;
        Expect(mixed>=20,"alpha overlaps reverse channels="+mixed);
        near.sharedMaterial=a;far.sharedMaterial=b;
        shot=true;
        var full=Draw("19-alpha-shot");
        Expect(plane.lastShotWorkWidth==W+2 && plane.LayerDraws==2 && Changes(full,none,H/3)>0,"padded alpha");
        shot=false;
        far.enabled=false;
        if(palette.ContainsKey("tom/BSDFGlass")) {
            var glass=new Material(palette["tom/BSDFGlass"]);
            glass.SetColor("_GlassAbsorptionColor",new Color(.03f,1,.45f,1));
            glass.SetFloat("_GlassThickness",.08f);
            near.sharedMaterial=glass;
            SceneDiscovery.NotifyRenderer(near);
            var bottle=Draw("20-glass");
            Expect(plane.LayerDraws==1 && Changes(bottle,none,H/3)>20,"mirror glass with local probe");
            Destroy(glass);
        }
        near.enabled=false;
        Destroy(near.gameObject);Destroy(far.gameObject);Destroy(a);Destroy(b);
        var rain=new GameObject("fixture drizzle");
        rain.transform.position=new Vector3(-.2f,1,.7f);
        var particles=rain.AddComponent<ParticleSystem>();
        particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
        var main=particles.main;
        main.playOnAwake=false;main.startLifetime=30;main.startSpeed=0;main.startSize=1.1f;
        var emission=particles.emission;emission.enabled=false;
        var shape=particles.shape;shape.enabled=false;
        var billboard=rain.GetComponent<ParticleSystemRenderer>();
        var drop=new Material(glaze);drop.color=new Color(.04f,.35f,1,.95f);
        billboard.sharedMaterial=drop;
        particles.Play();particles.Emit(1);
        SceneDiscovery.NotifyRenderer(billboard);
        yield return null;
        Draw(null);
        yield return null;
        particles.Pause();
        var initialTime=particles.time;
        planeControls.SetFloat("_PlanarIncludeRain",0);
        var dry=Draw(null);
        planeControls.SetFloat("_PlanarIncludeRain",1);
        plane.RequestLayerTrace();
        var wet=Draw("21-rain");
        int rainPixels=Changes(dry,wet,H/3);
        Expect(plane.LayerDraws==1 && plane.LayerTrace!=null && plane.LayerTrace.Length==1 &&
            plane.LayerTrace[0].particle && rainPixels>20,
            "rain layer="+plane.LayerDraws+" particles="+particles.particleCount+" pixels="+rainPixels+" bounds="+billboard.bounds);
        shot=true;
        planeControls.SetFloat("_PlanarIncludeRain",0);
        var shotDry=Draw(null);
        planeControls.SetFloat("_PlanarIncludeRain",1);
        var shotRain=Draw("22-rain-shot");
        CheckDifference("rain shot AA",shotRain,Draw(null),true);
        Expect(Changes(shotRain,shotDry,H/3)>20 && particles.time==initialTime && particles.particleCount==1,"rain shot and simulation");
        shot=false;
        planeControls.SetFloat("_PlanarIncludeRain",0);
        planeControls.SetFloat("_PlanarContentMode",initial);
        rain.SetActive(false);
        Destroy(rain);Destroy(drop);
        yield return null;
        CheckDifference("layers restored",original,Draw(null),true);
    }
}
