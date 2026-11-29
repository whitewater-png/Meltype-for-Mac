#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""汎用ローカル LLM に、変換の結果を直させる / 読みから直接変換させると精度が上がるかを測る (要件 059。計測だけで、製品は変えない)。

    # 直し: Zenzai の第一候補を、読みと前の文と一緒に見せて、誤りだけを直させる
    python3 tools/llm-correct-eval.py --mode correct --results <ajimee-eval の results.json> --model <GGUF> --out <dir> [--gpu] [--label llm-8b-correct]

    # 直接変換: 読みと前の文だけから、漢字かな交じり文を書かせる (Zenzai の答えは見せない)
    python3 tools/llm-correct-eval.py --mode generate --results <results.json> --model <GGUF> --out <dir>

    # 今の Zenzai ON との突き合わせ (McNemar) は ajimee-eval.py の --compare をそのまま使う
    python3 tools/ajimee-eval.py --compare <ajimee の rows.tsv> <この道具の rows.tsv> --labels ZenzaiON,Correct --out <dir>

入力の results.json は `tools/ajimee-eval.py --weights <zenz>` の出力 (行ごとに読み・左文脈・第一候補・許容解を持つ)。
並べ替え (tools/llm-rerank-eval.py、要件 057) と違い、候補の外から答えを出せる。その代わり、当たっていた行を壊しうるので、
直した行 (fixed) と壊した行 (broken) を分けて数える。

答えの扱い:
- 答えの 1 行目だけを使い、かぎ括弧・引用符・「答え:」などの前置きを外す。空なら元のまま。
- 「かなの骨組み」の検査 (目安): 答えのひらがな・カタカナが、読みの中にこの順で現れるか。現れなければ、言い換え・足し引きの疑いとして数える
  (`--reject-mismatch` を付けると、その行は元の第一候補に戻す)。漢字の読みは調べないので、漢字だけを取り違えた答えは通る。

