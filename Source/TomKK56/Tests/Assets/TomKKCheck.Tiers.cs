using UnityEngine;

public sealed partial class TomKKCheck
{
    void CheckDistance(Color[] baseline) {
        float fade=planeControls.GetFloat("_PlanarFarFade"),rough=road.GetFloat("_Roughness");
        planeControls.SetFloat("_PlanarFarFade",0);
        planeControls.SetFloat("_PlanarFar",1);
        var filtered=Draw("12-far");
        // A sum of weighted copies of the same fallback can round differently
        // from an unfiltered probe sample. Measure it, then change the remote
        // signal and demand bit-exact independence on the entire floor patch.
        int rgb8=0;float max=0;
        for(int i=0;i<filtered.Length;i++){
            var d=filtered[i]-baseline[i];
            max=Mathf.Max(max,Mathf.Abs(d.r),Mathf.Abs(d.g),Mathf.Abs(d.b));
            Color32 a=filtered[i].gamma,b=baseline[i].gamma;
            if(a.r!=b.r || a.b!=b.b || a.g!=b.g)rgb8++;
        }
        Expect(rgb8==0 && Changes(filtered,baseline)==0,"filtered far RGB8="+rgb8+" FP16="+Changes(filtered,baseline)+" max="+max);
        var original=pillar.color;
        pillar.color=Color.cyan;
        var cyan=Draw(null);
        Expect(Changes(filtered,cyan,H/3)==0 && Changes(filtered,cyan)>0,"far recolor floor="+Changes(filtered,cyan,H/3));
        pillar.color=original;
        road.SetFloat("_Roughness",0);
        var point=Draw(null);
        road.SetFloat("_PlanarReflectionWeight",0);
        CheckDifference("far reject",Draw(null),point,true);
        road.SetFloat("_PlanarReflectionWeight",1);
        road.SetFloat("_Roughness",rough);
        planeControls.SetFloat("_PlanarFar",0);
        planeControls.SetFloat("_PlanarFarFade",fade);
    }

    void CheckPriority(Color[] baseline,Color[] planar,Color[] ssr,Color[] both) {
        // Where a filter tap is rejected, SSR can replace the green fallback
        // with the red source. A fully trusted mirror must not change.
        int orphan=0,wrong=0,overlap=0,recovered=0;
        for(int i=0;i<both.Length;i++) {
            if(!baseline[i].Equals(ssr[i]))overlap++;
            if(both[i].Equals(planar[i]))continue;
            if(baseline[i].Equals(ssr[i]))orphan++;
            if(planar[i].r>.97f || planar[i].g<.02f || both[i].r<planar[i].r || both[i].g>planar[i].g)wrong++;
            recovered++;
        }
        Expect(wrong==0 && orphan==0 && recovered>0 && recovered<overlap,
            "SSR fills rejected taps="+recovered+" overlap="+overlap+" invalid="+wrong+" leaks="+orphan);
        var rough=road.GetFloat("_Roughness");
        road.SetFloat("_Roughness",0);
        road.SetFloat("_SSRWeight",0);
        var sharp=Draw(null);
        road.SetFloat("_SSRWeight",1);
        CheckDifference("plane over SSR",sharp,Draw(null),true);
        road.SetFloat("_Roughness",rough);
    }
}
