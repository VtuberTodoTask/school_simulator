# v0.8　ADVイベント執筆ガイド

## どこを編集するか

- 既存の会話、地の文、表示条件を直すときは [data/adv](../data/adv) の JSON を編集する。[life.json](../data/adv/life.json) は幼少期・育成・模擬戦、[characters.json](../data/adv/characters.json) は人物、[coup.json](../data/adv/coup.json) は重大事件と卒業の台本。
- 新しいイベント ID を作るときは、その話を試す時点を Core の `Campaign` にも指定する。JSON を置くと定義として読み込まれる。実際に発生するのは、Core がその ID で `Narrate` を呼び、前提と条件を満たしたとき。
- 能力、交友、報酬、選択の可否や結果は Core が確定する。台本は発生時点の公開情報を使って経緯を伝える。事件の判定や介入名を調べるファイルは [data/coup.json](../data/coup.json)。同名の ADV 台本と役割が異なる。

## まず二話の会話を追加する

以下は「借りたノートを、後日同じ相手に返す」という追加例。サンプルの ID は本編には登録していない。

### 1. 台本を書く

`data/adv/notebook.json` を UTF-8 で作成する。最上位は一話だけのときも配列。ファイル直下の各要素が一話、`scenes` の各要素が一つの台詞または地の文になる。

```json
[
  {
    "id": "char.borrowNote",
    "title": "余白の大きなノート",
    "category": "キャラクター",
    "importance": 2,
    "background": "放課後の教室",
    "summary": "{peer}に授業のノートを借りた。",
    "roles": ["player", "peer"],
    "when": ["stage=0", "meetings>=1"],
    "maxCount": 1,
    "scenes": [
      {"id":"open", "text":"机の隅に、開いたままのノートが置かれた。"},
      {"id":"offer", "speaker":"peer", "text":"黒板の最後の行、写せた？　よかったら、これ持っていって。"},
      {"id":"accept", "speaker":"player", "expression":"笑顔", "text":"ありがとう。余白のところに、星がいっぱい描いてあるね。"}
    ]
  },
  {
    "id": "char.returnNote",
    "title": "星の数",
    "category": "キャラクター",
    "importance": 2,
    "background": "図書館の窓際",
    "summary": "{peer}にノートを返し、星の意味を聞いた。",
    "roles": ["player", "peer"],
    "requires": "char.borrowNote",
    "maxCount": 1,
    "scenes": [
      {"id":"memory", "text":"{past}　今日はそれを返しに来た。"},
      {"id":"stars", "speaker":"peer", "text":"あとで質問しようと思った行に、一つずつ星をつけてるんだ。"},
      {"id":"pair", "when":["trust>=8"], "speaker":"player", "text":"ここと、ここ。二つだけ、一緒に考えてもいい？"},
      {"id":"first", "when":["trust<8"], "speaker":"player", "text":"じゃあ、一番上の星から聞いてみてもいい？"}
    ]
  }
]
```

### 2. 発生を試す場所を決める

[CharacterStories.cs](../src/AcademyLife.Core/CharacterStories.cs) の `CharacterPeriod()` で、既存の混雑回避と事件中の処理を通った後、`int? guide = StoryPeer("char.meet");` の直前に次の例を入れる。この位置では今期の接触相手 `contact` が確定している。

```csharp
if (World.Story.Stage == 0)
{
    if (Talk("char.returnNote", StoryPeer("char.borrowNote"))) return;
    if (Talk("char.borrowNote", contact.To)) return;
}
```

最初は返却相手がいないので、今期に交流した相手から借りる。話が成立すると `return` し、その期の人物イベントの選定を終える。次に通常の会話枠が空いたとき、`StoryPeer` が借りた相手の ID を取り出す。`requires` でも、その相手からノートを借りた記録があることを確かめる。例では前兆までに次の会話枠が来なければ、返却は発生しない。時期をまたぐ話なら返却側の呼び出しを条件の外に置く。

