using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.Rendering;

// Only staged in the private pre-warm projects. Use the actual Unity renderer
// to request each D3D11 permutation in sequence. The production builder still
// compiles everything; this phase neither strips nor rewrites any shader.
public static class KKVariantWarm
{
    public static void Run()
    {
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"-batchmode")<0 ||
           !File.Exists("Warm.tsv") || SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Direct3D11)
            throw new InvalidOperationException("Run the 5.6 prewarmer from a standalone D3D11 batch project");
        KKBuildSettings.Configure();
        if (QualitySettings.activeColorSpace!=ColorSpace.Linear)
            throw new InvalidOperationException("Restart the prewarm project after setting linear color space");
        var rows=File.ReadAllLines("Warm.tsv");
        int count=0;
        foreach(var line in rows)
        {
            var cells=line.Split('\t');
            var shader=Shader.Find(cells[0]);
            if(!shader || !shader.isSupported) throw new InvalidOperationException("Shader: "+cells[0]);
            var pass=(PassType)Enum.Parse(typeof(PassType),cells[1]);
            string[] keys=cells[2].Split(' ');
            var collection=new ShaderVariantCollection();
            var variant=new ShaderVariantCollection.ShaderVariant(shader,pass,keys);
            if(!collection.Add(variant)) throw new InvalidOperationException(line);
            Debug.Log("[warm] start "+(count+1)+"/"+rows.Length+" "+line);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            collection.WarmUp();
            if(!collection.isWarmedUp) throw new InvalidOperationException("Unwarmed: "+line);
            UnityEngine.Object.DestroyImmediate(collection);
            ++count;
            Debug.Log("[warm] done "+count+"/"+rows.Length+" ms="+clock.ElapsedMilliseconds);
        }
        Debug.Log("[warm] PASS "+count);
    }
}
