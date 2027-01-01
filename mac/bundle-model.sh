#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
#
# 新しく入れる人のファイル (pkg・dmg・モデル入りの zip) に入れる Meltype.app を作る (要件 195)。
# build/Meltype.app を写し、Zenzai のモデルを Contents/Resources/zenzai に入れて署名し直す。build/Meltype.app (更新用の zip の元) は変えない。
#   cd mac && ./build.sh && ./bundle-model.sh <モデルの .gguf>   # build/with-model/Meltype.app
# モデルは自分で取っておく (このスクリプトは通信しない。取得先は Sources/MeltypeIME/ZenzaiModel.swift の production の url)。
set -euo pipefail
[[ $# -eq 1 && -f "$1" ]] || { echo "使い方: ./bundle-model.sh <モデルの .gguf>" >&2; exit 1; }
MODEL="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
cd "$(dirname "$0")"

APP=build/Meltype.app
OUT=build/with-model/Meltype.app
NOTICE=Resources/zenzai/NOTICE.txt
[[ -d "$APP" ]] || { echo "build/Meltype.app がありません。先に ./build.sh を実行してください。" >&2; exit 1; }

# アプリに固定した名前・サイズ・SHA-256 (production の最初の値)。合わないものは、入れても IME が使わない
production() { sed -n '/static let production = Source(/,$p' Sources/MeltypeIME/ZenzaiModel.swift | sed -n "s/^ *$1: *\"\{0,1\}\([A-Za-z0-9._-]*\)\"\{0,1\},.*/\1/p" | head -1; }
SIZE="$(production size | tr -d _)"
SHA="$(production sha256)"
NAME="$(production fileName)"
[[ "$SIZE" =~ ^[0-9]+$ && "$SHA" =~ ^[0-9a-f]{64}$ && "$NAME" == *.gguf ]] || { echo "ZenzaiModel.swift からモデルの固定値を読めません。" >&2; exit 1; }
[[ "$(stat -f %z "$MODEL")" == "$SIZE" ]] || { echo "モデルのサイズが、アプリに固定した値 ($SIZE) と違います: $MODEL" >&2; exit 1; }
[[ "$(shasum -a 256 "$MODEL" | cut -d' ' -f1)" == "$SHA" ]] || { echo "モデルの SHA-256 が、アプリに固定した値と違います: $MODEL" >&2; exit 1; }
# モデルを替えたのに、著作者・ライセンスの表示を直し忘れるのを防ぐ
grep -q "$SHA" "$NOTICE" && grep -q "$NAME" "$NOTICE" || { echo "$NOTICE が、今のモデル ($NAME) の表示になっていません。" >&2; exit 1; }

rm -rf build/with-model
mkdir -p build/with-model
ditto "$APP" "$OUT"
mkdir -p "$OUT/Contents/Resources/zenzai"
cp "$MODEL" "$OUT/Contents/Resources/zenzai/$NAME"
chmod 644 "$OUT/Contents/Resources/zenzai/$NAME"
xattr -c "$OUT/Contents/Resources/zenzai/$NAME"
cp "$NOTICE" "$OUT/Contents/Resources/zenzai/NOTICE.txt"

# 中身が増えたので、外側だけ署名し直す (中の部品と辞書の管理画面の署名は、build.sh が付けたまま)
if [[ -n "${MELTYPE_MAC_IDENTITY:-}" ]]; then
    codesign --force --sign "$MELTYPE_MAC_IDENTITY" --options runtime --timestamp "$OUT"
else
    codesign --force --sign - "$OUT"
fi
codesign --verify --deep --strict "$OUT" || { echo "Meltype.app の署名の検査に失敗しました" >&2; exit 1; }
echo "作成しました: mac/$OUT (モデル $NAME)"
