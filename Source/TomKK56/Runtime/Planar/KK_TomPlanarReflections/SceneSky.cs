using System;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace TomRenderInfrastructure.Planar.KK
{
    // These five names and units match the saved Studio environment, not a live renderer ID.
    [Serializable]
    internal sealed class SkyBinding
    {
        public int objectId = -1;
        public string renderer;
        public int slot = -1;
        public float exposure = -1;
        public float rotation = -1;

        internal static SkyBinding Parse(string text)
        {
            if (string.IsNullOrEmpty(text) || text.Length > 4096) return null;
            var value = new SkyBinding();
            try { JsonUtility.FromJsonOverwrite(text, value); }
            catch (ArgumentException) { return null; }
            if (value.objectId < 0 || value.slot < 0 || string.IsNullOrEmpty(value.renderer)
                || !(value.exposure >= 0 && value.exposure <= 8)
                || !(value.rotation >= 0 && value.rotation <= 360)) return null;
            return value;
        }

        internal Renderer Resolve(GameObject root)
        {
            if (!root) return null;
            Renderer found = null;
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name != renderer) continue;
                if (found) return null;
                found = r;
            }
            return found;
        }

        internal Material Source(Renderer target)
        {
            if (!target) return null;
            var materials = target.sharedMaterials;
            if (slot < 0 || slot >= materials.Length) return null;
            var m = materials[slot];
            if (!m || !m.shader || !m.shader.isSupported ||
                !m.shader.name.StartsWith("Skybox/", StringComparison.Ordinal) ||
                !m.HasProperty("_Exposure") || !m.HasProperty("_Rotation")) return null;
            return m;
        }
    }

    // Unity 5.6 can display a sky and still supply UnityBlackCube to forward materials.
    // Use a temporary, sky-only native capture for Unity's specular convolution, never as a local probe.
    internal sealed class SceneSky : IDisposable
    {
        readonly Renderer source;
        readonly Material oldSky;
        readonly Cubemap oldCube;
        readonly DefaultReflectionMode oldMode;
        readonly bool wasEnabled;
        Material sky;
        Cubemap cube;
        ReflectionProbe pending;
        int renderId, submitted;
        Camera camera;
        CameraClearFlags oldFlags;
        bool setFlags;

        internal bool Ready { get { return cube && !pending && ReflectionProbe.defaultTexture == cube; } }
        internal int Size { get { return cube ? cube.width : 0; } }

        internal SceneSky(Renderer source)
        {
            this.source = source;
            wasEnabled = source.enabled;
            oldSky = RenderSettings.skybox;
            oldMode = RenderSettings.defaultReflectionMode;
            oldCube = RenderSettings.customReflection;
        }

        internal void Begin(SkyBinding settings, Material material, Camera view)
        {
            if (!SystemInfo.supportsRenderToCubemap || !SystemInfo.SupportsTextureFormat(TextureFormat.RGBAHalf) ||
                (SystemInfo.copyTextureSupport & CopyTextureSupport.RTToTexture) == 0)
                throw new NotSupportedException("HDR cubemap capture unavailable");
            sky = new Material(material) { name = "Tom explicit scene sky", hideFlags = HideFlags.HideAndDontSave };
            sky.SetFloat("_Exposure", settings.exposure);
            sky.SetFloat("_Rotation", settings.rotation);
            RenderSettings.skybox = sky;
            source.enabled = false;
            SelectView(view);

            var go = new GameObject("Tom sky convolution") { hideFlags = HideFlags.HideAndDontSave };
            go.SetActive(false);
            try
            {
                // Separate native face cameras from origin-centred scene probe captures.
                go.transform.position = new Vector3(211.1875f, -179.6875f, 139.5625f);
                pending = go.AddComponent<ReflectionProbe>();
                pending.mode = ReflectionProbeMode.Realtime;
                pending.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                pending.timeSlicingMode = ReflectionProbeTimeSlicingMode.NoTimeSlicing;
                pending.clearFlags = ReflectionProbeClearFlags.Skybox;
                pending.cullingMask = 0;
                pending.hdr = true;
                pending.intensity = 0;
                pending.center = Vector3.one * 1000000f;
                pending.size = Vector3.one;
                pending.resolution = Mathf.ClosestPowerOfTwo(Mathf.Clamp(RenderSettings.defaultReflectionResolution, 16, 512));
                go.SetActive(true);
                submitted = Time.frameCount;
                renderId = pending.RenderProbe();
                if (renderId < 0) throw new InvalidOperationException("Sky capture not scheduled");
            }
            catch
            {
                if (pending) StopCapture();
                else Object.Destroy(go);
                throw;
            }
        }

        internal void Tick(Camera view)
        {
            if (!sky || !source || RenderSettings.skybox != sky)
                throw new InvalidOperationException("Source removed or sky replaced");
            SelectView(view);
            if (cube)
            {
                if (RenderSettings.customReflection != cube || RenderSettings.defaultReflectionMode != DefaultReflectionMode.Custom)
                    throw new InvalidOperationException("Scene reflection was replaced");
                if (!Ready && Time.frameCount - submitted > 120)
                    throw new TimeoutException("Unity did not bind the filtered sky");
                return;
            }
            if (!pending || Time.frameCount - submitted > 120) throw new TimeoutException("Sky capture did not finish");
            if (!pending.IsFinishedRendering(renderId)) return;
            var texture = pending.texture as RenderTexture;
            if (!texture || !texture.IsCreated() || texture.dimension != TextureDimension.Cube ||
                texture.format != RenderTextureFormat.ARGBHalf || !texture.useMipMap || texture.width != pending.resolution)
                throw new InvalidOperationException("Sky capture has no filtered HDR faces");
            if (RenderSettings.customReflection != oldCube || RenderSettings.defaultReflectionMode != oldMode)
                throw new InvalidOperationException("Scene reflection changed during capture");
            cube = new Cubemap(texture.width, TextureFormat.RGBAHalf, true) {
                name = "Tom explicit scene reflection", hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp
            };
            cube.Apply(false, true);
            Graphics.CopyTexture(texture, cube);
            StopCapture();
            RenderSettings.customReflection = cube;
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        }

        void SelectView(Camera view)
        {
            if (camera == view) return;
            if (setFlags && camera && camera.clearFlags == CameraClearFlags.Skybox) camera.clearFlags = oldFlags;
            camera = view;
            setFlags = camera && camera.clearFlags != CameraClearFlags.Skybox;
            if (!setFlags) return;
            oldFlags = camera.clearFlags;
            camera.clearFlags = CameraClearFlags.Skybox;
        }

        void StopCapture()
        {
            if (pending)
            {
                pending.enabled = false;
                Object.Destroy(pending.gameObject);
            }
            pending = null;
        }

        public void Dispose()
        {
            StopCapture();
            SelectView(null);
            if (cube && RenderSettings.customReflection == cube)
            {
                RenderSettings.customReflection = oldCube;
                if (RenderSettings.defaultReflectionMode == DefaultReflectionMode.Custom)
                    RenderSettings.defaultReflectionMode = oldMode;
            }
            if (sky)
            {
                if (RenderSettings.skybox == sky) RenderSettings.skybox = oldSky;
                if (source && wasEnabled && !source.enabled) source.enabled = true;
                Object.Destroy(sky);
            }
            if (cube) Object.Destroy(cube);
            sky = null;
            cube = null;
        }
    }
}
