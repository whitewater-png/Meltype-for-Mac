# リリースの手順

> **Mac 版 (このリポジトリ) の実際の手順について**: 以下は本家 (Windows) の手順書を引き継いだもので、GitHub Actions (`mac.yml` など) によるビルド・署名・公証を前提にしていますが、
> このリポジトリの CI (`.github/workflows/ci.yml`、2026-10-24 導入) は Linux で Core のテストと正解表の回帰ゲートを流すだけで、ビルド・署名・リリースの作成は行いません。Mac 版は作者の Mac で `mac/build.sh` → `make-zip.sh` / `make-pkg.sh` → `make-dmg.sh` (`make-pkg.sh` の後。pkg を包んだ dmg を作る) を実行し、
> ad-hoc 署名 (公証なし) のアプリを入れた zip と、署名していない pkg を包んだ dmg を `gh release create` で添付しています。**1.1.5 の次の版からは pkg を単体では添付せず、zip と dmg だけにします** (1.7.0 からの zip は、更新用とモデル入りの 2 つ。要件 195) (リョウさんの判断 2026-10-12。pkg だけを落とした利用者が「開発元が未確認」で止まったため。pkg は dmg の中に入っています)
> (`gh release create v<版>-mac mac/dist/Meltype-mac-<版>.zip mac/dist/Meltype-mac-with-model-<版>.zip mac/dist/Meltype-mac-<版>.dmg ...`。リリースノートの SHA-256 には 2 つの zip・dmg と、dmg の中の pkg の 4 つを載せる (dmg の中の案内が、pkg の SHA-256 をリリースページと比べるよう書いているため)。インストール節は `docs/RELEASE_INSTALL_SECTION_MAC.md` の雛形を使う。本文で `docs/images/mac-dmg-window.png` を main の raw URL で見せるので、その画像が push 済みであることを確かめてから公開・編集する)。Developer ID 署名・公証・CI は運用コストのため行っていません (限界は `SECURITY.md` を参照)。

## Mac 版: 公開前の検査 (読み取り専用・Mac 専用)

リリースの前に、`docs/COMPARISON_UPSTREAM.md` (本家 main との比較表) を更新する (手順は同文書の §3。数字が下がっていてもそのまま書く)。

`mac/build.sh --no-install` → `bundle-model.sh <モデルの .gguf>` → `make-zip.sh` → `make-zip.sh --with-model` → `make-pkg.sh` のあと、`gh release create` の前に `python3 tools/check-release.py mac/dist/Meltype-mac-<版>.zip mac/dist/Meltype-mac-with-model-<版>.zip mac/dist/Meltype-mac-<版>.pkg --expect-version <版>` を実行する (署名・ビルド時の絶対パス・arch・版の一致・zip と pkg の中身。何も書き換えず、ネットワークも使わない)。FAIL が 1 つでもあれば公開しない。
`mac/install.sh` を触ったときと公開の前には `python3 tools/check-install-stop-ime.py` も実行する (この 1 つだけは読み取り専用ではない: 更新機能から起動された `install.sh` が、動いている IME を止められるかを、一時フォルダーに作る身代わりのプロセスで確かめる。C のコンパイラ (Command Line Tools) が要る。本物の Meltype・リポジトリ・成果物には触らない。終了コードが 0 以外 (FAIL=1、確かめられなかった=2) なら公開しない。zip を作ったあとで `install.sh` を直したときは、展開した zip の `Meltype-mac/install.sh` を引数に渡す。経緯は計画書の Q13)。
公開したあとは、`gh release view v<版>-mac --json assets` の digest を `--zip-digest`・`--pkg-digest` に渡して、配った zip と pkg が手元と同じか確かめる。通っても実機での確認の代わりにはならない。項目は `docs/PKG_REVIEW_2026-10.md` の §7、`--help` で選択肢が見られる。
配るファイルは 3 種類 (要件 195)。`Meltype-mac-<版>.dmg` (中身は pkg。Zenzai のモデル入り) と `Meltype-mac-with-model-<版>.zip` (モデル入り。zip で入れる人と Homebrew 用) は新しく入れる人のもの、`Meltype-mac-<版>.zip` (モデルなし) は**アプリの中の更新だけが使う**。更新用の zip は名前を変えず、必ず添付する (無いと更新の案内が出ない)。モデルは入れない (100 MiB を超えると、今使われている版で案内が出なくなる)。モデル入りの zip の digest は `--model-zip-digest` に渡す。
リポジトリ側の検査 (postinstall・pkg の Resources・Distribution・版・案内文) は、作業ツリーではなく `--ref` (既定は HEAD) の**コミットの内容**と比べる。**コミットしてから実行する** (未コミットの変更は見ない)。公開済みの版と比べるときは `--ref v<版>-mac`。`--ref` に存在しない名前を渡すと、検査を始めずに終了コード 2 で止まる。
pkg は、Scripts が postinstall の 1 つだけであること (root で走る)、Resources が `mac/pkg/resources` とバイト一致であること、Payload の生のモード (setuid など) も見る。Payload を読む `bsdtar` などが無い環境では、その 1 項目だけ SKIP になる。

