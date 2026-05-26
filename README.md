# HDRP to URP

プロジェクト内の HDRP 関連アセット・コンポーネントを検出し、URP へ一括変換します。

## 必要環境

- Unity 2022.3 以降（URP パッケージ推奨）

## 使い方

1. URPパッケージ (`com.unity.render-pipelines.universal`) を Unity プロジェクトにインストールします。
2. `Assets/HDRPToURP` を Unity プロジェクトに配置します。
3. メニュー **Tools → HDRP to URP** を開きます。
4. ウィンドウが自動でスキャンし、検出結果を一覧表示します。
5. **URP Pipeline Asset** に切り替え先の URP アセットを指定します（未設定でもマテリアル変換は可能）。
6. **すべて URP に変換** をクリックします。

## 変換対象

| 種類 | 処理内容 |
|------|----------|
| Material | HDRP シェーダーを URP Lit / Unlit 等へ差し替え、テクスチャ・色プロパティをマッピング |
| VolumeProfile | HDRP Volume コンポーネントを削除（URP 用は手動追加が必要） |
| RenderPipelineAsset | Graphics Settings を指定した URP アセットへ変更 |
| QualitySettings | 各 Quality レベルのパイプラインを URP に変更 |
| SceneComponent | `HDAdditional*` 等の HDRP コンポーネントを削除し、必要に応じて `UniversalAdditional*` を追加 |

## 注意

- Volume の見た目（Bloom、Exposure 等）は自動では再現されません。URP Volume で再設定してください。
- カスタム HDRP シェーダーは `Universal Render Pipeline/Lit` にフォールバックします。見た目の確認が必要です。
- シーン内コンポーネントの検出のため、スキャン時に全シーンを一時的に開きます。未保存の変更がある場合は先に保存してください。

## 構成

```
Assets/HDRPToURP/Editor/
  HDRPToURPWindow.cs          # UI Toolkit ウィンドウ
  HDRPToURPScanner.cs         # HDRP オブジェクト検出
  HDRPToURPMaterialMapper.cs  # マテリアル変換
  HDRPToURPConverter.cs       # 一括変換オーケストレーション
  UI/HDRPToURPWindow.uxml
  UI/HDRPToURPWindow.uss
```
