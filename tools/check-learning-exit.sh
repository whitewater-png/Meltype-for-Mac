#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-or-later
# 要件 166: 学習した直後に終了の合図 (SIGTERM。更新・pkill と同じ) を受けても、学習がファイルに残るか (Mac だけ)。
#
#   tools/check-learning-exit.sh <Meltype の実行ファイル> <zenz の GGUF>
#
# 一時フォルダーだけを使う。合図で書く口を外した対照 (--no-flush) では残らないことも確かめる (残るなら、この確認は何も見ていない)。
set -u
[ $# -eq 2 ] || { sed -n '3,7p' "$0"; exit 2; }
fail=0
run() {   # $1: 期待 (yes / no) 残り: 足す引数
    local want=$1; shift
    local log; log="$(mktemp)"
    "$APP" --product-eval "$TABLE" --weights "$WEIGHTS" --exit-after-learn "$@" > "$log" 2>/dev/null
    local rc=$? data; data="$(sed -n 's/^# exit-after-learn data=//p' "$log")"
    grep '^#' "$log" | grep -v summary
    local found=no
    # 変換の履歴と登録提案の両方。片方だけなら、どちらの期待とも合わない (partial)
    if [ -n "$data" ] && [ -s "$data/conversions.json" ] && [ -s "$data/suggest.json" ]; then found=yes
    elif [ -n "$data" ] && [ -e "$data/conversions.json" -o -e "$data/suggest.json" ]; then found=partial; fi
    echo "終了コード $rc (143 = SIGTERM)、ファイルに残った: $found (期待 $want)"
    grep -q '番目から選んだ' "$log" || { echo "選び直しの確定にならなかった"; fail=1; }
    { [ $rc -eq 143 ] && [ $found = "$want" ]; } || fail=1
    # 合図で終わると計測の口は後片付けをしないので、その番号の一時フォルダー (学習と、写したモデル) をここで消す
    case "$data" in */meltype-product-eval-*/data)
        local folder="${data%/data}"
        rm -rf "$folder" "$(dirname "$folder")/meltype-convert-eval-zenzai-${folder##*-}";;
    esac
    rm -f "$log"
}
APP=$1; WEIGHTS=$2
# 学習する語: はし の候補のうち、はじめから第一候補でないもの (選び直した語だけが履歴に入る)。第一候補だったら、もう一方で試す
TABLE="$(mktemp)"; trap 'rm -f "$TABLE"' EXIT
for word in 箸 端; do
    printf 'X01\tはし\t%s\t\t\tはし=%s\n' "$word" "$word" > "$TABLE"
    "$APP" --product-eval "$TABLE" --weights "$WEIGHTS" --condition c --learn-wait 0.1 2>/dev/null | grep -q '番目から選んだ' && break
done
run yes
run no --no-flush
[ $fail -eq 0 ] && echo "PASS" || { echo "FAIL"; exit 1; }
