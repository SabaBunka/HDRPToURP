using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace HDRPToURP.Editor
{
    public enum HDRPObjectKind
    {
        Material,
        VolumeProfile,
        RenderPipelineAsset,
        SceneComponent,
        QualitySettings
    }

    public readonly struct HDRPObjectEntry
    {
        public HDRPObjectEntry(HDRPObjectKind kind, Object target, string description)
        {
            Kind = kind;
            Target = target;
            Description = description;
        }

        public HDRPObjectKind Kind { get; }
        public Object Target { get; }
        public string Description { get; }
        public string DisplayName => Target != null ? Target.name : "(missing)";
        public string AssetPath => Target != null ? AssetDatabase.GetAssetPath(Target) : string.Empty;
    }

    public static class HDRPToURPScanner
    {
        static readonly string[] HdrpShaderPrefixes = { "HDRP/", "Hidden/HDRP/", "Shader Graphs/HDRP" };
        static readonly Dictionary<string, bool> HdrpAssetCache = new();

        public static List<HDRPObjectEntry> ScanAll()
        {
            var results = new List<HDRPObjectEntry>();
            results.AddRange(ScanOpenSceneMaterials());
            results.AddRange(ScanOpenSceneVolumeProfiles());
            results.AddRange(ScanSceneComponents());
            return results;
        }

        public static List<HDRPObjectEntry> ScanOpenSceneMaterials()
        {
            var results = new List<HDRPObjectEntry>();
            var seen = new HashSet<Material>();
            foreach (var scene in GetOpenScenes())
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                    {
                        foreach (var material in renderer.sharedMaterials)
                        {
                            if (material == null || !seen.Add(material))
                                continue;

                            if (!IsHdrpMaterial(material))
                                continue;

                            results.Add(new HDRPObjectEntry(
                                HDRPObjectKind.Material,
                                material,
                                $"Scene: {scene.name} / Renderer: {GetHierarchyPath(renderer.transform)} / Shader: {GetShaderDisplayName(material)}"));
                        }
                    }
                }
            }

            return results;
        }

        public static List<HDRPObjectEntry> ScanOpenSceneVolumeProfiles()
        {
            var results = new List<HDRPObjectEntry>();
            var seen = new HashSet<VolumeProfile>();
            foreach (var scene in GetOpenScenes())
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var volume in root.GetComponentsInChildren<Volume>(true))
                    {
                        var profile = volume.sharedProfile;
                        if (profile == null || !seen.Add(profile))
                            continue;

                        var hdrpComponents = profile.components
                            .Where(c => c != null && IsHdrpType(c.GetType()))
                            .Select(c => c.GetType().Name)
                            .ToList();

                        if (hdrpComponents.Count == 0)
                            continue;

                        results.Add(new HDRPObjectEntry(
                            HDRPObjectKind.VolumeProfile,
                            profile,
                            $"Scene: {scene.name} / Volume: {GetHierarchyPath(volume.transform)} / HDRP components: {string.Join(", ", hdrpComponents)}"));
                    }
                }
            }

            return results;
        }

        public static List<HDRPObjectEntry> ScanMaterials()
        {
            var results = new List<HDRPObjectEntry>();
            var materialGuids = AssetDatabase.FindAssets("t:Material");
            foreach (var guid in materialGuids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (material == null)
                    continue;

                if (!IsHdrpMaterial(material))
                    continue;

                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.Material,
                    material,
                    $"Shader: {GetShaderDisplayName(material)}"));
            }

            return results;
        }

        public static bool IsHdrpMaterial(Material material)
        {
            if (material == null)
                return false;

            if (IsHdrpShader(material.shader))
                return true;

            var path = AssetDatabase.GetAssetPath(material);
            return AssetLooksLikeHdrp(path);
        }

        public static List<HDRPObjectEntry> ScanVolumeProfiles()
        {
            var results = new List<HDRPObjectEntry>();
            var guids = AssetDatabase.FindAssets("t:VolumeProfile");
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
                if (profile == null)
                    continue;

                var hdrpComponents = profile.components
                    .Where(c => c != null && IsHdrpType(c.GetType()))
                    .Select(c => c.GetType().Name)
                    .ToList();

                if (hdrpComponents.Count == 0)
                    continue;

                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.VolumeProfile,
                    profile,
                    $"HDRP components: {string.Join(", ", hdrpComponents)}"));
            }

            return results;
        }

        public static List<HDRPObjectEntry> ScanRenderPipelineAssets()
        {
            var results = new List<HDRPObjectEntry>();
            var guids = AssetDatabase.FindAssets("t:RenderPipelineAsset");
            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(path);
                if (asset == null)
                    continue;

                if (!IsHdrpType(asset.GetType()))
                    continue;

                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.RenderPipelineAsset,
                    asset,
                    $"Type: {asset.GetType().Name}"));
            }

            var active = GraphicsSettings.defaultRenderPipeline;
            if (active != null && IsHdrpType(active.GetType()) &&
                results.All(e => e.Target != active))
            {
                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.RenderPipelineAsset,
                    active,
                    $"Active pipeline: {active.GetType().Name}"));
            }

            return results;
        }

        public static List<HDRPObjectEntry> ScanSceneComponents()
        {
            var results = new List<HDRPObjectEntry>();
            foreach (var scene in GetOpenScenes())
            {
                foreach (var root in scene.GetRootGameObjects())
                {
                    foreach (var component in root.GetComponentsInChildren<Component>(true))
                    {
                        if (component == null)
                            continue;

                        var type = component.GetType();
                        if (!IsHdrpType(type))
                            continue;

                        results.Add(new HDRPObjectEntry(
                            HDRPObjectKind.SceneComponent,
                            component,
                            $"Scene: {scene.name} / {GetHierarchyPath(component.transform)}"));
                    }
                }
            }

            return results;
        }

        public static List<HDRPObjectEntry> ScanQualitySettings()
        {
            var results = new List<HDRPObjectEntry>();
            var qualityNames = QualitySettings.names;
            for (var i = 0; i < qualityNames.Length; i++)
            {
                var pipeline = QualitySettings.GetRenderPipelineAssetAt(i);
                if (pipeline == null || !IsHdrpType(pipeline.GetType()))
                    continue;

                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.QualitySettings,
                    pipeline,
                    $"Quality level: {qualityNames[i]}"));
            }

            return results;
        }

        public static bool IsHdrpShader(Shader shader)
        {
            if (shader == null)
                return false;

            var name = shader.name;
            if (HdrpShaderPrefixes.Any(prefix =>
                    name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
                return true;

            var path = AssetDatabase.GetAssetPath(shader);
            return AssetLooksLikeHdrp(path);
        }

        public static bool IsHdrpType(Type type)
        {
            if (type == null)
                return false;

            var ns = type.Namespace ?? string.Empty;
            if (ns.Contains("HighDefinition", StringComparison.Ordinal) ||
                ns.Contains("HDRP", StringComparison.Ordinal))
                return true;

            return type.Name.StartsWith("HD", StringComparison.Ordinal) &&
                   type.Name.Contains("Additional", StringComparison.Ordinal);
        }

        static string GetHierarchyPath(Transform transform)
        {
            var path = transform.name;
            var current = transform.parent;
            while (current != null)
            {
                path = $"{current.name}/{path}";
                current = current.parent;
            }

            return path;
        }

        static bool AssetLooksLikeHdrp(string assetPath)
        {
            if (string.IsNullOrEmpty(assetPath))
                return false;

            if (HdrpAssetCache.TryGetValue(assetPath, out var cached))
                return cached;

            var looksLikeHdrp =
                assetPath.Contains("/HDRP", StringComparison.OrdinalIgnoreCase) ||
                assetPath.Contains("HighDefinition", StringComparison.OrdinalIgnoreCase);

            var fullPath = ToFullAssetPath(assetPath);
            if (!looksLikeHdrp && File.Exists(fullPath))
            {
                try
                {
                    var text = File.ReadAllText(fullPath);
                    looksLikeHdrp =
                        text.Contains("UnityEditor.Rendering.HighDefinition", StringComparison.Ordinal) ||
                        text.Contains("UnityEngine.Rendering.HighDefinition", StringComparison.Ordinal) ||
                        text.Contains("HDTarget", StringComparison.Ordinal) ||
                        text.Contains("HDLitSubTarget", StringComparison.Ordinal) ||
                        text.Contains("TransparentDepthPrepass", StringComparison.Ordinal) ||
                        text.Contains("TransparentDepthPostpass", StringComparison.Ordinal) ||
                        text.Contains("RayTracingPrepass", StringComparison.Ordinal) ||
                        text.Contains("_DISABLE_SSR_TRANSPARENT", StringComparison.Ordinal) ||
                        text.Contains("_AddPrecomputedVelocity", StringComparison.Ordinal) ||
                        text.Contains("HDRP", StringComparison.OrdinalIgnoreCase);
                }
                catch (IOException)
                {
                    looksLikeHdrp = false;
                }
                catch (UnauthorizedAccessException)
                {
                    looksLikeHdrp = false;
                }
            }

            HdrpAssetCache[assetPath] = looksLikeHdrp;
            return looksLikeHdrp;
        }

        static string ToFullAssetPath(string assetPath)
        {
            if (Path.IsPathRooted(assetPath))
                return assetPath;

            var projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projectRoot, assetPath);
        }

        static string GetShaderDisplayName(Material material)
        {
            if (material == null)
                return "(missing material)";

            return material.shader != null ? material.shader.name : "(missing shader)";
        }

        static IEnumerable<Scene> GetOpenScenes()
        {
            for (var i = 0; i < SceneManager.sceneCount; i++)
            {
                var scene = SceneManager.GetSceneAt(i);
                if (scene.IsValid() && scene.isLoaded)
                    yield return scene;
            }
        }
    }
}
