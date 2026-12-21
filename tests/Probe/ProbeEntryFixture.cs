// Managed unit test only. The public ME setter records a scene override;
// assigning the shared prefab instead would corrupt the second item.
using System;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;

public static class ProbeEntryFixture
{
    static void Require(bool ok, string message) { if (!ok) throw new Exception(message); }

    public static void Run()
    {
        var hooks = typeof(TomProbePlugin.Plugin).GetNestedType("StudioHooks", BindingFlags.NonPublic);
        var add = hooks.GetMethod("AfterAdd", BindingFlags.NonPublic | BindingFlags.Static);
        var target = add.GetCustomAttribute<HarmonyLib.HarmonyPatch>();
        Require(target.Type == typeof(Studio.AddObjectCommand.AddItemCommand) && target.Method == "Do",
            "Do not patch the common card-load/duplicate path");
        Require(add.GetParameters()[0].Name == "___dicKey", "Wrong Harmony field binding");
        Action place = () => add.Invoke(null, new object[] { 41 });
        var me = new KK_Plugins.MaterialEditor.SceneController();
        Chainloader.ManagerObject.Controller = me;
        place(); // Studio failed to create an item
        var item = Studio.Studio.Current = new Studio.OCIItem();
        place(); // a non-probe item
        var probe = item.objectItem.Probe = new TomProbeRuntime.TomProbeControl();
        var renderer = probe.controlRenderer;
        var prefab = renderer.sharedMaterial;
        place(); // material without a preset
        Require(me.Calls == 0, "Touched an unrelated or failed item");
        prefab.HasPreset = true;
        foreach (var value in new[] { 1f, 2f }) {
            prefab.Value = value;
            place();
            Require(me.Calls == 0 && prefab.Value == value, "Overwrote a nonzero preset");
        }
        prefab.Value = 0;
        place();
        Require(me.Calls == 1 && me.Id == 41 && me.Property == "ProbeCapturePreset" &&
                me.Value == 1 && me.Apply && me.Original == 0, "Wrong ME override");
        Require(prefab.Value == 0, "Changed the prefab");
        Chainloader.ManagerObject.Controller = null;
        place();
        Require(renderer.material.Value == 1 && prefab.Value == 0, "Fallback must use a private material");
        Console.WriteLine("PASS: add-only hook, failed/unrelated item, property guard, 1/2 preservation, ME 0->1, instance fallback");
    }
}

namespace KK_Plugins.MaterialEditor {
    public class SceneController {
        public int Calls, Id;
        public float Value, Original;
        public string Property;
        public bool Apply;
        public void SetMaterialFloatProperty(int id, Material m, string key, float value, bool apply) {
            Calls++; Id = id; Original = m.Value; Property = key; Value = value; Apply = apply;
        }
    }
}
namespace UnityEngine {
    public class Object { public static implicit operator bool(Object obj) { return obj != null; } }
    public class Material : Object {
        public float Value; public bool HasPreset;
        public bool HasProperty(string name) { return HasPreset && name == "_ProbeCapturePreset"; }
        public float GetFloat(string name) { return Value; }
        public void SetFloat(string name, float value) { if (name == "_ProbeCapturePreset") Value = value; }
    }
    public class Renderer : Object { public Material sharedMaterial = new Material(), material = new Material(); }
    public class GameObject : Object {
        public object Controller;
        public TomProbeRuntime.TomProbeControl Probe;
        public T GetComponent<T>() where T : class { return Probe as T; }
        public object GetComponentInChildren(Type t) { return t.IsInstanceOfType(Controller) ? Controller : null; }
        public T[] GetComponentsInChildren<T>(bool inactive) { return new T[0]; }
    }
    public class Debug { public static void LogWarning(string msg) { throw new Exception(msg); } }
}
namespace Studio {
    public class AddObjectCommand { public class AddItemCommand {} }
    public class OCIItem { public GameObject objectItem = new GameObject(); }
    public class Studio {
        public static OCIItem Current;
        public static object GetCtrlInfo(int key) { return key == 41 ? Current : null; }
    }
}
namespace TomProbeRuntime {
    public class TomProbeControl : UnityEngine.Object {
        public Renderer controlRenderer = new Renderer();
        public void SetSceneVisible(bool visible) {}
    }
    public class TomProbeManager { public static void EnsureInstance() {} }
    public class TomProbeCaptureScheduler { public static int SamplesPerFrame; public static void EnsureInstance() {} }
}
namespace HarmonyLib {
    public class HarmonyPatch : Attribute {
        public Type Type; public string Method;
        public HarmonyPatch(Type type, string method) { Type = type; Method = method; }
    }
    public class HarmonyPostfix : Attribute {}
    public class AccessTools { public static Type TypeByName(string name) { return Type.GetType(name); } }
    public class Harmony {
        public static Harmony CreateAndPatchAll(Type t, string id) { throw new NotSupportedException(); }
        public void UnpatchSelf() {}
    }
}
namespace BepInEx.Bootstrap {
    public class Chainloader { public static GameObject ManagerObject = new GameObject(); }
}
namespace BepInEx.Configuration {
    public class ConfigDescription { public ConfigDescription(string s, object range) {} }
    public class AcceptableValueRange<T> { public AcceptableValueRange(T min, T max) {} }
}
namespace BepInEx {
    public class BepInPlugin : Attribute { public BepInPlugin(string id, string name, string version) {} }
    public class BepInProcess : Attribute { public BepInProcess(string name) {} }
    public class BaseUnityPlugin {
        protected static class Logger { public static void LogInfo(string s) {} }
        protected class Config {
            public int Value { get; set; }
            public EventHandler SettingChanged;
            public static Config Bind(string area, string key, int value, object description) { throw new NotSupportedException(); }
        }
    }
}