**Zenzai のモデル (要件 193)**: アプリは、このリポジトリの Release `zenzai-model-1` からモデルを取得する。この Release は消さない・名前を変えない・ファイルを差し替えない (古い版のアプリも使う。替えるときは `zenzai-model-2` を作る)。プレリリースのままにする (`releases/latest` はアプリの更新の確認が読む)。アプリを公開する前に、`Meltype --zenzai-self-test --network` で、本物の URL から取得できることを確かめる。モデルを替えた最初の版のリリースノートには、取得先が Hugging Face から GitHub に変わることと、Zenzai を ON にしている人は約 72 MB を 1 回取得し直すことを書く。

## Mac 版: cask の更新 (Homebrew)

`make-zip.sh --with-model` で zip を作ったあと、リリースを公開する前後で行う (cask は zip の URL と SHA-256 を指すので、zip が決まってからでないと書けない)。

**同じ版の ZIP を差し替えない。** 作り直した ZIP を同じタグ・同じ URL のまま公開すると、Homebrew のキャッシュと食い違い、SHA-256 不一致が再発する。作り直すときは版を上げる (`tools/update-cask.py` は同じ版の sha256 の書き換えを拒否する。どうしても同じ版で直すときだけ `--force` を付ける)。

1. `python3 tools/update-cask.py <版> <zip の sha256>` (`shasum -a 256 mac/dist/Meltype-mac-with-model-<版>.zip`。**モデル入りの zip** のもの)。`mac/homebrew/Casks/meltype-for-mac.rb` の `version` と `sha256` が変わる (初めてのときは `url` もモデル入りの zip に変わる)
2. 本体リポジトリにコミットする。`python3 tools/check-release.py` が、cask の `version` と `sha256` が built app・zip と一致するかを見る
3. tap リポジトリ (`/opt/homebrew/Library/Taps/whitewater-png/homebrew-meltype-for-mac`、または clone) の `Casks/` に同じファイルを写してコミットし、push する。tap で commit するときの `git config user.email` は本体リポジトリと同じ noreply にする
4. **この push は公開行為で、Release の公開と同時に行う。** Release を公開する前に push すると、cask の URL が 404 になる (逆に Release だけ公開して push しなければ、`brew upgrade` は古い版のまま)

`scripts/release_build.sh` は skill 側のスクリプトなので、ここでは触らない。

## 版を出す (テスト版・公開版共通)

1. 版を上げる: `src/Meltype/Meltype.csproj`・`src/Meltype.Core/Meltype.Core.csproj` の `<Version>`、
   `mac/Resources/Info.plist` の `CFBundleShortVersionString`・`CFBundleVersion`、`mac/Sources/MeltypeIME/Converter.swift` の版。
2. コミットして push し、タグを付けて push: `git tag v0.3.0 && git push origin v0.3.0`
3. GitHub Actions が Windows (build.yml)・Mac (mac.yml)・Linux (linux.yml) の zip を作り、リリースに添付する。
4. 公開版 (1.0.0 以降) なら、利用者の Meltype が自動で更新する (Windows)。

## コード署名 (任意。1.0.0 の後でよい)

署名しなくても配布できます (README に「詳細情報」→「実行」の案内と、zip の SHA-256 の確かめ方を書いている)。
費用をかけない方法として、オープンソース向けに無料で署名する SignPath Foundation (要申し込み・審査、GitHub Actions でのビルドが前提) がある。
ウイルス対策ソフトに誤検知されたら、Microsoft のサイトから誤検知として報告する (無料)。


署名の無い実行ファイルは、Windows の SmartScreen が「発行元が不明」と警告し、キーボードを扱うソフトなのでウイルス対策ソフトに誤検知されやすい。
Mac は署名と公証 (notarization) が無いと、Gatekeeper が開かせない。

### Windows

コード署名の証明書 (OV か EV。年 1〜数万円、個人でも取れる。または Azure Trusted Signing) を用意し、リポジトリの Settings → Secrets and variables → Actions に登録する。

