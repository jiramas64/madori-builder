# 間取りビルダー

部屋を図の上に並べると、VRChatのホームワールドができるUnityエディタ拡張です。

**[配布ページから入れる](https://jiramas64.github.io/madori-builder/)**（VCC／ALCOM対応）

![間取り図の編集画面](Website/editor.png)

- 使い方: [Packages/com.madori.builder/README.md](Packages/com.madori.builder/README.md)
- 更新履歴: [CHANGELOG.md](Packages/com.madori.builder/CHANGELOG.md)
- 必要なもの: Unity 2022.3.22f1、VRChat Worlds SDK 3.10.7以上

VCCかALCOMに手で追加するときのURL:

```
https://jiramas64.github.io/madori-builder/index.json
```

## リポジトリの中身

| 場所 | 内容 |
|---|---|
| `Packages/com.madori.builder` | パッケージ本体 |
| `Website` | 配布ページのひな形 |
| `source.json` | 配布元の名前とURL |
| `scripts` | zipと一覧（`index.json`）を作るスクリプト |

## 新しい版を出す

1. `Packages/com.madori.builder/package.json` の `version` を上げ、`CHANGELOG.md` に書く
2. `main` に送る

GitHub Actionsがzipを作ってリリースに置き、配布ページを更新します。`version` を変えなければ、配布ページだけが更新されます。

## ライセンス

ソースコードは [MIT](LICENSE) です。同梱の家具モデルは、Poly HavenがCC0で公開しているものです（[一覧](Packages/com.madori.builder/Models/LICENSE.md)）。