llama-server の起動と停止・127.0.0.1 と空きポート・プロキシを読まない・ほかのアプリのモデルの置き場を使わない、は
tools/llm-rerank-eval.py の Server と guard_model_path をそのまま使う (要件 057 の決定 3)。
打った文字は使わない。標準ライブラリだけで動く。
"""

import argparse
import importlib.util
import json
import os
import shutil
import sys
import time
import unicodedata

sys.dont_write_bytecode = True  # tools/__pycache__ を作らない
HERE = os.path.dirname(os.path.abspath(__file__))


def _load(name: str, filename: str):
    spec = importlib.util.spec_from_file_location(name, os.path.join(HERE, filename))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


rerank = _load("llm_rerank_eval", "llm-rerank-eval.py")

SYSTEM = {
    "correct": "あなたは日本語のかな漢字変換の校正係です。読みと変換結果を見て、漢字の選び間違いだけを直します。"
               "言い換え・語の追加・削除・句読点の変更はしません。直すところが無ければ、変換結果をそのまま返します。答えは変換後の文 1 行だけです。",
    "generate": "あなたは日本語のかな漢字変換エンジンです。読みを、自然な漢字かな交じり文に変換します。"
                "言い換え・語の追加・削除はしません。答えは変換後の文 1 行だけです。",
}
PREFIXES = ("答え:", "答え：", "変換結果:", "変換結果：", "変換後:", "変換後：", "出力:", "出力：")
QUOTES = "「」『』\"'“”‘’`"


def build_messages(mode: str, row: dict) -> list:
    lines = []
    if row.get("context"):
        lines.append(f"前の文: {row['context']}")
    if row.get("right_context"):
        lines.append(f"後ろの文: {row['right_context']}")
    lines.append(f"読み: {row['reading']}")
    if mode == "correct":
        lines.append(f"変換結果: {row['top']}")
        lines.append("変換結果の漢字の選び間違いだけを直した文を、1 行で答えてください。間違いが無ければ、そのまま答えてください。")
    else:
        lines.append("この読みを漢字かな交じり文に変換して、1 行で答えてください。")
    return [{"role": "system", "content": SYSTEM[mode]}, {"role": "user", "content": "\n".join(lines)}]


def clean_answer(text: str) -> str:
    """答えの 1 行目から、前置きと引用符を外す。思考の印 (<think>…</think>) が付いていれば、その後ろを使う。"""
    if "</think>" in text:
        text = text.split("</think>", 1)[1]
    for line in text.split("\n"):
        line = line.strip()
        if not line:
            continue
        for prefix in PREFIXES:
            if line.startswith(prefix):
                line = line[len(prefix):].strip()
        while len(line) >= 2 and line[0] in QUOTES and line[-1] in QUOTES:
            line = line[1:-1].strip()
        return line
    return ""


def to_hiragana(text: str) -> str:
    out = []
    for ch in unicodedata.normalize("NFKC", text):
        code = ord(ch)
        out.append(chr(code - 0x60) if 0x30A1 <= code <= 0x30F6 else ch)
    return "".join(out)


def kana_skeleton_ok(reading: str, answer: str) -> bool:
    """答えのひらがな・カタカナ (長音「ー」を含む) が、読みの中にこの順で現れるか (部分列)。目安の検査で、漢字の読みは調べない。"""
    target = to_hiragana(reading)
    kana = [ch for ch in to_hiragana(answer) if "ぁ" <= ch <= "ゖ" or ch == "ー"]
    position = 0
    for ch in kana:
        found = target.find(ch, position)
        if found < 0:
            return False
        position = found + 1
    return True


def complete(server, messages: list, max_tokens: int) -> str:
    body = {"messages": messages, "max_tokens": max_tokens, "temperature": 0,
            "chat_template_kwargs": {"enable_thinking": False}}
    request = rerank.urllib.request.Request(server.base + "/v1/chat/completions", data=json.dumps(body).encode("utf-8"),
                                            headers={"Content-Type": "application/json"})
    with rerank._OPENER.open(request, timeout=300) as response:
        data = json.loads(response.read().decode("utf-8"))
    try:
        return data["choices"][0]["message"]["content"] or ""
    except (KeyError, IndexError, TypeError):
        return ""


def run(rows: list, mode: str, ask, reject_mismatch: bool, on_row=None) -> list:
    """行ごとに LLM に聞き、ajimee-eval の rows と同じ形の結果を返す。ask(messages, max_tokens) -> 答えの文字列。"""
    ajimee = rerank.load_ajimee()
    out = []
    for row in rows:
        start = time.monotonic()
        raw = ask(build_messages(mode, row), max(32, len(row["reading"]) * 3))
        llm_ms = (time.monotonic() - start) * 1000
        answer = clean_answer(raw)
        skeleton = kana_skeleton_ok(row["reading"], answer) if answer else False
        if not answer:
            top, status = row["top"], "empty"                    # 答えが空: 元のまま
        elif not skeleton and reject_mismatch:
            top, status = row["top"], "rejected"                 # かなの骨組みが合わない: 元に戻す
        else:
            top = answer
            status = "unchanged" if answer == row["top"] else ("mismatch" if not skeleton else "changed")
        accepted = row["accepted"]
        hit = top in accepted
        # 直しは「元の変換 + LLM」、直接変換は LLM だけの時間を ms に入れる (ajimee-eval.py --compare が並べる列)
        ms = llm_ms + (row["ms"] if mode == "correct" else 0.0)
        out.append({**row, "top": top, "hit": hit, "cer": ajimee.min_cer(accepted, top), "ms": ms, "llm_ms": llm_ms,
                    "status": status, "answer": answer, "skeleton_ok": skeleton,
                    "original_top": row["top"], "original_hit": row["hit"], "original_rank": row.get("rank"), "rank": None})
        if on_row:
            on_row()
    return out


def summarize(results: list) -> dict:
    fixed = [r["id"] for r in results if r["hit"] and not r["original_hit"]]
    broken = [r["id"] for r in results if not r["hit"] and r["original_hit"]]
    statuses = {name: sum(1 for r in results if r["status"] == name)
                for name in ("unchanged", "changed", "mismatch", "rejected", "empty")}
    timed = [r["llm_ms"] for r in results]
    return {"total": len(results), "hits": sum(1 for r in results if r["hit"]),
            "base_hits": sum(1 for r in results if r["original_hit"]),
            "fixed": len(fixed), "broken": len(broken), "fixed_ids": fixed, "broken_ids": broken,
            "rows_by_status": statuses,
            "llm_ms_p50": rerank.quantile(timed, 0.5), "llm_ms_p95": rerank.quantile(timed, 0.95)}


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="汎用ローカル LLM の直し・直接変換を測る (要件 059。計測だけ)")
    parser.add_argument("--mode", required=True, choices=("correct", "generate"), help="correct = Zenzai の答えを直す / generate = 読みから直接変換")
    parser.add_argument("--results", required=True, help="ajimee-eval.py の results.json (Zenzai ON で測ったもの)")
    parser.add_argument("--model", required=True, help="GGUF のパス (計測用のフォルダーに置く。例 " + rerank.DEFAULT_MODEL_DIR + ")")
    parser.add_argument("--server-bin", default=None, help="llama-server のパス (既定: PATH の llama-server)")
    parser.add_argument("--reject-mismatch", action="store_true", help="かなの骨組みが読みと合わない答えは、元の第一候補に戻す")
    parser.add_argument("--threads", type=int, default=0, help="llama-server のスレッド数 (0 = 既定)")
    parser.add_argument("--gpu", action="store_true", help="GPU (Metal) を使う (既定は CPU だけ)")
    parser.add_argument("--ctx", type=int, default=2048, help="文脈の長さ")
    parser.add_argument("--limit", type=int, default=0, help="測る行数 (0 = 全部)")
    parser.add_argument("--label", default=None, help="結果のラベル")
    parser.add_argument("--out", required=True, help="結果の出力フォルダー (リポジトリの外を推奨)")
    args = parser.parse_args(argv)

    with open(args.results, encoding="utf-8") as handle:
        data = json.load(handle)
    rows = data.get("rows") if isinstance(data, dict) else None
    if not rows:
        raise SystemExit(f"行がありません: {args.results}")
    if args.limit:
        rows = rows[:args.limit]
    model = rerank.guard_model_path(args.model)
    binary = args.server_bin or shutil.which("llama-server")
    if not binary:
        raise SystemExit("llama-server が見つかりません (Homebrew なら brew install llama.cpp)。--server-bin でも指定できます")
    label = args.label or args.mode

    version = rerank.server_version(binary)
    with rerank.Server(binary, model, threads=args.threads, gpu=args.gpu, ctx=args.ctx, timeout=600) as server:
        server.sample_memory()
        results = run(rows, args.mode, lambda messages, max_tokens: complete(server, messages, max_tokens),
                      args.reject_mismatch, on_row=server.sample_memory)
        peak = server.peak_rss_kb

    summary = {"label": label, "mode": args.mode, "model": os.path.basename(model), "device": "GPU" if args.gpu else "CPU",
               "reject_mismatch": args.reject_mismatch, "server_version": version,
               "server_peak_rss_mb": round(peak / 1024, 1) if peak else None, **summarize(results)}
    rerank.write_results(results, args.out, summary)
    print(f"{label}: {summary['hits']}/{summary['total']} (元 {summary['base_hits']})、直した {summary['fixed']} 行 / 壊した {summary['broken']} 行、"
          f"LLM 1 行 p50 {summary['llm_ms_p50']:.0f} ms / p95 {summary['llm_ms_p95']:.0f} ms、"
          f"llama-server の最大メモリ {summary['server_peak_rss_mb']} MB ({summary['device']})")
    print(f"行の内訳: {summary['rows_by_status']}" + (f"。llama-server {version}" if version else ""))
    print(f"詳細: {os.path.join(args.out, 'rows.tsv')} (ajimee-eval.py --compare で McNemar)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
