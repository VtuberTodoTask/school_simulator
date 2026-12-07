# AcademyLife 学園生活手帳

2校60人の学園都市に入学し、1週間の過ごし方を決めながら卒業までの156週を遊ぶWindows用プロトタイプです。v0.3の週間手帳では、その週の出来事、能力や交友の変化、学内・対校ニュースを一緒に読めます。入学の日に隣に座った相手や選んだ返事は、後の出来事や卒業アルバムに残ります。

## 起動

Windows x64に .NET 10 SDK を用意し、このディレクトリで実行してください。初回ビルドでNuGetパッケージを復元します。

```powershell
dotnet build
dotnet run --project src/AcademyLife.Client
```

「新しく入学する」から氏名欄をクリックし、Windowsの入力欄で名前を確定します。日本語IMEと貼り付けに対応します。性別を選んで「入学する」を押してください。

- **週間方針**　5項目に合計10ポイントを配分します。次の週にも配分を引き継ぎます。手帳の能力欄・交友欄には現在値と週の増減を表示します。出来事のない週にも授業や休養の成果が残ります。
- **週間ログ**　Lv.0は結果をログに記録し、Lv.1は同じ欄に短い本文も表示します。タイトルを押すと、過去の接点、本文、会話、結果、変化前後の値と原因を読み返せます。「前週」「次週」で週を選べます。Lv.2と重大なLv.3は専用画面で読みます。
- **進行**　手動では「今すぐ進む」で週や場面を送ります。自動の通常週は4秒、高速は1秒です。専用画面は文章量と結果を読む時間に応じて進みます。スキップは選択までまとめて処理します。どのモードでも回答は本人が選び、回答後は元のモードで続きます。
- **時間の調整**　画面下部に残り秒数と進行バー、操作待ちの理由が表示されます。「一時停止」「再開」「今すぐ進む」が使えます。「速度設定」で通常・高速それぞれの週待機、文字数／秒、イベントの最短秒数、結果の追加秒数を変更できます。
- **観察**　「施設」は放課後の最終活動枠の様子、「交友」は本人の感情と交流履歴、「競技記録」は自分が出場した試合・戦闘を表示します。一覧の上でマウスホイールを動かすとスクロールできます。「デバッグ」には配役・真相のネタバレがあります。
- **保存**　「保存」または「保存して表紙へ」で現在の1枠に保存します。重要イベントの回答待ちでも保存できます。ウィンドウを閉じる前に保存してください。新しい周回で保存すると途中記録を更新します。
- **卒業**　156週で卒業アルバムを自動保存します。各年から最大8件の思い出を、当時の登場人物・会話・選択とともに収録します。真相表示は任意です。

標準の保存先は `%LOCALAPPDATA%\AcademyLife` です。途中記録は `current.json`、卒業記録は `album\`、進行速度の設定は `playback.json` にあります。検証用に環境変数 `ACADEMYLIFE_DATA_DIR` で別のディレクトリを指定できます。Headlessはプレイ用のセーブやアルバムを更新しません。

## Headlessとテスト

```powershell
dotnet test
dotnet run -c Release --project src/AcademyLife.Headless -- --seed 42 --runs 100 --policy balanced --output report.json
dotnet run -c Release --project src/AcademyLife.Headless -- --seed 42 --runs 100 --policy training --output training.csv
dotnet run -c Release --project src/AcademyLife.Headless -- --seed 42 --policy balanced --diary diary.md --output report.json
```

`--runs` は正の周回数で、seedを1ずつ増やします。方針は `balanced`（各2点）と `study`、`training`、`social`、`organization`、`rest`（指定分野6点、ほかは各1点）です。出力先の拡張子でJSONかCSVを選びます。省略するとJSONを標準出力します。

各行にseed、方針、世界、配役、週数、16能力の成長量、本人の交際経験と交流回数、最終所属・役職、世界全体の試合数・戦闘数・負傷延べ人数、結末、主人公IDを記録します。進行の指標はイベント総数（`eventCount`）、通常閲覧での専用画面遷移数（`dedicatedScreens`）、選択による停止数（`choiceStops`）、イベントのない週数（`emptyWeeks`）です。JSONには分類別件数、実行秒数、配役別件数も含みます。能力配列の順序は `data/campus.json` の `skills` に対応します。`--diary` は各イベントの実際の変化量と原因を含む手帳全文をMarkdownで出力します。

同じ周回を画面で追うには、例えば次のように起動します。

```powershell
dotnet run --project src/AcademyLife.Client -- --seed 51
```

Headlessの氏名は「検証生」、性別は「その他」で、重要選択は常に先頭を選びます。同じseed・方針・回答で結果を再現できます。標準方針ではseed 42がモブ、47が友人、51が主人公です。

## 構成と資料

| 場所 | 内容 |
|---|---|
| `src/AcademyLife.Core` | 人物生成、週進行、交流、組織、戦闘、シナリオ、保存 |
| `src/AcademyLife.Client` | Raylibによる日本語GUI、Windowsの氏名入力欄 |
| `src/AcademyLife.Headless` | 同じCoreを使った連続実行と集計 |
| `tests/AcademyLife.Tests` | xUnitによる再現性・世代交代・イベント・保存の回帰テスト |
| `data/` | 学園、外見、名前、組織、生活係数、シナリオとイベント文 |
| `assets/` | BIZ UDゴシック Regularと同梱ライセンス |

日本語フォントはビルド時に出力へコピーされます。欠落時は起動時にファイル名を表示します。配布時はフォントとOFLを一緒に含めてください。[フォント配布元](https://github.com/google/fonts/tree/main/ofl/bizudgothic)・[ライセンス](assets/OFL.txt)

[v0.3のWindows操作検証と300周の集計](docs/progress-v03.md)・[v0.2の検証と3経路のプレイ記録](docs/events-v02.md)・[初版の仕様](doc/ai/SPEC.md)・[v0.1の設計記録](docs/decisions.md)・[v0.1の検証記録](docs/verification.md)
