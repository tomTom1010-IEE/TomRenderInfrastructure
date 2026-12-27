#if UNITY_EDITOR
// ItemComponent calls the modding tool's scene preview on edit-time enable.
// This workspace only writes prefabs. Never remap their shaders to KK previews.
public static class PreviewShaders
{
    public static void ReplaceShadersPreview(UnityEngine.Renderer[] renderers) {}
    public static void ReplaceShadersOriginal(UnityEngine.Renderer[] renderers) {}
}
#endif
