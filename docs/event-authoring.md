# v0.9　イベント執筆ガイド

## どこを編集するか

- 既存の本文、表示形式、発生条件を直すときは [data/adv](../data/adv) の JSON を編集する。[life.json](../data/adv/life.json) は出生・育成・入学・試合・卒業、[characters.json](../data/adv/characters.json) は人物、[coup.json](../data/adv/coup.json) は重大事件とエピローグの台本。
- 新しいイベント ID を作るときは、その話を試す時点を Core の `Campaign` にも指定する。JSON を置くと定義として読み込まれる。実際に発生するのは、Core がその ID で `Narrate` を呼び、前提と条件を満たしたとき。
- 能力、交友、報酬、選択の可否や結果は Core が確定する。台本は発生時点の公開情報を使って経緯を伝える。事件の判定や介入名を調べるファイルは [data/coup.json](../data/coup.json)。同名の ADV 台本と役割が異なる。

## 出来事に合う形式を選ぶ

一話ごとに `"format": "Simple"` のように指定する。[StoryFormat](../src/AcademyLife.Core/StoryText.cs) の値は次の五つ。省略すると `Adv` になる。分類名や重要度で画面は変わらない。

| `format` | 用途 | 本編の例と書き方 |
| --- | --- | --- |
| `Log` | 日常ログ | `daily.training`。一行で何をしたかが分かるように書く。専用画面は開かない。 |
| `Simple` | 簡易イベント | `talent.discovery`、`childhood.choice`。起きたことと分かったことを 1～3 文程度、原則一画面に納める。 |
| `Adv` | 会話・重要な場面 | `char.meet`、`coup.decision`。一つの発言を一場面にし、必要な状況説明は地の文に置く。 |
| `Milestone` | 人生の節目 | 出生、超常性の発覚と最高ランク到達、進学先決定、入学、所属決定、バディ成立、事件発生、卒業、エピローグ。絵と一緒に、何が決まり何を知ったかを示す。 |
| `Match` | 開始前の確認 | `battle.preview`。編成確定後、模擬戦と実戦に共通の名簿・参加目的・勝利条件・負傷の説明を一画面で見せる。 |

`Log` は表示条件を通った各場面の本文だけを `State.News` に記録する。話者名は自動で付かない。選択肢は指定できず、既読・スキップ・イベント履歴・通し読み用の台本には残らない。`requires`、`past:`、`StoryPeer`、`maxCount`、`cooldown` は `State.Stories` を調べるため、ログの発生を追跡できない。後日談や回数制限が必要な場合は履歴に残る形式を選ぶ。

[StoryView.cs](../src/AcademyLife.Client/StoryView.cs) の本文欄は一ページに `Adv` が 4 行、`Simple` が 6 行、通常の `Milestone` が 8 行。節目は絵の横に文章が入るので幅が狭い。改行は JSON で `\n` と書く。絵と専用画面は [LifeStageView.cs](../src/AcademyLife.Client/LifeStageView.cs) で、節目の絵は `MilestonePicture` がイベント ID と保存された配役・学園から選ぶ。新しい節目に固有の絵を出すときはここにも分岐を足す。

## 学生の会話を書く

- 最初に「どこで、誰が、何に困っているか」を短く示す。たとえば放課後の教室なら「最後の式、写す前に消されちゃった。ノート、借りていい？」で相談が始まる。
- 相手が急いでいれば「いいよ。明日の朝までに返してね」、教えるのが好きなら「いいよ。最後のところ、一緒に解いてみる？」と返せる。性格や親しさは話題、ためらい、冗談、頼み方に反映する。物や動作に毎回特別な意味を持たせる必要はない。
- 委員会の権限や試合の規則は概要や地の文で示す。生徒には「部活が休みになったせいで、大会前に全員で練習できるの、あと一日だよ」といった本人の困り事を話してもらう。その部の休止や大会日程が確かめられる場面に限る。
- 本人の台詞で支持する陣営、恋愛の返事、将来の決意を先に決めない。選択前は「入口が閉まってるなら、救護班はどこから入るの？」のように状況を確かめる発言が使える。選択後は実際の行動や相手の反応を描く。
- 再会、支援、負傷には記録が必要。同じ人との前話は `requires`、同じ試合の参加者や支援実績は [CharacterStories.cs](../src/AcademyLife.Core/CharacterStories.cs) の `CharacterBattle` で確かめる。バディが今の試合に出たかは `hasBuddy` だけでは分からない。

