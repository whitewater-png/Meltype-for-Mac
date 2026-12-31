#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
#
# build/with-model/Meltype.app が、今の build/Meltype.app から作ったものかを確かめる (make-pkg.sh と make-zip.sh --with-model が呼ぶ)。
# ビルドし直したあとに ./bundle-model.sh を忘れると、更新用の zip と違うビルドを配ってしまうため。
set -euo pipefail
cd "$(dirname "$0")"
A=build/Meltype.app
B=build/with-model/Meltype.app
[[ -d "$A" && -d "$B" ]] || { echo "$A か $B がありません。./build.sh と ./bundle-model.sh <モデル> を実行してください。" >&2; exit 1; }
[[ -f "$B/Contents/Resources/zenzai/NOTICE.txt" ]] && ls "$B"/Contents/Resources/zenzai/*.gguf >/dev/null 2>&1 || { echo "$B にモデルがありません。./bundle-model.sh <モデル> を実行してください。" >&2; exit 1; }
# 違ってよいのは、足したモデルと、外側の署名 (_CodeSignature と、実行ファイルの中の署名) だけ
strip_signature() { cp "$1/Contents/MacOS/Meltype" "$2"; codesign --remove-signature "$2"; }
WORK="$(mktemp -d)"
trap 'rm -rf "$WORK"' EXIT
strip_signature "$A" "$WORK/a"
strip_signature "$B" "$WORK/b"
# diff の終了コードは 0 = 同じ、1 = 違う、2 以上 = 比べられなかった (そのまま「違いなし」とみなさない)
rc=0
raw="$(diff -rq --no-dereference "$A" "$B")" || rc=$?
[[ $rc -le 1 ]] || { echo "diff で $A と $B を比べられませんでした。" >&2; exit 1; }
different="$(grep -v -e "^Only in $B/Contents/Resources: zenzai$" -e "^Files $A/Contents/_CodeSignature/" -e "^Files $A/Contents/MacOS/Meltype and " <<<"$raw" || true)"
if [[ -n "$different" ]] || ! cmp -s "$WORK/a" "$WORK/b"; then
    echo "$B が、今の $A と違うビルドです。./bundle-model.sh <モデル> をやり直してください。" >&2
    [[ -z "$different" ]] || echo "$different" >&2
    exit 1
fi
