using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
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

        public static List<HDRPObjectEntry> ScanAll()
        {
            var results = new List<HDRPObjectEntry>();
            results.AddRange(ScanMaterials());
            results.AddRange(ScanVolumeProfiles());
            results.AddRange(ScanRenderPipelineAssets());
            results.AddRange(ScanSceneComponents());
            results.AddRange(ScanQualitySettings());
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
                if (material == null || material.shader == null)
                    continue;

                if (!IsHdrpShader(material.shader))
                    continue;

                results.Add(new HDRPObjectEntry(
                    HDRPObjectKind.Material,
                    material,
                    $"Shader: {material.shader.name}"));
            }

            return results;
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
            var sceneGuids = AssetDatabase.FindAssets("t:Scene");
            var previousSceneSetup = EditorSceneManagerSetup.GetSceneManagerSetup();

            try
            {
                foreach (var guid in sceneGuids)
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    var roots = scene.GetRootGameObjects();
                    foreach (var root in roots)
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
            }
            finally
            {
                if (previousSceneSetup != null && previousSceneSetup.Length > 0)
                    EditorSceneManagerSetup.RestoreSceneManagerSetup(previousSceneSetup);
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
            return HdrpShaderPrefixes.Any(prefix =>
                name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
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
    }
}