| 秘密 | 中身 |
|---|---|
| `SIGN_PFX_BASE64` | 証明書の .pfx を Base64 にしたもの (PowerShell: `[Convert]::ToBase64String([IO.File]::ReadAllBytes("cert.pfx"))`) |
| `SIGN_PASSWORD` | .pfx のパスワード |

登録すると、`Build-Package.ps1` が Meltype.exe・dll・Mozc のヘルパーにタイムスタンプ付きで署名する。手元では環境変数 `MELTYPE_SIGN_PFX` と `MELTYPE_SIGN_PASSWORD` で同じことができる。
(EV 証明書はハードウェアトークンに入っていて CI では使えないことが多い。その場合は Azure Trusted Signing を検討する)

### Mac

Apple Developer Program (年 99 ドル) に入り、「Developer ID Application」の証明書を作って次を登録する。

| 秘密 | 中身 |
|---|---|
| `MAC_CERT_P12_BASE64` | 証明書と秘密鍵を書き出した .p12 を Base64 にしたもの |
| `MAC_CERT_PASSWORD` | .p12 のパスワード |
| `MAC_IDENTITY` | `Developer ID Application: 名前 (チーム ID)` |
| `NOTARY_APPLE_ID` / `NOTARY_TEAM_ID` / `NOTARY_PASSWORD` | 公証に使う Apple ID・チーム ID・App 用パスワード |

登録すると、mac.yml が配布用に署名し (Hardened Runtime)、公証してから zip にする。

## GitHub の設定 (公開するとき)

- リポジトリを Public にする (自動更新・Issue・bot が外から使えるようになる)。
- Settings → Security → **Private vulnerability reporting** を ON (SECURITY.md の報告先)。
- Settings → Branches → main のブランチ保護: 必須のチェックに **CLA**・**build**・**精度の比較**・**辞書の形式** を入れる。
- (任意) bot の名前を変える: GitHub App を作り、変数 `BOT_APP_ID` と秘密 `BOT_APP_PRIVATE_KEY` を登録 (CONTRIBUTING.md の bot の項)。
- 不具合報告のフォーム: [tools/report-form/README.md](../tools/report-form/README.md) の手順で作り、`src/Meltype.Core/Config/ProjectInfo.cs` の `ReportForm` に URL を書く。

## パッケージマネージャー (公開版)

リリースの zip から、winget・Scoop・Homebrew のマニフェストを作る。

```
node tools/make-manifests.mjs 1.0.0 dist/Meltype-1.0.0-windows.zip dist/Meltype-1.0.0-mac.zip
```

`dist/manifests/` にできたものを出す。

- **winget**: `winget/manifests/...` を [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs) に Pull Request で出す (`winget validate` で確かめてから)。
  審査があり、署名の無い実行ファイルは止められることがある。
- **Scoop**: 自分のバケット (例: `yksr-melt/scoop-bucket`) を作り、`scoop/meltype.json` を `bucket/` に置く。利用者は `scoop bucket add yksr-melt https://github.com/yksr-melt/scoop-bucket` → `scoop install meltype`。
- **Homebrew**: 自分の tap (例: `yksr-melt/homebrew-tap`) を作り、`homebrew/Casks/meltype.rb` を置く。利用者は `brew install --cask yksr-melt/tap/meltype`。

winget・Scoop で入れた場合は Install.cmd を使わないので、Windows の起動時に起動するには、トレイの「Windows の起動時に起動」を ON にしてもらう。

## 公開版 (1.0.0) の前の確認

- [ ] 判定・変換の精度 (v0.3.1〜v0.3.3 で変換のバグ修正・辞書の拡張)
- [x] 協力者のお名前を載せる (README の「協力してくださった方々」)
- [ ] リポジトリを Public にし、上の GitHub の設定をする
- [x] Mac 版・Linux 版を「プレビュー版」と明記 (README。リリースノートにも書く)
- [x] リリースの zip の名前を `Meltype-<版>-windows.zip`・`-mac.zip`・`-linux.zip` に (タグのビルドだけ。テスト版は `Meltype-test-<日時>.zip` のまま。自動更新は両方の名前を探す)
- [x] Discord の bot (tools/discord-bot) を消す (テスター用だったため)
- [ ] リリースノートに zip の SHA-256 を載せる (GitHub のリリースのページにも出る。Mac 版は zip・dmg・dmg の中の pkg の 3 つ)
- [x] README を一般の人向けにし、詳しい使い方を docs/USAGE.md、開発の話を docs/DEVELOPMENT.md に分ける

1.0.0 の後でよいもの: コード署名 (Windows・Mac。上の「コード署名」)、不具合報告のフォーム (無い間は「不具合の報告・提案...」が GitHub の Issue の画面を開く)、winget・Scoop・Homebrew への登録。
