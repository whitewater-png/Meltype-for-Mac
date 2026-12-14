#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""汎用ローカル LLM に、変換の結果を直させる / 読みから直接変換させると精度が上がるかを測る (要件 059。計測だけで、製品は変えない)。

    # 直し: Zenzai の第一候補を、読みと前の文と一緒に見せて、誤りだけを直させる
    python3 tools/llm-correct-eval.py --mode correct --results <ajimee-eval の results.json> --model <GGUF> --out <dir> [--gpu] [--label llm-8b-correct]

    # 直接変換: 読みと前の文だけから、漢字かな交じり文を書かせる (Zenzai の答えは見せない)
    python3 tools/llm-correct-eval.py --mode generate --results <results.json> --model <GGUF> --out <dir>

    # 聞き方 (--prompt): v1 = 例なし (既定) / fewshot = 自作の例を見せる / fewshot-noreading = 例つきで読みを見せない (correct だけ)
    python3 tools/llm-correct-eval.py --mode correct --prompt fewshot --results <results.json> --model <GGUF> --out <dir> --gpu

    # 今の Zenzai ON との突き合わせ (McNemar) は ajimee-eval.py の --compare をそのまま使う
    python3 tools/ajimee-eval.py --compare <ajimee の rows.tsv> <この道具の rows.tsv> --labels ZenzaiON,Correct --out <dir>

入力の results.json は `tools/ajimee-eval.py --weights <zenz>` の出力 (行ごとに読み・左文脈・第一候補・許容解を持つ)。
並べ替え (tools/llm-rerank-eval.py、要件 057) と違い、候補の外から答えを出せる。その代わり、当たっていた行を壊しうるので、
直した行 (fixed) と壊した行 (broken) を分けて数える。

答えの扱い:
- 答えの 1 行目だけを使い、かぎ括弧・引用符・「答え:」などの前置きを外す。空なら元のまま。
- 「かなの骨組み」の検査 (目安): 答えのひらがな・カタカナが、読みの中にこの順で現れるか。現れなければ、言い換え・足し引きの疑いとして数える
  (`--reject-mismatch` を付けると、その行は元の第一候補に戻す)。漢字の読みは調べないので、漢字だけを取り違えた答えは通る。
  清音と濁音は区別せず (「か」と「が」の取り違えは数えない)、ヵ・ヶ は か・こ・け のどれとでも合うとみなす (緩いほうに倒した検査)。
- 長さの上限で切れた答え (truncated)・要求が失敗した行 (error) は、元の第一候補のままにして数える。
  error か truncated が 1 行でもあれば警告を出して終了コード 1 にする (結果は書く)。サーバーが落ちていたら、その行で打ち切る。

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
    "correct": "あなたは日本語のかな漢字変換の校正係です。読みと変換結果を見て、漢字・カタカナ・ひらがなの表記の誤りだけを直します。"
               "言い換え・語の追加・削除・句読点の変更はしません。直すところが無ければ、変換結果をそのまま返します。答えは変換後の文 1 行だけです。",
    "generate": "あなたは日本語のかな漢字変換エンジンです。読みを、自然な漢字かな交じり文に変換します。"
                "言い換え・語の追加・削除はしません。答えは変換後の文 1 行だけです。",
}
PREFIXES = ("答え:", "答え：", "変換結果:", "変換結果：", "変換後:", "変換後：", "出力:", "出力：")
QUOTES = "「」『』\"'“”‘’`"


PROMPTS = ("v1", "fewshot", "fewshot-noreading")
SYSTEM_NOREADING = ("あなたは日本語のかな漢字変換の校正係です。前の文と変換結果を見て、漢字・カタカナ・ひらがなの表記の誤りだけを直します。"
                    "言い換え・語の追加・削除・句読点の変更はしません。直すところが無ければ、変換結果をそのまま返します。答えは変換後の文 1 行だけです。")

