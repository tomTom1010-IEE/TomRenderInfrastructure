using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

[InitializeOnLoad]
public static class RunReflectionChecks
{
    static readonly string Target=Environment.GetEnvironmentVariable("TOM56_RESULTS");
    const string Clock="TomKK56.Check.StartTicks";
    static RunReflectionChecks()
    {
        if(!String.IsNullOrEmpty(Target)) EditorApplication.update+=Poll;
    }
    static void Poll()
    {
        // The first shader import can take longer than the entire run. The
        // watchdog starts only when Run asks the editor to enter Play Mode.
        long start;
        if(!long.TryParse(SessionState.GetString(Clock,""),out start))return;
        var file=Path.Combine(Target,"complete.txt");
        int limit=Environment.GetEnvironmentVariable("TOM56_MODE")=="preview"?45:5;
        if(!File.Exists(file) && (DateTime.UtcNow-new DateTime(start,DateTimeKind.Utc)).TotalMinutes<limit)return;
        bool ok=File.Exists(file) && File.ReadAllText(file)=="PASS";
        if(EditorApplication.isPlaying) {EditorApplication.isPlaying=false;return;}
        EditorApplication.update-=Poll;
        SessionState.EraseString(Clock);
        Debug.Log("[KK56 QA] editor end: "+(ok?"PASS":"FAIL"));
        EditorApplication.Exit(ok?0:1);
    }
    public static void Run()
    {
        if(String.IsNullOrEmpty(Target)||File.Exists(Path.Combine(Target,"complete.txt")))
            throw new InvalidOperationException("Give this run an unused results directory.");
        if(PlayerSettings.colorSpace!=ColorSpace.Linear)PlayerSettings.colorSpace=ColorSpace.Linear;
        // Same indices in both named 5.6 KK host TagManagers. Never write
        // to the developer project's ProjectSettings or to an installed host.
        var tags=new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        var layers=tags.FindProperty("layers");
        foreach(var entry in new[]{"9:Config","10:Chara","11:Map","13:Action/Chara","27:Studio/Col","28:Studio/Select","29:Studio/Camera","30:Studio/Route"}) {
            var fields=entry.Split(':');
            layers.GetArrayElementAtIndex(int.Parse(fields[0])).stringValue=fields[1];
        }
        tags.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var runner=new GameObject("Runner").AddComponent<TomKKCheck>();
        runner.signal=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Signal.shader");
        runner.glaze=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Glaze.shader");
        if(!EditorSceneManager.SaveScene(scene,"Assets/Check.unity"))throw new Exception("Cannot save scratch scene");
        SessionState.SetString(Clock,DateTime.UtcNow.Ticks.ToString());
        EditorApplication.isPlaying=true;
    }
}
