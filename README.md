# HDRP to URP

現在開いているシーンで使われている HDRP 関連アセット・コンポーネントを検出し、URP へ一括変換します。

## 必要環境

- Unity 2022.3 以降（URP パッケージ推奨）

## 使い方

1. URPパッケージ (`com.unity.render-pipelines.universal`) を Unity プロジェクトにインストールします。
2. `Assets/HDRPToURP` を Unity プロジェクトに配置します。
3. メニュー **Tools → HDRP to URP** を開きます。
4. ウィンドウが現在開いているシーンをスキャンし、検出結果を一覧表示します。
5. **すべて URP に変換** をクリックします。

## 変換対象

| 種類 | 処理内容 |
|------|----------|
| Material | HDRP シェーダーを URP Lit / Unlit 等へ差し替え、テクスチャ・色プロパティをマッピング |
| VolumeProfile | HDRP Volume コンポーネントを削除（URP 用は手動追加が必要） |
| RenderPipelineAsset | シーン限定実行では対象外 |
| QualitySettings | シーン限定実行では対象外 |
| SceneComponent | `HDAdditional*` 等の HDRP コンポーネントを削除し、必要に応じて `UniversalAdditional*` を追加 |

## 注意

- Volume の見た目（Bloom、Exposure 等）は自動では再現されません。URP Volume で再設定してください。
- カスタム HDRP シェーダーは `Universal Render Pipeline/Lit` にフォールバックします。見た目の確認が必要です。
- スキャン・変換対象は現在ロードされているシーンだけです。プロジェクト内の未ロードシーンは開き直しません。
- マテリアルや VolumeProfile はアセットを直接更新するため、同じアセットを別シーンでも共有している場合は共有先にも変更が反映されます。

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