`Talk` は相手を指定する人物イベント向けの補助処理で、同じ ID の人物イベントを一周に一度だけ採用する。複数の相手や複数回を許す場合は `Narrate("イベントID", peerId)` を直接使う。相手が不要な節目なら、例えば入学時の `Narrate("coup.intro")` のように ID だけを渡す。成功時に `true`、発生条件を満たさない場合は `false` を返す。

### 3. 前提と再登場を確かめる

- `requires` は前話の ID 一つ。先に同じ `peer` でその話が発生したことを確認する。両方とも相手指定なしなら `peer` は双方とも空。前話の終了だけで次の話が予約されることはない。
- `{past}` はその相手との直近の概要。`requires` を指定すると、その前話の同じ相手との直近の概要になる。文章をつなげやすいよう、概要にも主語と句点を入れる。
- `past:char.borrowNote=true` は履歴にその ID があるかを調べる。相手を渡したイベントならその相手との履歴だけ、相手なしなら全履歴を検索する。読み飛ばした話も発生済み。既読かどうかの検査には使わない。
- `maxCount` と `cooldown` は同じイベント ID と同じ相手の組ごとに適用する。前者は発生上限で既定は実質無制限、後者は前回の発生から必要な通算期数差で既定は 0。`"cooldown": 2` なら第10期の次は第12期から候補になる。別 ID の前話との間隔を指定したい場合は Core の呼び出し時期で調整する。

## 定義項目

| 一話の項目 | 用途 |
| --- | --- |
| `id` | 全ファイルで一意な識別子。前話参照、既読、履歴の照合に使う。 |
| `title`、`summary`、`background` | 見出し、概要、最初の場所名。空欄不可。変数を使える。 |
| `category`、`importance` | 分類名と正の整数。既存分類は幼少期、育成、キャラクター、戦闘、重大シナリオ、エピローグ。重要度は表示順や発生確率を決めない。 |
| `roles`、`scenes` | 使用する配役名の配列と表示順の場面配列。表示可能な場面を必ず一つ以上残す。 |
| `when`、`requires`、`maxCount`、`cooldown` | 任意。発生条件、前提、正の上限、0 以上の間隔。 |
| `choices` | 既存の選択処理への参照。指定できる二つのイベントは後述。 |

| 一場面の項目 | 用途 |
| --- | --- |
| `id`、`text` | 必須。場面 ID と本文。`id` と `branch` の組は一話内で一意にする。 |
| `speaker` | `roles` に宣言した役名をそのまま指定。省略または空文字で地の文。 |
| `when` | この場面だけの表示条件。成立した場面は配列順にすべて表示される。 |
| `expression`、`icon`、`effect` | 表情名、短い人物アイコン、演出用の印。現在の画面はアイコンに 1～2 文字の文字列を使用できる。省略時も簡易表示する。演出による能力変化はない。 |
| `background` | 表示した場面から場所を変更し、次の指定まで引き継ぐ。非表示の場面では変わらない。 |
| `branch` | 既読を分けるための補助名。省略時は空文字。表示の分岐自体には `when` を使う。 |

既読の照合にはイベント ID、場面 ID、分岐名、話者役と本文の識別値を使う。配役名の差だけなら同じ文として扱い、それ以外の置換値や台詞が変わると未読になる。保存済みの話には発生時の本文が残るため、台本の変更を確認する際は新しい発生分を読む。

## 役名と変数

`"speaker": "peer"` のように話者を指定し、本文では `{peer}` と書くと名前になる。置換される欄は一話の見出し・概要・背景と、場面の本文・背景。利用できる値は発生時点と Core が渡した相手や結果によって変わる。

| 役名 | 配役が決まる時点 |
| --- | --- |
| `player` | 本人。名前の置換や発言に使うときは他の役と同様に `roles` に宣言する。 |
| `peer` | `Narrate` や `Talk` に渡した相手。関係値の向きはこの相手が基準。 |
| `council`、`discipline` | 入学後の生徒会・風紀委員会から一人ずつ。本人が唯一の構成員なら本人になる。 |
| `close` | 最初にこの役を使った時点で本人からの信頼が最も高い他の生徒。以後は最初の配役を維持する。 |
| `buddy` | バディ成立後。未成立の周回もあるため `hasBuddy=true` の場面で使う。 |
| `hero`、`friend` | 事件が実際に発生した場合の主人公と友人。未然防止を含む話では `encountered=true` を条件にする。 |

