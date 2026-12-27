using System.Collections.Generic;
using TomRenderInfrastructure;
using UnityEngine;

namespace TomShadersX
{
    [ExecuteInEditMode, DisallowMultipleComponent, DefaultExecutionOrder(10000)]
    public sealed class TomSkinSDFHead : MonoBehaviour
    {
        public Transform head;
        // Unity 5.6 forbids Shader API calls during MonoBehaviour construction.
        static class Ids
        {
            static Ids() { }
            internal static readonly int HeadMatrix = Shader.PropertyToID("_TomFaceSDFHeadToWorld");
            internal static readonly int HeadValid = Shader.PropertyToID("_TomFaceSDFHeadValid");
        }
        readonly List<Material> materials = new List<Material>();
        sealed class FrameLease
        {
            public RendererPropertyBroker.Lease valid,frame;
            public void Dispose() { frame.Dispose();valid.Dispose(); }
        }
        FrameLease properties;
        Renderer target;

        public static bool UsesTrackedSDF(Material material)
        {
            return material && material.shader && (SceneDiscovery.ShaderName(material.shader) == "tom/SkinX" || SceneDiscovery.ShaderName(material.shader) == "tom/SkinXTess")
                && material.HasProperty("_UseFaceSDF") && material.GetFloat("_UseFaceSDF") > .5f
                && material.GetFloat("_FaceSDFDirectionSource") > .5f;
        }

        static Transform NamedHead(Transform bone)
        {
            for (Transform t = bone; t; t = t.parent)
                if (t.name == "cf_J_Head" || t.name == "cm_J_Head"
                    || t.name == "Head" || t.name == "mixamorig:Head") return t;
            return null;
        }

        public static Transform FindHead(Renderer renderer)
        {
            var animator = renderer.GetComponentInParent<Animator>();
            if (animator && animator.isHuman)
            {
                var bone = animator.GetBoneTransform(HumanBodyBones.Head);
                if (bone) return bone;
            }
            var skin = renderer as SkinnedMeshRenderer;
            if (skin)
            {
                var bone = NamedHead(skin.rootBone);
                if (bone) return bone;
                foreach (var candidate in skin.bones)
                {
                    bone = NamedHead(candidate);
                    if (bone) return bone;
                }
            }
            return NamedHead(renderer.transform);
        }

        void Awake() { target = GetComponent<Renderer>(); }
        void LateUpdate() { ApplyFrame(); }
        void OnWillRenderObject() { ApplyFrame(); }

        public void ApplyFrame()
        {
            if (!target) target = GetComponent<Renderer>();
            if (!target) return;
            if (!head) head = FindHead(target);
            materials.Clear(); target.GetSharedMaterials(materials);
            bool active = false;
            foreach (var m in materials) active |= UsesTrackedSDF(m);
            float valid = active && head ? 1f : 0f;
            Matrix4x4 frame = head ? Matrix4x4.TRS(Vector3.zero, head.rotation, Vector3.one) : Matrix4x4.identity;
            // 5.6 has one property block per renderer. Every slot uses this head.
            if (properties == null)
                properties = new FrameLease { valid = RendererPropertyBroker.Float(target,Ids.HeadValid,valid),
                                              frame = RendererPropertyBroker.Matrix(target,Ids.HeadMatrix,frame) };
            else { properties.valid.Set(valid); properties.frame.Set(frame); }
        }

        void OnDisable()
        {
            if (properties != null) { properties.Dispose(); properties = null; }
        }
    }
}