# 聞き方 fewshot の例 (要件 059 の再計測)。例文はこの道具のために作ったもので、AJIMEE やほかのプロジェクトの文ではない。
# correct は「直すところが無いのでそのまま返す例」を半分以上にし、同音異義語・カタカナ語・固有名詞を混ぜる。
CORRECT_EXAMPLES = [
    ({"context": "朝から雨が降っていた。", "reading": "かさをもってでかけた", "top": "傘を持って出かけた"}, "傘を持って出かけた"),
    ({"context": "来月の学会で", "reading": "けんきゅうのせいかをはっぴょうする", "top": "研究の青果を発表する"}, "研究の成果を発表する"),
    ({"context": "", "reading": "あたらしいぱそこんをかった", "top": "新しいパソコンを買った"}, "新しいパソコンを買った"),
    ({"context": "工場では毎朝", "reading": "きかいをてんけんする", "top": "機会を点検する"}, "機械を点検する"),
    ({"context": "", "reading": "きょうとえきでともだちとあった", "top": "京都駅で友達と会った"}, "京都駅で友達と会った"),
    ({"context": "休みの日は", "reading": "こーひーをのみながらしんぶんをよむ", "top": "こーひーを飲みながら新聞を読む"}, "コーヒーを飲みながら新聞を読む"),
    ({"context": "会議は十時からです。", "reading": "しりょうはまえもってくばります", "top": "資料は前もって配ります"}, "資料は前もって配ります"),
]
GENERATE_EXAMPLES = [
    ({"context": "朝から雨が降っていた。", "reading": "かさをもってでかけた"}, "傘を持って出かけた"),
    ({"context": "来月の学会で", "reading": "けんきゅうのせいかをはっぴょうする"}, "研究の成果を発表する"),
    ({"context": "", "reading": "あたらしいぱそこんをかった"}, "新しいパソコンを買った"),
    ({"context": "", "reading": "きょうとえきでともだちとあった"}, "京都駅で友達と会った"),
    ({"context": "休みの日は", "reading": "こーひーをのみながらしんぶんをよむ"}, "コーヒーを飲みながら新聞を読む"),
]


def user_content(mode: str, row: dict, show_reading: bool = True) -> str:
    lines = []
    if row.get("context"):
        lines.append(f"前の文: {row['context']}")
    if row.get("right_context"):
        lines.append(f"後ろの文: {row['right_context']}")
    if show_reading:
        lines.append(f"読み: {row['reading']}")
    if mode == "correct":
        lines.append(f"変換結果: {row['top']}")
        lines.append("変換結果の表記 (漢字・カタカナ・ひらがな) の誤りだけを直した文を、1 行で答えてください。誤りが無ければ、そのまま答えてください。")
    else:
        lines.append("この読みを漢字かな交じり文に変換して、1 行で答えてください。")
    return "\n".join(lines)


def build_messages(mode: str, row: dict, prompt: str = "v1") -> list:
    """聞き方: v1 = 例なし (前回と同じ) / fewshot = 例を user / assistant の対で見せる / fewshot-noreading = 例つきで、読みを見せない (correct だけ)。"""
    if prompt not in PROMPTS:
        raise ValueError(f"聞き方が違います: {prompt}")
    if prompt == "fewshot-noreading" and mode != "correct":
        raise ValueError("fewshot-noreading は --mode correct だけで使えます")
    show_reading = prompt != "fewshot-noreading"
    system = SYSTEM_NOREADING if not show_reading else SYSTEM[mode]
    messages = [{"role": "system", "content": system}]
    if prompt != "v1":
        for example, answer in (CORRECT_EXAMPLES if mode == "correct" else GENERATE_EXAMPLES):
            messages.append({"role": "user", "content": user_content(mode, example, show_reading)})
            messages.append({"role": "assistant", "content": answer})
    messages.append({"role": "user", "content": user_content(mode, row, show_reading)})
    return messages


def clean_answer(text: str) -> str:
    """答えの 1 行目から、前置き・引用符・強調の印を外す。思考の印 (<think>…</think>) が付いていれば、その後ろを使う。
    閉じていない <think> で始まる答え (考えの途中で切れた) は空として扱う。タブは空白にする (rows.tsv の列を守る)。"""
    if "</think>" in text:
        text = text.split("</think>", 1)[1]
    elif text.lstrip().startswith("<think>"):
        return ""
    for line in text.replace("\t", " ").split("\n"):
        line = line.strip()
        if not line:
            continue
        for prefix in PREFIXES:
            if line.startswith(prefix):
                line = line[len(prefix):].strip()
        if len(line) >= 4 and line.startswith("**") and line.endswith("**"):
            line = line[2:-2].strip()
        while len(line) >= 2 and line[0] in QUOTES and line[-1] in QUOTES:
            line = line[1:-1].strip()
        return line
    return ""


