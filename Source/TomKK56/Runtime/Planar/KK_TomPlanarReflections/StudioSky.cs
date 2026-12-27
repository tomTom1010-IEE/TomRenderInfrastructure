using System;
using ExtensibleSaveFormat;
using KKAPI.Utilities;
using Studio;
using UnityEngine;

namespace TomRenderInfrastructure.Planar.KK
{
    // The bridge only owns its own record. KK stores a resolved copy in our existing scene ID.
    internal sealed class StudioSky : IDisposable
    {
        const string BridgeId = "com.tomtom.studiomcp.scene";
        const string Field = "skyBinding";
        internal static StudioSky Current;

        readonly SkyBinding binding;
        readonly OCIItem item;
        SceneSky environment;
        bool failed, published;
        int attempts;

        StudioSky(SkyBinding binding, OCIItem item)
        {
            this.binding = binding;
            this.item = item;
        }

        static string Read(PluginData data)
        {
            object value;
            return data != null && data.version == 1 && data.data != null &&
                data.data.TryGetValue(Field, out value) ? value as string : null;
        }

        internal static void Load(PluginData local, ReadOnlyDictionary<int,ObjectCtrlInfo> loaded)
        {
            if (loaded == null) return;
            try
            {
                var text = Read(ExtendedSave.GetSceneExtendedDataById(BridgeId)) ?? Read(local);
                if (text == null) return;
                var settings = SkyBinding.Parse(text);
                ObjectCtrlInfo obj;
                if (settings == null || !loaded.TryGetValue(settings.objectId, out obj) || !(obj is OCIItem))
                    throw new ArgumentException("Sky binding is invalid or has no item");
                Current = new StudioSky(settings, (OCIItem)obj);
            }
            catch (Exception ex) { Warn(ex); }
        }

        internal static void Save(PluginData data, Action<PluginData> write)
        {
            try
            {
                // Don't create an empty block on unrelated cards or erase unknown extensions.
                var current = Current;
                if (data != null && data.version != 1) return;
                if (current == null || !current.item.objectItem)
                {
                    if (Read(data) != null)
                    {
                        data.data.Remove(Field);
                        write(data.data.Count == 0 ? null : data);
                    }
                    return;
                }
                current.binding.objectId = current.item.objectInfo.dicKey;
                data = data ?? new PluginData { version = 1 };
                data.data[Field] = JsonUtility.ToJson(current.binding);
                write(data);
            }
            catch (Exception ex) { Warn(ex); }
        }

        internal static void Remove(ObjectCtrlInfo obj)
        {
            if (Current != null && Current.item == obj) Reset();
        }

        internal static void Reset()
        {
            var old = Current;
            Current = null;
            if (old != null) old.Dispose();
        }

        internal void Tick()
        {
            if (failed || StudioCarriers.Loading) return;
            if (!item.objectItem) { Reset(); return; }
            try
            {
                if (environment == null)
                {
                    // ME may finish assigning a slot after the scene event. Never guess a renderer.
                    var target = binding.Resolve(item.objectItem);
                    var material = binding.Source(target);
                    if (!material)
                    {
                        if (++attempts <= 20) return;
                        throw new InvalidOperationException("No unique supported sky material for saved item");
                    }
                    environment = new SceneSky(target);
                    environment.Begin(binding, material, Plugin.StudioView());
                    return;
                }
                environment.Tick(Plugin.StudioView());
                if (!published && environment.Ready)
                {
                    published = true;
                    // KK also declares a global Debug class whose calls vanish without GAME_DEBUG.
                    UnityEngine.Debug.Log("[Tom Planar] Explicit sky ready. Item=" + item.objectInfo.dicKey +
                        " face=" + environment.Size + " exposure=" + binding.exposure + " rotation=" + binding.rotation);
                }
            }
            catch (Exception ex) { Dispose(); failed = true; Warn(ex); }
        }

        static void Warn(Exception ex)
        {
            UnityEngine.Debug.LogWarning("[Tom Planar] Saved sky skipped: " + ex.GetBaseException().Message);
        }

        public void Dispose()
        {
            if (environment != null) environment.Dispose();
            environment = null;
            published = failed = false;
            attempts = 0;
        }
    }
}
