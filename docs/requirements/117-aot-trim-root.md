---
title: Mac 版の NativeAOT で Core 全体を刈り込みの根にする設定 (TrimmerRootAssembly) を外す
status: approved   # 2026-12-16 リョウさんがタスクのスレッドで『どんどん計画していってPRを立ててほしい』と頼んだ (改善案 O22)
source: docs/UX_IMPROVEMENTS_2026-12-16.md の O22
scope: swift   # Mac のビルドが必須 (C# の変更は csproj と検査だけ)
---

# 117 Mac 版の NativeAOT で Core 全体を刈り込みの根にしない

## 背景 (誰が、何に困っているか)
- 改善案 O22: `src/Meltype.Mac.Native/Meltype.Mac.Native.csproj` の `<TrimmerRootAssembly Include="Meltype.Core" />` は、Core のすべての型とメンバーを NativeAOT の刈り込みから守る (使っていないコードも dylib に入る)。
- 根にしていた理由は、設定・学習データの JSON を System.Text.Json の reflection で読み書きしていたこと。PR #84 でソース生成 (`SettingsJsonContext`・`LearningJsonContext`・`UserModelJsonContext`) に変わり、`JsonSerializerIsReflectionEnabledByDefault=false` になった (同じ csproj のコメント)。
- 外せば `libMeltypeNative.dylib` が小さくなり、読み込みと起動時のメモリも減る見込み (どれだけ減るかは未計測。Mac で測る)。

## 今の動き (既に分かっていること)
- 関係する場所: `src/Meltype.Mac.Native/Meltype.Mac.Native.csproj`、`mac/build.sh` (Mac で `dotnet publish -p:PublishAot=true -p:NativeLib=Shared`)、`tools/check-mac-aot-settings.py` (AOT 版の dylib を ctypes で呼ぶ検査。Mac でしか動かない)。
- **Linux 版 (`linux/build.sh`) も同じ csproj を `-r linux-x64 / linux-arm64` で publish する。** Linux は対象外 (確かめられない) なので、Linux のビルドでは今までどおり Core を根にする (`Condition` で Mac (osx) のビルドだけ外す)。Windows 版 (`src/Meltype`) の csproj には触らない。`src/Meltype.Core/Meltype.Core.csproj` (Windows・Linux と共通) も変えない。
- 本家 (yksr-melt/Meltype) の扱い: Mac 版の NativeAOT は本家に無い (Mac 版だけの設定)。

### 刈り込みで壊れうる使い方の一覧 (Core と Mac.Native のソースを全部調べた。2026-12-16)
根を外すと、NativeAOT のコンパイラは Exports の入口 (`[UnmanagedCallersOnly]`) から静的にたどれるものだけを残す。たどれない使い方 (名前・実行時の型情報で探すもの) が壊れうる。