一人が複数の役を兼ねる場合がある。例えば `close` と `buddy` を併用するなら、別々の発言者として扱う前に `sameCloseBuddy=false` を確認する。バディと事件の友人役は別々に選ばれる。

### 使用できる主な値

| 範囲 | 変数と意味 |
| --- | --- |
| 基本 | `period` は出生からの通算期。`school`、`org`、`alignment` は学園名、本人の所属名、アライメント。`role` は未定・主人公・友人・モブ。`hasBuddy` と `encountered` は真偽値。 |
| 成長 | `gift`、`giftId`、`rank` は本人の超常性名、ID、段階。発覚前は順に「未発覚」、空文字、空文字。`bestStat` と `bestValue` は最も高い能力名と値。`skills` は技能一覧、未習得なら「なし」。`skill:research` のように [技能 ID](../data/skills.json) を指定すると段階の数値、未習得なら 0。 |
| 実績 | `matches` は模擬戦数、`fields` は実戦数、`wins` は両方の勝利数。`involvement` は不介入を除く介入回数。 |
| 相手あり | `trust`、`love`、`hostility`、`dislike`、`meetings` は本人から相手への信頼、恋愛、敵意、嫌悪、交流回数。`reverseTrust`、`reverseLove` は相手から本人への値。`past` は前述の概要。 |
| 相手の特徴 | `peerOrg`、`peerStance`、`peerCuriosity`、`peerDiscipline`、`peerAmbition`、`peerSociability` は所属、立場、好奇心、規律、野心、社交性。`peerGoal` は `char.future`、`peerBest` は `char.best` でのみ設定。`peerGift` は `char.gift` またはその相手と同話を経験した後に設定される。 |
| 事件の立場 | `stage` は 0 が前兆前、1 が前兆、2 が発生中、3 が解決済み。本人の `stance` は未表明・改革強硬派・現体制支持派・仲介派。`buddyStance` はバディ成立時のみ。`closeStance` と `sameCloseBuddy` は `close` を配役した話のみ。 |
| 前兆以降 | `briefing` は所属別の知らせ。`round` は完了した介入数で、`coup.decision` だけ次の回を示す。`route` は直近の選択 ID で、初回の選択前は空文字。`hasPrevious` と `previous` は直近の影響の有無と文章。 |
| 介入・決着 | `problem` は事件発生中の課題。`result` は `coup.result` での確定報告。実戦の場合は通路の状況と味方の負傷人数を示す。`ending` と `aftermath` は解決後の世界の結末と説明。 |
| 戦闘結果あり | `outcome` は勝利・敗北・引き分け。`hits`、`supports`、`recovery` は本人の命中、支援、療養。戦闘後に `battle` 引数で結果を渡した話だけで使う。 |
| 卒業後 | `personal` は確定した個人の結末。`career` は `love`、`buddy`、`research`、`defense`、`aid`、`athlete`、`service`、`peace` のいずれか。 |
| 個別の呼び出し | `sceneTitle`、`detail` は育成などの見出しと説明。幼少期の `memory` は出来事の ID。回答後の `choice`、`trait`、`skill` は選んだ項目の表示名、特性、伸びる能力名。これらは各呼び出しの `facts` に含まれるときに使える。 |

### 条件式

`when` は文字列の配列で、左から順に判定し、すべて成立した場合に採用する。数値には `=`、`!=`、`<`、`<=`、`>`、`>=`、文字列と真偽値には `=`、`!=` を使う。右辺は固定値。式内に余分な空白や変数置換の波括弧は入れない。数値の小数点は半角ピリオド、真偽値は `true` と `false`。OR が必要なら場面を分け、重複表示に注意する。