VOICING = "\u3099\u309a\u309b\u309c"   # 濁点・半濁点 (結合用と単独)
SMALL_KA_KE = "\u3095\u3096"            # ゕ・ゖ (ヵ・ヶ)。「3ヶ月」「一ヵ所」のように か・こ・け と読む


def to_hiragana(text: str) -> str:
    """比べるための形: 半角カナなどを寄せ (NFKC)、カタカナをひらがなにし、濁点・半濁点と空白を落とす (NFD)。
    「ヴ」と、読みの側の「う゛」(AJIMEE の読みの形) を同じ「う」に寄せるため。清音と濁音は区別しない (目安の検査なので緩いほうに倒す)。"""
    out = []
    for ch in unicodedata.normalize("NFD", unicodedata.normalize("NFKC", text)):
        code = ord(ch)
        if ch in VOICING or ch.isspace():
            continue
        out.append(chr(code - 0x60) if 0x30A1 <= code <= 0x30F6 else ch)
    return "".join(out)


def kana_skeleton_ok(reading: str, answer: str) -> bool:
    """答えのひらがな・カタカナ (長音「ー」を含む) が、読みの中にこの順で現れるか (部分列)。目安の検査で、漢字の読みは調べない。
    濁点・半濁点は無視し、ヵ・ヶ は か・こ・け のどれとでも合うとみなす。"""
    target = to_hiragana(reading)
    kana = [ch for ch in to_hiragana(answer) if "\u3041" <= ch <= "\u3096" or ch == "ー"]
    position = 0
    for ch in kana:
        options = "かこけ" if ch in SMALL_KA_KE else ch
        found = min((i for i in (target.find(o, position) for o in options) if i >= 0), default=-1)
        if found < 0:
            return False
        position = found + 1
    return True


def complete(server, messages: list, max_tokens: int) -> tuple:
    """(答えの文字列, finish_reason) を返す。finish_reason が "length" なら、長さの上限で切れている。"""
    body = {"messages": messages, "max_tokens": max_tokens, "temperature": 0,
            "chat_template_kwargs": {"enable_thinking": False}}
    request = rerank.urllib.request.Request(server.base + "/v1/chat/completions", data=json.dumps(body).encode("utf-8"),
                                            headers={"Content-Type": "application/json"})
    with rerank._OPENER.open(request, timeout=120) as response:
        data = json.loads(response.read().decode("utf-8"))
    try:
        choice = data["choices"][0]
        return choice["message"]["content"] or "", choice.get("finish_reason") or ""
    except (KeyError, IndexError, TypeError, AttributeError):
        return "", ""


def run(rows: list, mode: str, ask, reject_mismatch: bool, on_row=None, server_alive=None, prompt: str = "v1") -> list:
    """行ごとに LLM に聞き、ajimee-eval の rows と同じ形の結果を返す。
    ask(messages, max_tokens) -> 答えの文字列、または (答えの文字列, finish_reason)。
    要求の失敗 (時間切れ・HTTP のエラー)・長さ切れ・空の答えの行は、元の第一候補のままにして数える (1 行の失敗で全体を捨てない)。"""
    ajimee = rerank.load_ajimee()
    out = []
    for row in rows:
        start = time.monotonic()
        failed, finish = False, ""
        try:
            raw = ask(build_messages(mode, row, prompt), max(48, len(row["reading"]) * 4))
            if isinstance(raw, tuple):
                raw, finish = raw
        except (rerank.urllib.error.URLError, TimeoutError, OSError, ValueError):
            raw, failed = "", True
        llm_ms = (time.monotonic() - start) * 1000
        answer = clean_answer(raw)
        skeleton = kana_skeleton_ok(row["reading"], answer) if answer else False
        if failed:
            top, status = row["top"], "error"                    # 要求が失敗: 元のまま
        elif finish == "length":
            top, status = row["top"], "truncated"                # 長さの上限で切れた: 元のまま
        elif not answer:
            top, status = row["top"], "empty"                    # 答えが空: 元のまま
        elif answer == row["top"]:
            top, status = answer, "unchanged"
        elif not skeleton and reject_mismatch:
            top, status = row["top"], "rejected"                 # かなの骨組みが合わない: 元に戻す
        else:
            top, status = answer, ("mismatch" if not skeleton else "changed")
        accepted = row["accepted"]
        hit = top in accepted
        # 直しは「元の変換 + LLM」、直接変換は LLM だけの時間を ms に入れる (ajimee-eval.py --compare が並べる列)
        ms = llm_ms + (row["ms"] if mode == "correct" else 0.0)
        out.append({**row, "top": top, "hit": hit, "cer": ajimee.min_cer(accepted, top), "ms": ms, "llm_ms": llm_ms,
                    "status": status, "answer": answer, "skeleton_ok": skeleton,
                    "original_top": row["top"], "original_hit": row["hit"], "original_rank": row.get("rank"), "rank": None})
        if on_row:
            on_row()
        # サーバーが落ちていたら、残りの行を「元のまま」で埋めずに打ち切る (効かなかったと読み違えないため)
        if status == "error" and server_alive is not None and not server_alive():
            print(f"llama-server が途中で終わりました。{len(out)} / {len(rows)} 行で打ち切ります", file=sys.stderr)
            break
    return out