## 二話の会話を追加する

以下は「借りたノートを、後日同じ相手に返す」という追加例。サンプルの ID は本編には登録していない。

### 1. 台本を書く

`data/adv/notebook.json` を UTF-8 で作成する。最上位は一話だけのときも配列。ファイル直下の各要素が一話、`scenes` の各要素が一つの台詞または地の文になる。

```json
[
  {
    "id": "char.borrowNote",
    "title": "数学のノートを借りる",
    "format": "Adv",
    "category": "キャラクター",
    "importance": 2,
    "background": "放課後の教室",
    "summary": "{peer}に授業のノートを借りた。",
    "roles": ["player", "peer"],
    "when": ["stage=0", "meetings>=1"],
    "maxCount": 1,
    "scenes": [
      {"id":"ask", "speaker":"player", "text":"最後の式、写す前に消されちゃった。ノート、借りていい？"},
      {"id":"offer", "speaker":"peer", "text":"いいよ。最後の答えだけ、自信ないけど。"},
      {"id":"accept", "speaker":"player", "expression":"笑顔", "text":"ありがとう。そこは自分でも解いてみるね。"}
    ]
  },
  {
    "id": "char.returnNote",
    "title": "二人の答え",
    "category": "キャラクター",
    "importance": 2,
    "background": "図書館の窓際",
    "summary": "{peer}にノートを返した。最後の問題は二人とも同じ答えだった。",
    "roles": ["player", "peer"],
    "requires": "char.borrowNote",
    "maxCount": 1,
    "scenes": [
      {"id":"memory", "text":"{past}今日は図書館で会えたので、その場で返した。"},
      {"id":"check", "speaker":"peer", "text":"そういえば、最後の問題どうだった？"},
      {"id":"pair", "when":["trust>=8"], "speaker":"player", "text":"同じ答えだったよ。二人そろって間違ってたら笑うけど。"},
      {"id":"first", "when":["trust<8"], "speaker":"player", "text":"同じ答えになったよ。ノート、助かった。ありがとう。"}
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
- `{past}` は `peer` を渡したときだけ使える、その相手との直近の概要。`requires` を指定すると、その前話の同じ相手との直近の概要になる。文章をつなげやすいよう、概要にも主語と句点を入れる。
- `past:char.borrowNote=true` は履歴にその ID があるかを調べる。相手を渡したイベントならその相手との履歴だけ、相手なしなら全履歴を検索する。読み飛ばした話も発生済み。既読かどうかの検査には使わない。
- `maxCount` と `cooldown` は同じイベント ID と同じ相手の組ごとに適用する。前者は発生上限で既定は実質無制限、後者は前回の発生から必要な通算期数差で既定は 0。`"cooldown": 2` なら第10期の次は第12期から候補になる。別 ID の前話との間隔を指定したい場合は Core の呼び出し時期で調整する。

## 定義項目

| 一話の項目 | 用途 |
| --- | --- |
| `id` | 全ファイルで一意な識別子。前話参照、既読、履歴の照合に使う。 |
| `title`、`summary`、`background` | 見出し、概要、最初の場所名。空欄不可。変数を使える。 |
| `format` | 任意。`Adv`、`Simple`、`Milestone`、`Match`、`Log` のいずれか。 |
| `category`、`importance` | 分類名と正の整数。既存分類は日常、幼少期、育成、キャラクター、戦闘、重大シナリオ、卒業、エピローグ。重要度は表示順や発生確率を決めない。 |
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

既読の照合にはイベント ID、場面 ID、分岐名、話者役と本文の識別値を使う。本文の `{peer}` などに入る人物名の差だけなら同じ文として扱う。ほかの置換値や台詞が変わると未読になる。最初に表示する場面では公開概要 `Notes` の内容も照合する。保存済みの話には発生時の本文と表示形式が残るため、台本の変更を確認する際は新しい発生分を読む。

## 知っていることだけを書く

発生時に [CampaignStories.cs](../src/AcademyLife.Core/CampaignStories.cs) の `Capture` が `StoryContext` を作る。`IEventTextProvider.Render` はその複製から本文を組み立てる。固定台本では `FixedEventTextProvider` が変数を展開する。表示、読み飛ばし、履歴の再読で再抽選や成長処理を行わない。過去の場面を現在の能力や最新の配役で書き換えない。

公開状況はセーブ対象の `State.Knowledge` と `Growth.Revealed` に残る。[Discoveries.cs](../src/AcademyLife.Core/Discoveries.cs) と [discovery.json](../data/discovery.json) が発見の時期と経験条件を定める。以下の期数は標準設定。台詞に期数を固定せず、対応するイベントで伝える。

| いつ | 伝えられること |
| --- | --- |
| 出生 `birth` | `{player}` の名前、`{gender}` の性別、`{origin}` の生い立ち、`{birth}` の特別な生い立ち。最後の三つはこの話だけ。 |
| 幼少期の回答 `childhood.result` | 実際に選んだ行動と分かった特性。本人の `alignment` は性格の公開前は「未判明」、配役の `Personality` は `null`。 |
| 超常性の発覚 `growth.gift` | 本人の超常性と発覚のきっかけ。発覚前は `gift` が「未発覚」、`giftId` と `rank` は空文字。 |
| 活動による発見 `talent.discovery` | 第 2 期以降、同じ分野を重点に育成した期が 2 回に達すると、その分野の `activity`（経験）、`discovery`（分野名）、`strength`（現在いちばん高い能力名）、`aptitude`（分野の平均適性による伸びやすさと評価）を使える。 |
| 進学前の検査 `talent.report` | 第 4 期に未発見の分野をまとめて公開。`{detail}` に検査結果が入る。全分野が判明するまで `bestStat` は「未判明」、`bestValue` は未設定。 |
| 進学先決定 `school.decision` | 第 5 期に `school`（学園名）、`culture`（学園紹介）、`schoolId`（文字列の番号）を公開。決定前は `school` が「未判明」で、残り二つは未設定。 |
| 入学 `school.entry` | 学園名と紹介、`{schedule}` に初回の合同授業の予定。所属 `org` はまだ「未定」。 |
| 所属決定 `school.org` | `{org}` が確定。`{detail}` で組織の目的と本人の活動を説明する。無所属も確定した結果の一つ。 |
| 卒業とその後 | `graduation` では卒業したことを伝える。`epilogue` で実際の学園生活を振り返り、学園の結末と本人の進路を描く。 |

得意分野は今の能力、成長適性は伸びやすさを表す。運動会の練習で今いちばん高い能力が判明しても、高い適性や優勝を意味しない。標準的な適性や伸びの遅い分野でも成立する文にする。未発見の適性を示す欄には「？」か「未判明」を使う。数値の上がり方から未発見の適性を推測して台詞に書かない。

### 事件の公開概要と試合の名簿

`Notes` と `Match` は [CampusNotices.cs](../src/AcademyLife.Core/CampusNotices.cs) が用意する `StoryContext` の項目。台本の JSON には追加できず、`{Notes}` や `{Match}` でも参照できない。

- **事件**　`PublicNotes` は `coup.omen` で所属別の知らせと発端、`coup.outbreak` と `coup.decision` で判明した状況、`coup.result` で介入後の友人とバディの立場、`coup.resolution` と `coup.prevented` で確定した結末とその影響を `Notes` に保存する。
- **事件発生の最初の画面**　`coup.outbreak` の見出しには事件名、最初の場面には何が起きたかを 2 行以内の地の文で書く。その下に発端、生徒会、風紀委員会、学園生活、自分の立場、周囲の立場の 6 項目が出る。代表者や身近な生徒は `roles` に `council`、`discipline`、`close`、`buddy` を宣言して配役を渡す。後の場面で登場人物が何を求めて行動しているかを描く。
- **事件履歴**　`IncidentNotes()` は表示中の話までを使う。回答後の選択と介入結果を後で追えるよう、各話の `summary` にその時点で確かめられた変化を書く。次の決着や秘密を先の概要に含めない。未然防止の周回には事件の当事者や実戦の記憶を作らない。
- **模擬戦と実戦**　予定は `NextMatch()` で確認できる。名簿は実際に試合が組まれた後で `PreviewBattle()` が `StoryMatch` を作り、`Narrate` の `match:` 引数で渡す。`IsMatch` が真なら模擬戦、偽なら実戦。`Allies` と `Rivals` は両組の名前の配列。`Reason`、`Purpose`、`Rules`、`Risk` は開催・発生理由、参加目的、勝利条件、負傷の説明。画面はこの情報から直接描く。
- **試合の本文**　`battle.preview` の一場面に `{reason}`、`{purpose}`、`{allies}`、`{rivals}`、`{rules}`、`{risk}` を残す。台本と同時に渡す `facts` の値で、名簿は読点区切り。履歴や Headless の通し読みでも内容を確認できる。試合前の会話は別の話に置く。欠席・中止は `battle.absent` で事情を伝える。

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
| 基本 | `period` は出生からの通算期。`focus` は現在の育成方針名。`school`、`org`、`alignment` は学園名、本人の所属名、アライメント。`role` は未定・主人公・友人・モブ。`hasBuddy` と `encountered` は真偽値。 |
| 成長 | `gift`、`giftId`、`rank` は本人の超常性名、ID、段階。`bestStat` と `bestValue` は全分野判明後の最も高い能力名と値。`skills` は技能一覧、未習得なら「なし」。`skill:research` のように [技能 ID](../data/skills.json) を指定すると段階の数値、未習得なら 0。 |
| 実績 | `matches` は模擬戦数、`fields` は実戦数、`wins` は両方の勝利数。`involvement` は不介入を除く介入回数。 |
| 相手あり | `trust`、`love`、`hostility`、`dislike`、`meetings` は本人から相手への信頼、恋愛、敵意、嫌悪、交流回数。`reverseTrust`、`reverseLove` は相手から本人への値。`past` は前述の概要。 |
| 相手の特徴 | `peerOrg`、`peerStance`、`peerCuriosity`、`peerDiscipline`、`peerAmbition`、`peerSociability` は所属、立場、好奇心、規律、野心、社交性。`peerGoal` は `char.future`、`peerBest` は `char.best` でのみ設定。`peerGift` は `char.gift` またはその相手と同話を経験した後に設定される。 |
| 事件の立場 | `stage` は 0 が前兆前、1 が前兆、2 が発生中、3 が解決済み。`stance` は未表明・改革強硬派・現体制支持派・仲介派。本人の周囲の傾向を表し、本人が選んだ信条としては扱わない。`buddyStance` はバディ成立時のみ。`closeStance` と `sameCloseBuddy` は `close` を配役した話のみ。 |
| 前兆以降 | `briefing` は所属別の知らせ。`round` は不介入を含む選択済みの回数で、`coup.decision` だけ次の回を示す。`route` は直近の選択 ID で、初回の選択前は空文字。`hasPrevious` と `previous` は直近の影響の有無と文章。 |
| 介入・決着 | `problem` は `coup.decision` の今回の課題。`result` は `coup.result` での確定報告。実戦の場合は通路の状況と味方の負傷人数を示す。`ending` と `aftermath` は解決後の世界の結末と説明。 |
| 戦闘結果あり | `outcome` は勝利・敗北・引き分け。`hits`、`supports`、`recovery` は本人の命中、支援、療養。戦闘後に `battle` 引数で結果を渡した話だけで使う。 |
| 卒業後 | `personal` は確定した個人の結末。`career` は `love`、`buddy`、`research`、`defense`、`aid`、`athlete`、`service`、`peace` のいずれか。 |
| 個別の呼び出し | `sceneTitle`、`detail` は育成などの見出しと説明。幼少期の `memory` は出来事の ID。回答後の `choice`、`trait`、`skill` は選んだ項目の表示名、特性、伸びる能力名。これらは各呼び出しの `facts` に含まれるときに使える。 |

### 条件式

`when` は文字列の配列で、左から順に判定し、すべて成立した場合に採用する。数値には `=`、`!=`、`<`、`<=`、`>`、`>=`、文字列と真偽値には `=`、`!=` を使う。右辺は固定値。式内に余分な空白や変数置換の波括弧は入れない。数値の小数点は半角ピリオド、真偽値は `true` と `false`。OR が必要なら場面を分け、重複表示に注意する。

- `["trust>=12", "reverseTrust>=8", "past:char.worry=true"]` は、同じ相手との相談を経験し、双方の信頼が条件を満たしたとき。
- `["hasBuddy=true", "buddyStance=仲介派"]` は、成立済みのバディが仲介派のとき。未確定かもしれない変数は存在を保証する条件の後ろに置く。
- `["bestStat!=未判明", "bestValue>=50"]` は、全分野が判明してから能力値を検査する。場面の `when` は一話の `title`、`summary`、`background` には適用されない。未確定の変数をこれらに入れる場合は一話の発生条件で確定時期を保証する。
- `["route=field", "outcome=勝利"]` を `coup.result` で使うと、実戦で勝った場合だけ表示される。順序を逆にすると、ほかの介入で未設定の `outcome` を参照してしまう。
- `["round=2", "route=evidence"]` を `coup.decision` で使うと、第 1 回で調査した場合の第 2 回の導入になる。`coup.result` では第 2 回自体の調査結果になる。

### 選択と結果のつなぎ方

`choices` は Core にある選択処理を参照する。次の二つ以外のイベントでは省略する。

| イベント | `choices` の指定 | 結果の反映先 |
| --- | --- | --- |
| `childhood.choice` | `["childhood"]` | [prologue.json](../data/prologue.json) の候補を使い、回答後の `childhood.result` で `memory` と `choice` によって台詞を分ける。 |
| `coup.decision` | `["field","rescue","evidence","calm","accord","observe"]` | [coup.json](../data/coup.json) の順序と一致させる。選択後は `coup.result` で `route` や `round` を参照。実戦の場合は `coup.field` と戦闘を挟み、勝敗が確定してから結果を描く。 |

1. **選択前**　自然な行動や発言を候補にする。取得する特性、能力・信頼・恋愛感情・アライメントや事件内部値の増減、成功確率は、候補にも直前の本文や概要にも書かない。幼少期の候補は `Label` だけを表示する。育成方針の成長量、超常性の強化条件、技能の習得条件は育成画面で確認できる。
2. **今回の判断材料**　本文を飛ばしても、誰が何に困っているかが伝わるようにする。`coup.decision` の `summary` は `{previous}{problem}`。初回の `previous` は空文字。前回の影響と新たな課題を読んで、各行動で何を目指せるかが分かるようにする。
3. **選べる行動と危険性**　実戦の負傷・療養など明白な危険は選ぶ前に伝える。事件の `StoryOption` は `Enabled` が実行可否、`Hint` が行動の目的、`Condition` が選べない理由。選べない場合も行は残し、療養中、信頼不足など実際の理由を示す。説明は `RouteHint` と `Restriction`、判定は [Coup.cs](../src/AcademyLife.Core/Coup.cs) の `Available` で確認する。
4. **選択後**　`RememberAnswer` が履歴の `Answer` に回答 ID、`Result` に確定した結果を記録する。実戦の直前は回答だけが入り、戦闘終了時に結果が入る。通路を確保したことと事件全体の決着を分けて書く。実際の成長は能力画面や育成履歴で確認する。

台本の条件で候補を追加・削除したり、並べ替えたりはできない。新しい選択の種類を増やす場合は、Core の判定・回答待ち・結果反映、定義検査、Client の入力と Headless の選択処理も追加する。

## 検査と通し読み

リポジトリのルートで .NET 10 SDK を使う。Core のビルド時に `data/adv/*.json` が実行先へコピーされる。編集後は再ビルドしてプロセスを起動し直す。サブフォルダーは自動読込の対象外。

```powershell
dotnet test tests/AcademyLife.Tests/AcademyLife.Tests.csproj -c Release
New-Item -ItemType Directory -Force -Path artifacts/authoring | Out-Null
dotnet run --project src/AcademyLife.Headless -c Release -- --seed 99 --runs 1 --policy combat --output artifacts/authoring/run.json --transcript artifacts/authoring/story.md
dotnet run --project src/AcademyLife.Headless -c Release -- --seed 1 --runs 1 --policy mind --output artifacts/authoring/mind.json --transcript artifacts/authoring/mind.md
```

`story.md` と `mind.md` には発生順の本文、事件発生時の公開概要、選んだ行動が出る。JSON は育成結果の集計。[CampaignRunner.cs](../src/AcademyLife.Headless/CampaignRunner.cs) は幼少期に先頭の選択肢を選び、介入では育成方針に対応する行動が使えなければ不介入を選ぶ。幼少期の別の回答は画面やテストで確かめる。[StoryTests.cs](../tests/AcademyLife.Tests/StoryTests.cs) には実戦、調査、未然防止など、[CharacterStoryTests.cs](../tests/AcademyLife.Tests/CharacterStoryTests.cs) には再会やバディ、負傷後の会話などの経路例がある。

1. **読込時**　[StoryText.cs](../src/AcademyLife.Core/StoryText.cs) の `StoryBook` が未知の JSON 項目・形式、ID 重複、未登録の変数・役・前提、前提の循環、条件式の不備、選択肢の参照先と順序、選択のある話への `Log` 指定などを確認する。所属・立場・進路などの列挙値は読込時に照合する。アライメントや自由記述の値は執筆時にも実値と照合する。
2. **発生時**　[CampaignStories.cs](../src/AcademyLife.Core/CampaignStories.cs) の `Cast` と `Capture` で値が入る時期を確認する。定義上存在する変数でも、値がまだないと展開時に失敗する。話者が未登場の場合や全場面が条件で消えた場合も失敗する。条件なしの導入を置くと書き分けを追加しやすい。
3. **通し読み**　発見前の才能、入学前の所属、未選択の信条、未来の結末が混ざっていないかを読む。再会は同じ相手か、会話の前後で返事がかみ合うか、行動と結果が連続するかも確認する。バディ不成立、未然防止、実戦敗北など、出なかった条件も個別のテストや別の周回で確かめる。
4. **画面**　日常ログは育成画面で、簡易イベントの長さ、節目の絵や見出し、事件概要の 6 項目と実際の名簿は各専用画面で確認する。長い名前、改ページ、スキップ後の選択概要、選べない理由、途中保存からの再開、履歴での回答と結果も確認する。
5. **再現性**　同じシード・方針・選択で読了、既読スキップ、イベントスキップを比べる。公開情報や人物の成長、試合結果が一致し、質問で必ず入力待ちになることを確認する。変更前から保存していた履歴と、改稿後に新たに発生した場面を区別する。
