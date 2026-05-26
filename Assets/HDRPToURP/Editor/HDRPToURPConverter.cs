using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace HDRPToURP.Editor
{
    public sealed class HDRPToURPConversionReport
    {
        public int ConvertedCount { get; set; }
        public int SkippedCount { get; set; }
        public int FailedCount { get; set; }
        public List<string> Messages { get; } = new();
    }

    public static class HDRPToURPConverter
    {
        public static HDRPToURPConversionReport ConvertAll(
            IReadOnlyList<HDRPObjectEntry> entries,
            UniversalRenderPipelineAsset urpAsset) =>
            ConvertAll(entries, urpAsset, HDRPToURPMaterialTargetMode.Default);

        public static HDRPToURPConversionReport ConvertAll(
            IReadOnlyList<HDRPObjectEntry> entries,
            UniversalRenderPipelineAsset urpAsset,
            HDRPToURPMaterialTargetMode materialTargetMode)
        {
            var report = new HDRPToURPConversionReport();
            if (entries == null || entries.Count == 0)
            {
                report.Messages.Add("変換対象が見つかりませんでした。");
                return report;
            }

            Undo.IncrementCurrentGroup();
            var undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("HDRP to URP");

            try
            {
                foreach (var entry in entries)
                {
                    if (entry.Target == null)
                    {
                        report.SkippedCount++;
                        continue;
                    }

                    var success = entry.Kind switch
                    {
                        HDRPObjectKind.Material => ConvertMaterial(entry, materialTargetMode, report),
                        HDRPObjectKind.VolumeProfile => ConvertVolumeProfile(entry, report),
                        HDRPObjectKind.RenderPipelineAsset => ConvertPipelineAsset(entry, urpAsset, report),
                        HDRPObjectKind.SceneComponent => ConvertSceneComponent(entry, report),
                        HDRPObjectKind.QualitySettings => ConvertQualityPipeline(entry, urpAsset, report),
                        _ => false
                    };

                    if (success)
                        report.ConvertedCount++;
                    else
                        report.FailedCount++;
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }

            report.Messages.Add(
                $"完了: 変換 {report.ConvertedCount} / 失敗 {report.FailedCount} / スキップ {report.SkippedCount}");
            return report;
        }

        public static UniversalRenderPipelineAsset FindDefaultUrpAsset()
        {
            var guids = AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset");
            if (guids.Length == 0)
                return null;

            var path = AssetDatabase.GUIDToAssetPath(guids[0]);
            return AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(path);
        }

        static bool ConvertMaterial(
            HDRPObjectEntry entry,
            HDRPToURPMaterialTargetMode materialTargetMode,
            HDRPToURPConversionReport report)
        {
            var material = (Material)entry.Target;
            Undo.RecordObject(material, "Convert HDRP Material to URP");
            var success = HDRPToURPMaterialMapper.TryConvert(material, materialTargetMode, out var message);
            if (success)
            {
                EditorUtility.SetDirty(material);
                report.Messages.Add($"[Material] {entry.DisplayName}: {message}");
            }
            else
            {
                report.Messages.Add($"[Material] {entry.DisplayName}: {message}");
            }

            return success;
        }

        static bool ConvertVolumeProfile(HDRPObjectEntry entry, HDRPToURPConversionReport report)
        {
            var profile = (VolumeProfile)entry.Target;
            Undo.RecordObject(profile, "Convert HDRP Volume Profile to URP");

            var removed = 0;
            for (var i = profile.components.Count - 1; i >= 0; i--)
            {
                var component = profile.components[i];
                if (component == null || !HDRPToURPScanner.IsHdrpType(component.GetType()))
                    continue;

                Object.DestroyImmediate(component, true);
                removed++;
            }

            EditorUtility.SetDirty(profile);
            report.Messages.Add($"[Volume] {entry.DisplayName}: HDRP コンポーネント {removed} 件を削除しました。URP 用 Volume は手動で追加してください。");
            return removed > 0;
        }

        static bool ConvertPipelineAsset(
            HDRPObjectEntry entry,
            UniversalRenderPipelineAsset urpAsset,
            HDRPToURPConversionReport report)
        {
            if (urpAsset == null)
            {
                report.Messages.Add($"[Pipeline] {entry.DisplayName}: URP アセットが未指定のためスキップしました。");
                return false;
            }

            AssignUrpToGraphicsSettings(urpAsset, report);
            report.Messages.Add($"[Pipeline] Graphics Settings を URP ({urpAsset.name}) に切り替えました。");
            return true;
        }

        static bool ConvertQualityPipeline(
            HDRPObjectEntry entry,
            UniversalRenderPipelineAsset urpAsset,
            HDRPToURPConversionReport report)
        {
            if (urpAsset == null)
                return false;

            var qualityNames = QualitySettings.names;
            var previousQualityLevel = QualitySettings.GetQualityLevel();
            try
            {
                for (var i = 0; i < qualityNames.Length; i++)
                {
                    var pipeline = QualitySettings.GetRenderPipelineAssetAt(i);
                    if (pipeline != entry.Target)
                        continue;

                    QualitySettings.SetQualityLevel(i, false);
                    QualitySettings.renderPipeline = urpAsset;
                    report.Messages.Add($"[Quality] {qualityNames[i]} を URP に変更しました。");
                    return true;
                }
            }
            finally
            {
                QualitySettings.SetQualityLevel(previousQualityLevel, false);
            }

            return false;
        }

        static bool ConvertSceneComponent(HDRPObjectEntry entry, HDRPToURPConversionReport report)
        {
            var component = (Component)entry.Target;
            if (component == null)
                return false;

            var gameObject = component.gameObject;
            var scene = gameObject.scene;
            var removedName = component.GetType().Name;
            Undo.DestroyObjectImmediate(component);
            EnsureUniversalAdditionalComponents(gameObject, removedName, report);
            EditorSceneManager.MarkSceneDirty(scene);
            report.Messages.Add($"[Scene] {entry.Description}: HDRP コンポーネントを削除しました。");
            return true;
        }

        static void EnsureUniversalAdditionalComponents(
            GameObject gameObject,
            string removedComponentName,
            HDRPToURPConversionReport report)
        {
            if (removedComponentName.Contains("Camera", StringComparison.Ordinal) &&
                gameObject.TryGetComponent<Camera>(out _) &&
                gameObject.GetComponent<UniversalAdditionalCameraData>() == null)
            {
                Undo.AddComponent<UniversalAdditionalCameraData>(gameObject);
                report.Messages.Add($"  + UniversalAdditionalCameraData を追加: {gameObject.name}");
            }

            if (removedComponentName.Contains("Light", StringComparison.Ordinal) &&
                gameObject.TryGetComponent<Light>(out _) &&
                gameObject.GetComponent<UniversalAdditionalLightData>() == null)
            {
                Undo.AddComponent<UniversalAdditionalLightData>(gameObject);
                report.Messages.Add($"  + UniversalAdditionalLightData を追加: {gameObject.name}");
            }
        }

        static void AssignUrpToGraphicsSettings(
            UniversalRenderPipelineAsset urpAsset,
            HDRPToURPConversionReport report)
        {
            if (GraphicsSettings.defaultRenderPipeline == urpAsset)
                return;

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            report.Messages.Add($"Graphics Settings: {urpAsset.name}");
        }
    }
}
