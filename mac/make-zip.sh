#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
#
# 配布用の zip を作る。先に ./build.sh で build/Meltype.app を作っておく。
#   cd mac && ./make-zip.sh                # dist/Meltype-mac-<version>.zip (今の利用者の更新用。モデルは入れない)
#   cd mac && ./make-zip.sh --with-model   # dist/Meltype-mac-with-model-<version>.zip (新しく入れる人と Homebrew 用。先に ./bundle-model.sh)
# 更新用の zip にモデルを入れてはいけない: 入れると 100 MiB を超え、今使われている版で更新の案内が出なくなる (要件 195)。
set -euo pipefail
cd "$(dirname "$0")"

APP=build/Meltype.app
PREFIX=Meltype-mac
case "${1:-}" in
    "") ;;
    --with-model) APP=build/with-model/Meltype.app; PREFIX=Meltype-mac-with-model ;;
    *) echo "使い方: ./make-zip.sh [--with-model]" >&2; exit 1 ;;
esac
[[ -d "$APP" ]] || { echo "$APP がありません。先に ./build.sh (モデル入りは続けて ./bundle-model.sh) を実行してください。" >&2; exit 1; }
if [[ "$PREFIX" == Meltype-mac ]]; then
    [[ ! -e "$APP/Contents/Resources/zenzai" ]] || { echo "更新用の zip にモデルは入れません: $APP" >&2; exit 1; }
else
    ./check-model-app.sh
fi
VERSION="$(plutil -extract CFBundleShortVersionString raw "$APP/Contents/Info.plist")"
OUT="dist/Meltype-mac"
ZIP="$PREFIX-$VERSION.zip"

rm -rf "$OUT" "dist/$ZIP"
mkdir -p "$OUT"
ditto "$APP" "$OUT/Meltype.app"
cp install.sh uninstall.sh "Install Meltype.command" "Uninstall Meltype.command" INSTALL.txt "$OUT/"
# ライセンス表示 (GPL-3.0・サードパーティー通知)。アプリの中 (Contents/Resources/Licenses) にも入っているが、zip を開いたところで読めるように
cp ../LICENSE "$OUT/LICENSE.txt"
cp ../THIRD-PARTY-NOTICES.md "$OUT/"

chmod +x "$OUT"/*.sh "$OUT"/*.command
# --norsrc: 拡張属性 (._ファイル) を zip に入れない
(cd dist && ditto -c -k --norsrc --keepParent Meltype-mac "$ZIP")

if [[ "$PREFIX" == Meltype-mac ]]; then
    # 更新を受ける側の上限 (Updater.swift の maxZipBytes・UpdateCheck.cs の MaxAssetSize)
    SIZE="$(stat -f %z "dist/$ZIP")"
    [[ "$SIZE" -le $((100 * 1024 * 1024)) ]] || { echo "更新用の zip が 100 MiB を超えました ($SIZE バイト)。今使われている版で更新の案内が出なくなります。" >&2; exit 1; }
fi

echo "作成しました: dist/$ZIP"
shasum -a 256 "dist/$ZIP"
