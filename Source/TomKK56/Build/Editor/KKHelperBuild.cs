using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

// Executed only in the isolated helper project. These are not ME sources.
public static class KKHelperBuild
{
    public static void Run()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64,false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64,new[]{UnityEngine.Rendering.GraphicsDeviceType.Direct3D11});
        if (PlayerSettings.colorSpace != ColorSpace.Linear) PlayerSettings.colorSpace=ColorSpace.Linear;
        var paths = Directory.GetFiles("Assets","*.shader").Select(s=>s.Replace('\\','/')).OrderBy(s=>s).ToArray();
        if (paths.Length != 7) throw new Exception("Helper project is not isolated or is missing a shader");
        var build = new AssetBundleBuild { assetBundleName="tom-kk56-helpers.unity3d", assetNames=paths };
        Directory.CreateDirectory("Out");
        var result = BuildPipeline.BuildAssetBundles("Out",new[]{build},
            BuildAssetBundleOptions.ChunkBasedCompression|BuildAssetBundleOptions.DeterministicAssetBundle,BuildTarget.StandaloneWindows64);
        if (!result) throw new Exception("No KK helper bundle");
        var ab=AssetBundle.LoadFromFile(Path.GetFullPath("Out/"+build.assetBundleName));
        try {
            foreach(string path in paths) {
                var id=Path.GetFileNameWithoutExtension(path);
                var sh=ab.LoadAsset<Shader>(id);
                if (!sh || !sh.isSupported) throw new Exception("Missing/unsupported "+id);
                var m=new Material(sh);
                if(m.passCount==0)throw new Exception("Missing passes: "+sh.name);
                for(int p=0;p<m.passCount;p++)if(!m.SetPass(p))throw new Exception(id+" failed pass "+p);
                Debug.Log("[KK56 helper] " + sh.name + " passes=" + m.passCount);
                UnityEngine.Object.DestroyImmediate(m);
            }
        }finally{if(ab)ab.Unload(true);}
        Debug.Log("[KK56 helper] PASS");
    }
}
