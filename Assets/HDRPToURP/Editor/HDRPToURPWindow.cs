using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.UIElements;

namespace HDRPToURP.Editor
{
    public sealed class HDRPToURPWindow : EditorWindow
    {
        const string WindowTitle = "HDRP to URP";
        const string UxmlPath = "Assets/HDRPToURP/Editor/UI/HDRPToURPWindow.uxml";

        ObjectField _urpAssetField;
        Label _summaryLabel;
        Label _logLabel;
        VisualElement _resultsList;
        Button _scanButton;
        Button _convertButton;

        List<HDRPObjectEntry> _entries = new();

        [MenuItem("Tools/HDRP to URP", false, 2000)]
        public static void OpenScanAndConvert()
        {
            var window = GetWindow<HDRPToURPWindow>(utility: false, title: WindowTitle, focus: true);
            window.minSize = new Vector2(520f, 420f);
            window.Show();
            window.TryConvertWithDialog();
        }

        void CreateGUI()
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
            if (uxml == null)
            {
                rootVisualElement.Add(new Label($"UI が見つかりません: {UxmlPath}"));
                return;
            }

            uxml.CloneTree(rootVisualElement);

            _urpAssetField = rootVisualElement.Q<ObjectField>("urp-asset-field");
            _summaryLabel = rootVisualElement.Q<Label>("summary-label");
            _logLabel = rootVisualElement.Q<Label>("log-label");
            _resultsList = rootVisualElement.Q<VisualElement>("results-list");
            _scanButton = rootVisualElement.Q<Button>("scan-button");
            _convertButton = rootVisualElement.Q<Button>("convert-button");

            var defaultUrp = HDRPToURPConverter.FindDefaultUrpAsset();
            if (defaultUrp != null)
                _urpAssetField.value = defaultUrp;

            _scanButton.clicked += Scan;
            _convertButton.clicked += ConvertAll;
        }

        void Scan()
        {
            _entries = HDRPToURPScanner.ScanAll();
            RefreshResultsUi();
            _logLabel.text = string.Empty;
        }

        void ConvertAll() => TryConvertWithDialog();

        void TryConvertWithDialog()
        {
            Scan();

            if (_entries.Count == 0)
            {
                EditorUtility.DisplayDialog(WindowTitle, "変換対象がありません。先にスキャンを実行してください。", "OK");
                return;
            }

            var urpAsset = _urpAssetField?.value as UniversalRenderPipelineAsset;
            if (urpAsset == null)
            {
                var proceed = EditorUtility.DisplayDialog(
                    WindowTitle,
                    "URP Pipeline Asset が未設定です。マテリアル等は変換しますが、パイプライン設定は変更されません。続行しますか？",
                    "続行",
                    "キャンセル");
                if (!proceed)
                    return;
            }

            if (!EditorUtility.DisplayDialog(
                    WindowTitle,
                    $"{_entries.Count} 件の HDRP オブジェクトを URP に変換します。Undo で元に戻せます。続行しますか？",
                    "変換",
                    "キャンセル"))
                return;

            RunConversion(urpAsset);
        }

        void RunConversion(UniversalRenderPipelineAsset urpAsset)
        {
            var report = HDRPToURPConverter.ConvertAll(_entries, urpAsset);
            if (_logLabel != null)
                _logLabel.text = string.Join("\n", report.Messages);
            if (_summaryLabel != null)
            {
                _summaryLabel.text =
                    $"変換完了 — 成功: {report.ConvertedCount} / 失敗: {report.FailedCount} / スキップ: {report.SkippedCount}";
            }

            Scan();
            ShowNotification(new GUIContent("HDRP → URP 変換が完了しました"));
        }

        void RefreshResultsUi()
        {
            _resultsList.Clear();

            if (_entries.Count == 0)
            {
                _summaryLabel.text = "HDRP オブジェクトは見つかりませんでした。";
                return;
            }

            _summaryLabel.text = $"検出: {_entries.Count} 件";
            foreach (var entry in _entries)
            {
                var row = new VisualElement { name = "result-row" };
                row.AddToClassList("result-row");

                row.Add(new Label(entry.Kind.ToString()) { name = "result-kind" });
                row.userData = entry;

                var nameLabel = new Label(entry.DisplayName) { name = "result-name" };
                nameLabel.AddManipulator(new Clickable(() => PingTarget(entry.Target)));
                row.Add(nameLabel);

                var pathLabel = new Label(GetShortPath(entry.AssetPath)) { name = "result-path" };
                row.Add(pathLabel);

                _resultsList.Add(row);
            }
        }

        static void PingTarget(Object target)
        {
            if (target == null)
                return;

            EditorGUIUtility.PingObject(target);
            Selection.activeObject = target;
        }

        static string GetShortPath(string path)
        {
            if (string.IsNullOrEmpty(path))
                return "(scene / settings)";

            return Path.GetFileName(path);
        }
    }
}
