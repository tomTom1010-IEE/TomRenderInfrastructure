using System;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using TomProbeRuntime;
using UnityEngine;

namespace TomProbePlugin
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    [BepInProcess("CharaStudio")]
    public sealed class Plugin : BaseUnityPlugin
    {
        public const string PluginGuid = "com.tomtom1010.kkshadersplus.probes";
        public const string PluginName = "Tom Probe Runtime";
        public const string PluginVersion = "0.2.2";
        private Harmony _harmony;

        private void Awake()
        {
            _harmony = Harmony.CreateAndPatchAll(typeof(StudioHooks), PluginGuid);
            TomProbeManager.EnsureInstance();
            var budget = Config.Bind("Capture", "SH samples per frame", 1,
                new BepInEx.Configuration.ConfigDescription("Global sample budget, shared by all SH volumes. One sample captures six faces and reads them back.",
                    new BepInEx.Configuration.AcceptableValueRange<int>(1, 4)));
            TomProbeCaptureScheduler.SamplesPerFrame = budget.Value;
            budget.SettingChanged += (sender, args) => TomProbeCaptureScheduler.SamplesPerFrame = budget.Value;
            TomProbeCaptureScheduler.EnsureInstance();
            Logger.LogInfo("Tom probe runtime " + PluginVersion + ": new Studio probes include Chara layers (preset 1). Existing scenes keep their capture presets.");
        }

        private void OnDestroy() { if (_harmony != null) _harmony.UnpatchSelf(); }

        private static class StudioHooks
        {
            // Add/redo only. Load, import and duplication also instantiate prefabs,
            // but an absent ME override on an old card must still mean preset 0.
            [HarmonyPostfix, HarmonyPatch(typeof(Studio.AddObjectCommand.AddItemCommand), "Do")]
            private static void AfterAdd(int ___dicKey)
            {
                var item = Studio.Studio.GetCtrlInfo(___dicKey) as Studio.OCIItem;
                if (item == null || !item.objectItem) return;
                var probe = item.objectItem.GetComponent<TomProbeControl>();
                if (!probe || !probe.controlRenderer) return;
                var renderer = probe.controlRenderer;
                var material = renderer.sharedMaterial;
                const string property = "ProbeCapturePreset";
                if (!material || !material.HasProperty("_" + property) || material.GetFloat("_" + property) != 0f) return;

                // Use the public Studio ME setter so this becomes an ordinary,
                // editable scene value. Don't make ME a hard DLL dependency.
                try
                {
                    var type = AccessTools.TypeByName("KK_Plugins.MaterialEditor.SceneController");
                    var controller = type == null ? null : Chainloader.ManagerObject.GetComponentInChildren(type);
                    if (controller != null)
                    {
                        var setter = type.GetMethod("SetMaterialFloatProperty", new[] {
                            typeof(int), typeof(Material), typeof(string), typeof(float), typeof(bool) });
                        if (setter == null) throw new MissingMethodException(type.FullName, "SetMaterialFloatProperty");
                        setter.Invoke(controller, new object[] { ___dicKey, material, property, 1f, true });
                        return;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[TomProbe] Could not save the new capture preset with ME: " + ex.GetBaseException().Message);
                }
                // No ME persistence available. Never edit the shared asset.
                renderer.material.SetFloat("_" + property, 1f);
            }

            // Studio hides item renderers without deactivating their GameObjects.
            [HarmonyPostfix, HarmonyPatch(typeof(Studio.OCIItem), "set_visible")]
            private static void AfterVisibility(Studio.OCIItem __instance, bool __0)
            {
                if (__instance.objectItem == null) return;
                foreach (var control in __instance.objectItem.GetComponentsInChildren<TomProbeControl>(true))
                    control.SetSceneVisible(__0);
            }
        }
    }
}