def summarize(results: list) -> dict:
    fixed = [r["id"] for r in results if r["hit"] and not r["original_hit"]]
    broken = [r["id"] for r in results if not r["hit"] and r["original_hit"]]
    statuses = {name: sum(1 for r in results if r["status"] == name)
                for name in ("unchanged", "changed", "mismatch", "rejected", "empty", "truncated", "error")}
    timed = [r["llm_ms"] for r in results if r["status"] != "error"]   # 失敗した行の時間 (時間切れなど) は速さに入れない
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
    parser.add_argument("--prompt", default="v1", choices=PROMPTS,
                        help="聞き方: v1 = 例なし (既定。前回と同じ) / fewshot = 自作の例を見せる / fewshot-noreading = 例つきで読みを見せない (correct だけ)")
    parser.add_argument("--ctx", type=int, default=2048, help="文脈の長さ")
    parser.add_argument("--limit", type=int, default=0, help="測る行数 (0 = 全部)")
    parser.add_argument("--label", default=None, help="結果のラベル")
    parser.add_argument("--out", required=True, help="結果の出力フォルダー (リポジトリの外を推奨)")
    args = parser.parse_args(argv)
    if args.prompt == "fewshot-noreading" and args.mode != "correct":
        parser.error("--prompt fewshot-noreading は --mode correct だけで使えます")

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
                      args.reject_mismatch, on_row=server.sample_memory, prompt=args.prompt,
                      server_alive=lambda: server.process is not None and server.process.poll() is None)
        peak = server.peak_rss_kb

    summary = {"label": label, "mode": args.mode, "model": os.path.basename(model), "device": "GPU" if args.gpu else "CPU",
               "reject_mismatch": args.reject_mismatch, "prompt": args.prompt, "server_version": version,
               "server_peak_rss_mb": round(peak / 1024, 1) if peak else None,
               "requested_rows": len(rows), "complete": len(results) == len(rows), **summarize(results)}
    rerank.write_results(results, args.out, summary)
    print(f"{label}: {summary['hits']}/{summary['total']} (元 {summary['base_hits']})、直した {summary['fixed']} 行 / 壊した {summary['broken']} 行、"
          f"LLM 1 行 p50 {summary['llm_ms_p50']:.0f} ms / p95 {summary['llm_ms_p95']:.0f} ms、"
          f"llama-server の最大メモリ {summary['server_peak_rss_mb']} MB ({summary['device']})")
    print(f"行の内訳: {summary['rows_by_status']}" + (f"。llama-server {version}" if version else ""))
    print(f"詳細: {os.path.join(args.out, 'rows.tsv')} (ajimee-eval.py --compare で McNemar)")
    bad = summary["rows_by_status"]["error"] + summary["rows_by_status"]["truncated"]
    if bad or not summary["complete"]:
        print(f"警告: 失敗 {summary['rows_by_status']['error']} 行・長さ切れ {summary['rows_by_status']['truncated']} 行、"
              f"測れた行 {len(results)} / {len(rows)}。この結果をそのまま比較に使わないでください", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