- `["trust>=12", "reverseTrust>=8", "past:char.worry=true"]` は、同じ相手との相談を経験し、双方の信頼が条件を満たしたとき。
- `["hasBuddy=true", "buddyStance=仲介派"]` は、成立済みのバディが仲介派のとき。未確定かもしれない変数は存在を保証する条件の後ろに置く。
- `["round=2", "route=evidence"]` を `coup.decision` で使うと、第 1 回で調査した場合の第 2 回の導入になる。`coup.result` では第 2 回自体の調査結果になる。

### 選択と結果のつなぎ方

`choices` は Core にある選択処理を参照する。次の二つ以外のイベントでは省略する。

| イベント | `choices` の指定 | 結果の反映先 |
| --- | --- | --- |
| `childhood.choice` | `["childhood"]` | [prologue.json](../data/prologue.json) の候補を使い、回答後の `childhood.result` で `memory` と `choice` によって台詞を分ける。 |
| `coup.decision` | `["field","rescue","evidence","calm","accord","observe"]` | [coup.json](../data/coup.json) の順序と一致させる。選択後は `coup.result` で `route` や `round` を参照。実戦の場合は `coup.field` と戦闘を挟み、勝敗が確定してから結果を描く。 |

選択を待つ前に `summary` に判断材料を入れておく。本文を全て飛ばしても読み取れるよう、前回の影響と現在の課題を短くまとめる。履歴の回答 ID と確定結果は Core の `RememberAnswer` が記録する。新しい選択の種類を増やす場合は、Core の判定・回答待ち・結果反映、定義検査、Client の入力と Headless の選択処理も追加する。

## 検査と通し読み

リポジトリのルートで .NET 10 SDK を使う。Core のビルド時に `data/adv/*.json` が実行先へコピーされる。編集後は再ビルドしてプロセスを起動し直す。サブフォルダーは自動読込の対象外。

```powershell
dotnet test tests/AcademyLife.Tests/AcademyLife.Tests.csproj -c Release
New-Item -ItemType Directory -Force -Path artifacts/authoring | Out-Null
dotnet run --project src/AcademyLife.Headless -c Release -- --seed 99 --runs 1 --policy combat --output artifacts/authoring/run.json --transcript artifacts/authoring/story.md
```

`story.md` は発生順の本文と選んだ行動、`run.json` は育成結果の集計。Headless は幼少期に先頭の選択肢を選び、介入では育成方針に対応する行動が使えなければ不介入になる。別の経路を読むときは `--seed 33 --policy knowledge` などに変え、出力名を分ける。既存の経路テストは [StoryTests.cs](../tests/AcademyLife.Tests/StoryTests.cs) と [CharacterStoryTests.cs](../tests/AcademyLife.Tests/CharacterStoryTests.cs) を参照。

1. **読込時**　[StoryText.cs](../src/AcademyLife.Core/StoryText.cs) の `StoryBook` が未知の JSON 項目、ID 重複、未登録の変数・役・前提、循環、条件式の不備、選択肢の参照先と順序などを確認する。すべての文字列条件の右辺を列挙検査するわけではない。所属・立場・進路などの列挙値は読込時に照合する。アライメントや自由記述の値は執筆時にも実値と照合する。
2. **発生時**　[CampaignStories.cs](../src/AcademyLife.Core/CampaignStories.cs) の `Cast` と `Capture` で値が入る時期を確認する。定義上存在する変数でも、値がまだないと展開時に失敗する。話者が未登場の場合や全場面が条件で消えた場合も失敗する。条件なしの導入を置くと書き分けを追加しやすい。
3. **通し読み**　台本に追加した見出しが出るか、前話と同じ相手か、回答・勝敗・所属が次の台詞に反映されたかを追う。バディ不成立、未然防止、実戦敗北など、出なかった条件も個別のテストや別の周回で確認する。
4. **画面**　長い台詞の改ページ、スキップ後の選択概要、途中保存からの再開、履歴での回答表示を確認する。発生や数値変化を変更していない場合は、同じシード・育成方針・選択で読了とスキップの結果も比較する。
