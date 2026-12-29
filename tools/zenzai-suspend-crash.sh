#!/bin/bash
# SPDX-License-Identifier: GPL-3.0-or-later
# 要件 061: Zenzai が止まった直後の変換で、変換エンジン (azooKey) が落ちるかを数える (Mac だけ。計測だけ)。
# 1 行ずつ別のプロセスで MeltypeIME --product-eval を流し、落ちたか (終了コードがシグナル = 128 より大きい) を数える。
# 計測の口は一時フォルダー (MELTYPE_DATA_DIR) だけを使う。打った文字・利用者のデータは使わない。
#
#   tools/zenzai-suspend-crash.sh <Meltype の実行ファイル> <zenz の GGUF> repro <none|suspend|suspend-end|off|off-end|cycle> <result|predict|key|append> <回数>
#   tools/zenzai-suspend-crash.sh <Meltype の実行ファイル> <zenz の GGUF> load <回数>
#
# repro: 自作の表 (eval/kanji/proper-nouns.tsv) の 39 行を、--repro-suspend <止め方> --repro-second <2 回目の要求> で流す。
#         cycle は、止める → 戻す を 3 回繰り返す (要件 164 の、休みから戻るときと同じ順番)。
# load:  空回りの処理を LOAD 本動かしながら、LOAD_ROWS の行を (d) 学習 3 回で流す (1 回 = LOAD_ROWS をひととおり)。
#        負荷で落ちるかは時の運なので、弱い証拠にしかならない。
# 実行ファイルは mac/build.sh --no-install の build/Meltype.app/Contents/MacOS/Meltype (本体の dylib を Frameworks から読むため)。
set -u
HERE="$(cd "$(dirname "$0")" && pwd)"
TABLE="$HERE/../eval/kanji/proper-nouns.tsv"
# 流す行と負荷は、ここに固定する (要件 061 の完成条件)
ROWS="N01 N02 N03 N04 N05 N06 N07 N08 L01 L02 L03 L04 L05 L06 L07 L08 O01 O02 O03 O04 O05 O06 M01 M02 M03 M04 M05 M06 M07 T01 T02 T03 T04 T05 T06 T07 T08 T09 T10"
LOAD=20
LOAD_ROWS="N01 N02 N08 L01"

if [ $# -lt 4 ]; then
    sed -n '2,14p' "$0"
    exit 2
fi
APP=$1; WEIGHTS=$2; KIND=$3; shift 3
[ -x "$APP" ] || { echo "実行ファイルがありません: $APP"; exit 2; }
[ -f "$WEIGHTS" ] || { echo "重みがありません: $WEIGHTS"; exit 2; }

run_row() {   # $@: --product-eval に足す引数。終了コードを返す
    "$APP" --product-eval "$TABLE" --weights "$WEIGHTS" "$@" > /dev/null 2>&1
}

case "$KIND" in
repro)
    MODE=$1; SECOND=$2; TIMES=$3
    for t in $(seq 1 "$TIMES"); do
        crashed=0; total=0; list=""
        for r in $ROWS; do
            run_row --row "$r" --repro-suspend "$MODE" --repro-second "$SECOND"; rc=$?
            total=$((total + 1))
            if [ $rc -gt 128 ]; then crashed=$((crashed + 1)); list="$list $r(signal $((rc - 128)))"
            elif [ $rc -ne 0 ]; then list="$list $r(終了コード $rc)"; fi
        done
        echo "repro $MODE $SECOND 回目 $t: 落ちた $crashed/$total${list:+ :$list}"
    done
    ;;
load)
    TIMES=$1
    pids=""
    for i in $(seq 1 $LOAD); do (while :; do :; done) & pids="$pids $!"; done
    trap 'kill $pids 2>/dev/null' EXIT
    for t in $(seq 1 "$TIMES"); do
        crashed=0; total=0; list=""
        for r in $LOAD_ROWS; do
            run_row --row "$r" --condition d --learn-times 3; rc=$?
            total=$((total + 1))
            if [ $rc -gt 128 ]; then crashed=$((crashed + 1)); list="$list $r(signal $((rc - 128)))"
            elif [ $rc -ne 0 ]; then list="$list $r(終了コード $rc)"; fi
        done
        echo "load (空回り $LOAD 本) 回目 $t: 落ちた $crashed/$total${list:+ :$list}"
    done
    ;;
*)
    echo "2 つ目の引数は repro か load です"; exit 2 ;;
esac
