#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;

public static class DepthWindowBuild {
    public static void Run() {
        const string path="Assets/PlanarDepthWindow.shader";
        var outDir=Path.GetFullPath("ScratchBundle");
        Directory.CreateDirectory(outDir);
        var shaders=new[]{new AssetBundleBuild{assetBundleName="tom-planar-depth-window",assetNames=new[]{path}}};
        if(!BuildPipeline.BuildAssetBundles(outDir,shaders,BuildAssetBundleOptions.StrictMode,BuildTarget.StandaloneWindows))
            throw new InvalidOperationException("Could not build planar depth window");
    }
}
#endif
