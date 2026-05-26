using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace HDRPToURP.Editor
{
    public sealed class HDRPToURPWindow : EditorWindow
    {
        const string WindowTitle = "HDRP to URP";

        Label _summaryLabel;
        Label _logLabel;
        VisualElement _resultsList;
        Button _scanButton;
        Button _convertButton;
        DropdownField _materialTargetDropdown;

        List<HDRPObjectEntry> _entries = new();

        [MenuItem("Tools/HDRP to URP", false, 2000)]
        public static void OpenScanAndConvert()
        {
            var window = GetWindow<HDRPToURPWindow>(utility: false, title: WindowTitle, focus: true);
            window.minSize = new Vector2(520f, 420f);
            window.Show();
            EditorApplication.delayCall += () =>
            {
                if (window != null)
                    window.Scan();
            };
        }

        void CreateGUI()
        {
            var uxmlPath = GetUxmlPath();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(uxmlPath);
            if (uxml == null)
            {
                rootVisualElement.Add(new Label($"UI が見つかりません: {uxmlPath}"));
                return;
            }

            uxml.CloneTree(rootVisualElement);

            _summaryLabel = rootVisualElement.Q<Label>("summary-label");
            _logLabel = rootVisualElement.Q<Label>("log-label");
            _resultsList = rootVisualElement.Q<VisualElement>("results-list");
            _scanButton = rootVisualElement.Q<Button>("scan-button");
            _convertButton = rootVisualElement.Q<Button>("convert-button");
            _materialTargetDropdown = rootVisualElement.Q<DropdownField>("material-target-dropdown");

            if (_summaryLabel == null || _logLabel == null || _resultsList == null ||
                _scanButton == null || _convertButton == null || _materialTargetDropdown == null)
            {
                rootVisualElement.Add(new Label("UI 要素の取得に失敗しました。UXML の name 属性を確認してください。"));
                return;
            }

            _materialTargetDropdown.choices = new List<string>
            {
                "デフォルト（LitはLit、UnlitはUnlit）",
                "強制的に Lit",
                "強制的に Unlit"
            };
            _materialTargetDropdown.index = 0;
            _scanButton.clicked += Scan;
            _convertButton.clicked += ConvertAll;
        }

        void Scan()
        {
            _entries = HDRPToURPScanner.ScanAll();
            if (IsUiReady())
            {
                RefreshResultsUi();
                _logLabel.text = string.Empty;
            }
        }

        void ConvertAll() => TryConvertWithDialog();

        void TryConvertWithDialog()
        {
            Scan();

            if (_entries.Count == 0)
            {
                EditorUtility.DisplayDialog(
                    WindowTitle,
                    "現在開いているシーン内に変換対象の HDRP オブジェクトは見つかりませんでした。対象シーンがロードされているか、検出結果一覧を確認してください。",
                    "OK");
                return;
            }

            if (!EditorUtility.DisplayDialog(
                    WindowTitle,
                    $"現在開いているシーンの HDRP オブジェクト {_entries.Count} 件を URP に変換します。Undo で元に戻せます。続行しますか？",
                    "変換",
                    "キャンセル"))
                return;

            RunConversion();
        }

        void RunConversion()
        {
            var report = HDRPToURPConverter.ConvertAll(_entries, null, GetMaterialTargetMode());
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
            if (!IsUiReady())
                return;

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
                row.tooltip = "クリックして対象を選択";
                row.AddManipulator(new Clickable(() => PingTarget(entry.Target)));

                row.Add(new Label(entry.Kind.ToString()) { name = "result-kind" });
                row.userData = entry;

                var nameLabel = new Label(entry.DisplayName) { name = "result-name" };
                row.Add(nameLabel);

                var pathLabel = new Label(GetShortPath(entry.AssetPath)) { name = "result-path" };
                row.Add(pathLabel);

                _resultsList.Add(row);
            }
        }

        bool IsUiReady() =>
            _summaryLabel != null &&
            _logLabel != null &&
            _resultsList != null;

        HDRPToURPMaterialTargetMode GetMaterialTargetMode()
        {
            if (_materialTargetDropdown == null)
                return HDRPToURPMaterialTargetMode.Default;

            return _materialTargetDropdown.index switch
            {
                1 => HDRPToURPMaterialTargetMode.ForceLit,
                2 => HDRPToURPMaterialTargetMode.ForceUnlit,
                _ => HDRPToURPMaterialTargetMode.Default
            };
        }

        string GetUxmlPath()
        {
            var script = MonoScript.FromScriptableObject(this);
            var scriptPath = AssetDatabase.GetAssetPath(script);

            if (string.IsNullOrEmpty(scriptPath))
                return "Assets/HDRPToURP/Editor/UI/HDRPToURPWindow.uxml";

            var editorFolder = Path.GetDirectoryName(scriptPath);
            return $"{editorFolder}/UI/HDRPToURPWindow.uxml";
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