| 場所 | 使い方 | 根が要るか | 理由・確かめ方 |
| --- | --- | --- | --- |
| `Config/ConfigSchema.cs` `AddTitles` | `typeof(Settings).GetProperties(BindingFlags.Public \| BindingFlags.Instance)` | 要らない | 型も BindingFlags も定数なので、NativeAOT の解析が読める形 (Settings の公開のプロパティを残す。警告は出ない)。属性が取れなくても try/catch で title を入れずに書き出すだけ (入力は止まらない) |
| 同上 | `GetCustomAttribute<DisplayNameAttribute>` / `<DescriptionAttribute>` | 要らない | 上で残したプロパティの属性。Mac で `check-mac-aot-settings.py` が `config.schema.json` の `LiveConversion` の title「ライブ変換」と description、title の入った項目が 10 以上あることを見る |
| `Config/ProjectInfo.cs` `CoreVersion` | `typeof(ProjectInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()` | 要らない (Mac で確かめる) | アセンブリの属性。取れなければ版が `?` になるだけ (不具合報告の URL と実行環境の欄)。Mac で `check-mac-aot-settings.py` が `meltype_report_url` の `version=` と `Meltype.Core.csproj` の `<Version>` が同じかを見る |
| `Detection/WordList.cs` `DictionarySource` | `Assembly.GetManifestResourceStream` / `GetManifestResourceNames` (4 か所) | 要らない | 埋め込みのリソース (dictionaries/*.txt) は刈り込まれない。Mac で既存の検査 (専門用語集の分野 civil が一覧に出る・変換の結果) と self-test で見る |
| `Detection/SentenceLattice.cs` (要件 183) | `Assembly.GetManifestResourceStream` (1 か所) | 要らない | 文全体の判定のデータ (dictionaries/lattice.bin)。埋め込みのリソースは刈り込まれない。無ければ語ごとの判定だけになる |
| `Composition/KanjiLattice.cs` (要件 185) | `Assembly.GetManifestResourceStream` (1 か所) | 要らない | 漢字の候補を選び直すデータ (dictionaries/kanji.bin)。埋め込みのリソースは刈り込まれない。無ければ変換エンジンの順番のままになる |
| `Composition/SessionWarmup.cs` `SharedLoad<T>` (要件 112) | T に `[DynamicallyAccessedMembers(PublicParameterlessConstructor)]` (`Lazy<T>` の型引数と同じ注釈) | 要らない | 注釈が無いと刈り込みの解析が IL2091 を出す (2026-12-17、#109 と #114 を積んだ Mac のビルドで見つけた)。残るのは `MeaningDictionary()`・`TranslationDictionary()` の引数なしのコンストラクターだけで、実行時の動きは変わらない |
| `Composition/DictionaryManagement.cs` | `Enum.GetValues<DetectionLevel>()` | 要らない | ジェネリック版は AOT で動く |
| `Mac.Native/Exports.cs` | `Enum.IsDefined((DetectionLevel)level)` | 要らない | ジェネリック版は AOT で動く |
| `Config/ProjectInfo.cs` ほか | 列挙型の `ToString` (文字列補間)・JSON の `UseStringEnumConverter` | 要らない | 列挙型の名前は AOT で動く |
| `Config/SafeFile.cs` | `ex.GetType().Name` | 要らない | 型の名前は残る。例外の型は BCL のもので、Core を根にするかどうかと関係ない |
| System.Text.Json (Core の全部) | `JsonSerializer.Serialize/Deserialize/SerializeToNode` は全部 `JsonTypeInfo` (ソース生成) を渡す。`JsonSchemaExporter` も `SettingsJsonContext` から。ほかは `JsonDocument`・`JsonNode`・`Utf8JsonWriter` | 要らない | reflection の JSON は使っていない (`JsonSerializerIsReflectionEnabledByDefault=false`。使えば実行時に失敗し、既存の AOT 検査で落ちる) |
| `Config/Settings.cs` | `[TypeConverter(typeof(ExpandableObjectConverter))]`・`[DisplayName]`・`[Description]` | 要らない | TypeConverter は Windows の設定画面 (PropertyGrid) だけが読む。Mac の設定タブ (`MacSettingsCatalog`) は手で書いた一覧で、reflection を使わない |
| Exports の入口から呼ぶ internal の関数 | テストからも呼ぶもの | 要らない | 入口から静的に呼んでいるので残る。テストからしか呼ばない関数は dylib に要らない |
| 無いことを確かめたもの | `Type.GetType`・`Activator`・`MakeGenericType/Method`・`GetMethod/GetField` などのメンバーの取り出し (上の 1 か所のほか)・`dynamic`・`Assembly.Load`・`InvokeMember`・`Marshal.SizeOf/PtrToStructure` など・式木のコンパイル・`DynamicallyAccessedMembers` の付いていない `Type` の受け渡し・`DynamicDependency`・`RequiresUnreferencedCode`・警告を黙らせる属性 | — | Core・Mac.Native の .cs に無い (関数ポインタは `delegate* unmanaged` で、reflection ではない) |

この一覧は `src/Meltype.Core.Tests/NativeAotTrimTests.cs` の `Allowed` に写した。新しく reflection を足すと CI で落ちるので、この表に足し、根が要るか (`DynamicDependency`・`DynamicallyAccessedMembers` で個別に残すか) を決めてから `Allowed` を直す。

## minimum の要件 (これだけは満たす)
1. Mac (osx) のビルドでは Core を刈り込みの根にしない。Linux のビルドでは今までどおり根にする (`<ItemGroup Condition="!$(RuntimeIdentifier.StartsWith('osx'))">`)。
2. 刈り込みの警告 (IL2xxx・IL3xxx) を `SuppressTrimAnalysisWarnings`・`NoWarn`・`UnconditionalSuppressMessage` などで黙らせない。
3. 刈り込みで壊れうる使い方を全部調べて一覧にし、それぞれ根が要るかを決める (上の表)。今の一覧で個別に根を残すものは無い。
4. Mac で確かめる道具を足す: `tools/check-mac-aot-settings.py` に、csproj の設定・ビルドの記録の警告・刈り込みで消えうる reflection の結果 (版・設定の属性) を見る項目。`mac/build.sh` は publish の出力を `mac/build/native-publish.log` にも残す。
5. 外して壊れたら、csproj の `Condition` を外す (元の `<ItemGroup>` に戻す) だけで元に戻る。そのときは `NativeAotTrimTests.MacNative_DoesNotRootWholeCoreOnMac` と `check-mac-aot-settings.py` の `project_trim_problems` も戻す。

## 非目標 (今回はやらない)
- Linux・Windows の版の刈り込み (Linux は対象外。同じ csproj なので Mac だけに条件を付けた)。
- Core の csproj に `IsAotCompatible`・`IsTrimmable` を付ける (Windows・Linux と共通で、付けると NuGet から ILLink のパッケージを取りに行くため。リポジトリは NuGet を使わない)。
- `ConfigSchema`・`ProjectInfo` の reflection を消す書き換え (解析で残る形なので今回は変えない。Mac で壊れていたら別の要件で直す)。
- dylib をさらに小さくする別の設定 (`OptimizationPreference=Size`・`UseSystemResourceKeys`・`InvariantGlobalization` など。挙動が変わるので別の要件)。

## 完成条件 (先に決める。機械で判定できる形)
CI で確かめる (Linux。Core のテストで確かめられるのは「設定の文字」と「Core のテストが今までどおり通る」ことだけ):
- [ ] テスト: `src/Meltype.Core.Tests/NativeAotTrimTests.cs` に 3 件を足し、全部通る。
  - `MacNative_DoesNotRootWholeCoreOnMac`: Mac.Native の csproj の `TrimmerRootAssembly` には、すべて Mac 以外の条件が付いている (Linux 用の 1 つは残る)。**csproj を直す前は外れる** (条件の無い `<ItemGroup>` に入っていたため)。
  - `MacNative_DoesNotSilenceTrimWarnings`: csproj (Mac.Native・Core) に警告を黙らせる設定が無く、Core・Mac.Native の .cs に `UnconditionalSuppressMessage`・`#pragma warning disable IL2xxx` などが無い。
  - `MacNative_TrimSensitiveUsesMatchReviewedList`: Core・Mac.Native の .cs の、刈り込みで壊れうる使い方が上の表 (`Allowed`) と同じ数だけある。
- [ ] `python3 tools/test_check_mac_aot_trim.py` が通る (CI の「スクリプトの自己テスト」に足した。クラウドで通過を確かめた)。
- [ ] 回帰なし: Core のテスト全件通過、`tools/eval-compare.sh` の broken 0 (判定ロジックは変えていないので、変わらない見込み)。

Mac で確かめる (**未確認**。刈り込みは Mac の `mac/build.sh` でしか起きない。これが完成条件の中心なので、CLAUDE.md §5 の「実機でしか確かめられないことが完成条件の中心」に当たる。チェックリストを人に渡す):
- [ ] `mac/build.sh --no-install` が通り、`mac/build/native-publish.log` に刈り込みの警告 (IL2xxx・IL3xxx) が 0 件。
- [ ] `python3 tools/check-mac-aot-settings.py` が全部 PASS (新しい行「AOT 版で Core を根にせず、刈り込みの警告が無く、版と設定の属性が残っている」を含む)。
- [ ] `libMeltypeNative.dylib` が前より小さい (前後の大きさを PR に書く。大きくならなければ外す意味が無いので、そのときは止めて報告する)。
- [ ] `Meltype --self-test` が全部通る。
- [ ] 別エージェントの査読で指摘が無い。

## Mac 実機チェックリスト (人が確かめる。AI は PR に写す)
前の版 (main) の dylib の大きさを先に測っておく:
- [x] main で `rm -rf src/Meltype.Mac.Native/obj src/Meltype.Mac.Native/bin && cd mac && ./build.sh --no-install` → `stat -f %z build/Meltype.app/Contents/Frameworks/libMeltypeNative.dylib` (前の大きさ)。警告の数: `grep -cE 'warning IL[23][0-9]{3}' build/native-publish.log` は main の build.sh では記録が無いので、`./build.sh --no-install 2>&1 | grep -E 'warning IL[23]'` で見る — 2026-12-22 AI が計測で確認。この変更の前 (b7da318e) は 17,146,272 バイト。`build.sh` は通さず、NativeAOT の部分だけを作って測った
- [x] このブランチで同じく `obj`・`bin` を消してから `./build.sh --no-install` → 同じ `stat` (後の大きさ。前より小さいこと) と `grep -E 'warning IL[23][0-9]{3}' build/native-publish.log` (0 件)。記録に「Generating native code」があること (無ければネイティブのコードの生成が飛ばされていて、`check-mac-aot-settings.py` は FAIL にする。.NET 10 の ILC が通常の詳細度でこの文字を出すかは未確認なので、clean のビルドでも FAIL なら、記録の中の ILC の行の言い方を確かめて検査の文字を合わせる) — 2026-12-22 AI が計測で確認。この変更の後 (a51616f8) は 16,498,624 バイト (前と同じく NativeAOT の部分だけ)。刈り込みの警告 0 と「Generating native code」は、いまのコードを `build.sh` でビルドした記録で確認 (いまの大きさは 16,419,392 バイト)
- [ ] `python3 tools/check-mac-aot-settings.py` → すべて PASS (失敗した項目があれば、その行を PR に貼る)
- [ ] `build/Meltype.app/Contents/MacOS/Meltype --self-test` → 全部通る
- [ ] `./build.sh` でインストールし、TextEdit で入力の一巡: `nihongo` Space Enter → 日本語、`meeting` → 英字のまま、変換の候補を選んで確定、BackSpace
- [x] 「Meltype 辞書」を開き、ユーザー辞書の登録・設定タブの項目の表示と切り替え・専門用語集の一覧 (同梱の分野が出る) が今までどおり — 2026-12-22 AI が検査用の辞書アプリ (main 2c4f1ae と同じコード、別の保存場所) を画面操作で確認
- [ ] 入力メニューの「不具合を報告…」で開く URL の版が今の版 (`?` でない)
- [ ] `~/Library/Application Support/Meltype/config.schema.json` の項目に日本語の `title` が入っている (例: `"LiveConversion"` の `"title": "ライブ変換"`)
- [ ] 設定タブで Zenzai を ON にしている場合は、ON のまま変換できる

## 止める条件 (この要件に固有のもの。共通は CLAUDE.md §5)
- Mac のビルドで刈り込みの警告が出た、または `check-mac-aot-settings.py`・self-test・入力の一巡のどれかが壊れた: csproj の `Condition` を外して元に戻し (完成条件の 5)、出た警告・壊れた項目を記録して止める。警告を黙らせて通すことはしない。
- dylib が小さくならない: 外す意味が無いので元に戻して止める。

## 記録 (ループが書く)
- 2026-12-16 クラウド: 一覧の調査・csproj の変更・検査の追加 (ブランチ req/117-aot-trim-root)。クラウドには .NET SDK も Swift も無いので、Core のテストのビルドと実行・`mac/build.sh`・AOT 検査・self-test・実機は**未確認**。`python3 tools/test_*.py` (新しい `test_check_mac_aot_trim.py` を含む 11 件) と `node tools/check-dictionaries.mjs`・`check-terms.mjs` は通った。
- 2026-12-22 実機チェックリストのうち、AI が画面操作と計測でできる分を main 2c4f1ae で確かめ、項目ごとに書いた (印の無い項目は一部だけか未確認)。
