#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""汎用ローカル LLM で、変換の上位の候補を並べ替えると精度が上がるかを測る (要件 057。計測だけで、製品は変えない)。

    # 1) まず上限 (oracle) を見る: 外れた行のうち、正解が候補の 2〜N 位にある件数 (LLM は使わない)
    python3 tools/llm-rerank-eval.py --oracle --results <ajimee-eval の results.json>

    # 2) 並べ替えを測る (Homebrew の llama.cpp の llama-server を、この道具が自分で起動して、終わったら止める)
    python3 tools/llm-rerank-eval.py --results <results.json> --model <GGUF> --out <dir> [--n 5] [--label qwen-1.5b]

    # 3) 今の Zenzai ON と突き合わせる (McNemar) は ajimee-eval.py の --compare をそのまま使う
    python3 tools/ajimee-eval.py --compare <ajimee の rows.tsv> <この道具の rows.tsv> --labels ZenzaiON,Rerank --out <dir>

入力の results.json は `tools/ajimee-eval.py --top 10 --weights <zenz>` の出力 (行ごとに左文脈・候補・許容解を持つ)。

並べ替えのしかた (選択式): 左文脈・読み・候補 (A, B, C …) を見せて「最も自然な候補の記号を 1 文字で」と聞き、
答えの最初の 1 トークンの確率 (top_logprobs) を候補ごとに読む。候補の並び順による偏りを減らすため、
元の順と逆の順で 2 回聞いて確率を平均する。いちばん確率の高い候補が元の第一候補より `--margin` 以上高いときだけ入れ替える。
文の対数尤度で比べる方式は、llama-server がプロンプト側のトークンの確率を返さない (版による。未確認) ので、ここでは使わない。

ほかのローカル LLM とぶつからないための決まり (要件 057 の決定 3):
- llama-server はこの道具が起動し、終わったら (失敗しても) 止める。既に動いているほかのサーバーには接続しない。
- 待ち受けは 127.0.0.1 だけ。ポートは OS に空きを選ばせる (8080・11434・1234 など、よく使われる番号を固定しない)。
- 起動したサーバーが自分の子プロセスで、読み込んだモデルが --model と同じかを確かめてから使う。
- ほかのアプリのモデルのフォルダー (Ollama・LM Studio・Hugging Face のキャッシュ) にあるファイルは受け付けない。

打った文字は使わない (表は AJIMEE 200・Flash 40・049 の表)。通信は 127.0.0.1 の自分のサーバーとだけ。
標準ライブラリだけで動く。
"""

import argparse
import contextlib
import importlib.util
import json
import math
import os
import shutil
import signal
import socket
import subprocess
import sys
import time
import urllib.error
import urllib.request

sys.dont_write_bytecode = True  # tools/__pycache__ を作らない
HERE = os.path.dirname(os.path.abspath(__file__))

LABELS = "ABCDEFGHIJ"   # 候補の記号 (多くのトークナイザーで 1 文字 1 トークン)。最大 10 個
# ほかのアプリのモデルの置き場 (読み書きしない)。パスにこれらを含むファイルは受け付けない
FOREIGN_MODEL_DIRS = (
    os.path.join(".ollama", ""),
    os.path.join(".lmstudio", ""),
    os.path.join(".cache", "lm-studio", ""),
    os.path.join(".cache", "huggingface", ""),
    os.path.join("Library", "Application Support", "LM Studio", ""),
    os.path.join("Library", "Application Support", "Ollama", ""),
)
DEFAULT_MODEL_DIR = os.path.expanduser("~/Library/Caches/meltype-eval/llm")


def load_ajimee():
    """ajimee-eval.py の関数 (min_cer) を使い回す。"""
    spec = importlib.util.spec_from_file_location("ajimee_eval", os.path.join(HERE, "ajimee-eval.py"))
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


# ---- 入力 ----

def load_rows(path: str) -> list:
    """ajimee-eval.py の results.json の行を読む。候補 (--top) が無い結果は使えない。"""
    with open(path, encoding="utf-8") as handle:
        data = json.load(handle)
    rows = data.get("rows") if isinstance(data, dict) else None
    if not rows:
        raise SystemExit(f"行がありません: {path}")
    if all(row.get("candidates") is None for row in rows):
        raise SystemExit(f"候補の一覧がありません。ajimee-eval.py を --top 10 で走らせた results.json を渡してください: {path}")
    return rows


def oracle(rows: list, sizes: list) -> dict:
    """並べ替えで取り戻せる上限: 外れた行のうち、許容解が候補の 2〜n 位にある件数 (n ごと)。"""
    total = len(rows)
    hits = sum(1 for row in rows if row["hit"])
    out = {"total": total, "hits": hits, "misses": total - hits, "recoverable": {}}
    for n in sizes:
        out["recoverable"][n] = sum(1 for row in rows
                                    if not row["hit"] and row.get("rank") and 2 <= row["rank"] <= n)
    return out


def guard_model_path(path: str) -> str:
    """ほかのアプリのモデルの置き場にあるファイルは使わない (読み書きしない決まり)。シンボリックリンクは先を見る。"""
    real = os.path.realpath(path)
    if not os.path.isfile(real):
        raise SystemExit(f"モデルのファイルがありません: {path}")
    home = os.path.expanduser("~")
    for part in FOREIGN_MODEL_DIRS:
        if os.path.join(home, part) in real + os.sep or os.sep + part in real + os.sep:
            raise SystemExit(f"ほかのアプリのモデルの置き場にあるファイルは使いません: {real}\n"
                             f"  計測用のフォルダー (例 {DEFAULT_MODEL_DIR}) に置いてください")
    return real


# ---- サーバー (自分で起動して、自分で止める) ----

def free_port() -> int:
    """127.0.0.1 で OS に空きのポートを選ばせる。"""
    with contextlib.closing(socket.socket(socket.AF_INET, socket.SOCK_STREAM)) as sock:
        sock.bind(("127.0.0.1", 0))
        return sock.getsockname()[1]


class Server:
    """llama-server を子プロセスで起動し、with を抜けるとき (例外でも) 止める。"""

    def __init__(self, binary: str, model: str, threads: int = 0, gpu: bool = False, ctx: int = 2048, timeout: float = 180.0):
        self.binary, self.model, self.threads, self.gpu, self.ctx, self.timeout = binary, model, threads, gpu, ctx, timeout
        self.process = None
        self.log = None
        self.port = None
        self.peak_rss_kb = 0

    @property
    def base(self) -> str:
        return f"http://127.0.0.1:{self.port}"

    def __enter__(self):
        self.port = free_port()
        command = [self.binary, "-m", self.model, "--host", "127.0.0.1", "--port", str(self.port),
                   "-c", str(self.ctx), "-np", "1"]
        if not self.gpu:
            command += ["-ngl", "0"]   # 製品の Zenzai と同じく CPU だけで測る (既定)
        if self.threads:
            command += ["-t", str(self.threads)]
        # ログは一時ファイルへ (パイプにすると、llama-server の多いログでバッファが詰まり、サーバーが止まる)
        import tempfile
        self.log = tempfile.TemporaryFile()
        self.process = subprocess.Popen(command, stdout=subprocess.DEVNULL, stderr=self.log,
                                        start_new_session=True)
        try:
            self._wait_ready()
        except BaseException:
            self.stop()
            raise
        return self

    def __exit__(self, *exc):
        self.stop()
        return False

    def _wait_ready(self):
        deadline = time.monotonic() + self.timeout
        while time.monotonic() < deadline:
            if self.process.poll() is not None:
                self.log.seek(0)
                err = self.log.read().decode("utf-8", "replace")[-2000:]
                raise SystemExit(f"llama-server が起動中に終わりました (終了コード {self.process.returncode})。\n{err}")
            try:
                with urllib.request.urlopen(self.base + "/health", timeout=2) as response:
                    if response.status == 200:
                        self._check_identity()
                        return
            except (urllib.error.URLError, ConnectionError, OSError):
                pass
            time.sleep(0.3)
        raise SystemExit(f"llama-server が {self.timeout:.0f} 秒で準備できませんでした")

    def _check_identity(self):
        """答えているのが自分の起動したサーバーかを確かめる (ポートを別のプロセスに取られていないか)。
        /props の model_path が --model と違えば止める。/props が無い版では、子プロセスが生きていることだけを見る。"""
        if self.process.poll() is not None:
            raise SystemExit("起動した llama-server が終わっていて、ほかのプロセスが同じポートで答えています。止めます")
        try:
            with urllib.request.urlopen(self.base + "/props", timeout=5) as response:
                props = json.loads(response.read().decode("utf-8"))
        except (urllib.error.URLError, ValueError, OSError):
            return
        path = props.get("model_path")
        if path and os.path.realpath(path) != os.path.realpath(self.model):
            raise SystemExit(f"答えたサーバーのモデルが違います ({path})。ほかのサーバーには接続しないので止めます")

    def sample_memory(self):
        """子プロセスの常駐メモリ (KB) を読み、最大を覚える。読めなければ何もしない。"""
        if not self.process or self.process.poll() is not None:
            return
        try:
            out = subprocess.run(["ps", "-o", "rss=", "-p", str(self.process.pid)], capture_output=True, text=True, timeout=5)
            value = int(out.stdout.strip() or 0)
            self.peak_rss_kb = max(self.peak_rss_kb, value)
        except (OSError, ValueError, subprocess.SubprocessError):
            pass

    def stop(self):
        try:
            self._terminate()
        finally:
            log = getattr(self, "log", None)
            if log:
                log.close()

    def _terminate(self):
        if not self.process or self.process.poll() is not None:
            return
        try:
            os.killpg(self.process.pid, signal.SIGTERM)
        except (ProcessLookupError, PermissionError):
            self.process.terminate()
        try:
            self.process.wait(timeout=10)
        except subprocess.TimeoutExpired:
            with contextlib.suppress(ProcessLookupError, PermissionError):
                os.killpg(self.process.pid, signal.SIGKILL)
            self.process.wait(timeout=5)

    def chat(self, messages: list, top_logprobs: int) -> dict:
        body = {"messages": messages, "max_tokens": 1, "temperature": 0, "logprobs": True,
                "top_logprobs": top_logprobs, "chat_template_kwargs": {"enable_thinking": False}}
        request = urllib.request.Request(self.base + "/v1/chat/completions", data=json.dumps(body).encode("utf-8"),
                                         headers={"Content-Type": "application/json"})
        with urllib.request.urlopen(request, timeout=120) as response:
            return json.loads(response.read().decode("utf-8"))


# ---- 並べ替え ----

def build_messages(row: dict, candidates: list) -> list:
    lines = []
    if row.get("context"):
        lines.append(f"前の文: {row['context']}")
    if row.get("right_context"):
        lines.append(f"後ろの文: {row['right_context']}")
    lines.append(f"読み: {row['reading']}")
    lines.append("候補:")
    for label, candidate in zip(LABELS, candidates):
        lines.append(f"{label}. {candidate}")
    lines.append("前後の文に照らして、読みの変換として最も自然な候補を選び、記号を 1 文字だけ答えてください。")
    return [
        {"role": "system", "content": "あなたは日本語のかな漢字変換の候補を選ぶ係です。答えは記号 1 文字だけです。"},
        {"role": "user", "content": "\n".join(lines)},
    ]


def label_probs(response: dict, count: int) -> list:
    """答えの最初のトークンの top_logprobs から、記号 A.. ごとの確率を取り出す (無い記号は 0)。
    OpenAI 互換の形 (choices[0].logprobs.content[0].top_logprobs) を読む。トークンの前後の空白は無視する。"""
    probs = [0.0] * count
    try:
        first = response["choices"][0]["logprobs"]["content"][0]
        entries = first.get("top_logprobs") or []
    except (KeyError, IndexError, TypeError):
        return probs
    for entry in entries:
        token = (entry.get("token") or "").strip().rstrip(".").upper()
        if len(token) == 1 and token in LABELS[:count]:
            index = LABELS.index(token)
            logprob = entry.get("logprob")
            if isinstance(logprob, (int, float)) and logprob > -1e9:
                probs[index] += math.exp(logprob)
    return probs


def score_candidates(ask, row: dict, candidates: list) -> list:
    """元の順と逆の順で 2 回聞き、候補ごとの確率を平均する (並び順の偏りを減らす)。ask(messages, n) -> response。"""
    count = len(candidates)
    forward = label_probs(ask(build_messages(row, candidates), count), count)
    reverse_order = list(reversed(candidates))
    backward = label_probs(ask(build_messages(row, reverse_order), count), count)
    backward = list(reversed(backward))
    return [(a + b) / 2 for a, b in zip(forward, backward)]


def choose(candidates: list, scores: list, margin: float) -> str:
    """いちばん確率の高い候補が、元の第一候補より margin 以上高いときだけ入れ替える。全部 0 なら元のまま。"""
    if not candidates:
        return ""
    best = max(range(len(candidates)), key=lambda i: (scores[i], -i))
    if scores[best] <= 0 or best == 0 or scores[best] - scores[0] < margin:
        return candidates[0]
    return candidates[best]


def rerank(rows: list, ask, n: int, margin: float, on_row=None) -> list:
    """行ごとに上位 n 個を並べ替え、ajimee-eval の rows と同じ形の結果を返す。候補が 1 個以下の行は元のまま。"""
    ajimee = load_ajimee()
    out = []
    for row in rows:
        candidates = list(dict.fromkeys(row.get("candidates") or []))[:n]   # 同じ表記の重複は除く (順は保つ)
        start = time.monotonic()
        if len(candidates) >= 2 and candidates[0] == row["top"]:
            scores = score_candidates(ask, row, candidates)
            top = choose(candidates, scores, margin)
        else:
            scores, top = None, row["top"]
        ms = (time.monotonic() - start) * 1000
        accepted = row["accepted"]
        out.append({**row, "top": top, "hit": top in accepted, "cer": ajimee.min_cer(accepted, top),
                    "ms": ms, "scores": scores, "original_top": row["top"]})
        if on_row:
            on_row()
    return out


def quantile(values: list, ratio: float) -> float:
    values = sorted(values)
    return values[max(0, math.ceil(round(len(values) * ratio, 9)) - 1)] if values else 0.0


def write_results(rows: list, out_dir: str, summary: dict):
    """ajimee-eval.py の rows.tsv と同じ列 (--compare でそのまま突き合わせられる) と results.json を書く。"""
    os.makedirs(out_dir, exist_ok=True)
    with open(os.path.join(out_dir, "rows.tsv"), "w", encoding="utf-8") as handle:
        handle.write("id\thit\tcer\tms\thas_context\ttop\taccepted\treading\trank\thas_right_context\tsource\n")
        for row in rows:
            handle.write(f"{row['id']}\t{1 if row['hit'] else 0}\t{row['cer']:.3f}\t{row['ms']:.1f}\t"
                         f"{1 if row.get('has_context') else 0}\t{row['top']}\t{'|'.join(row['accepted'])}\t{row['reading']}\t"
                         f"\t{1 if row.get('has_right_context') else 0}\t{row.get('source') or ''}\n")
    with open(os.path.join(out_dir, "results.json"), "w", encoding="utf-8") as handle:
        json.dump({"summary": summary, "rows": rows}, handle, ensure_ascii=False, indent=1)


def main(argv=None) -> int:
    parser = argparse.ArgumentParser(description="汎用ローカル LLM で変換の候補を並べ替えて測る (要件 057。計測だけ)")
    parser.add_argument("--results", required=True, help="ajimee-eval.py を --top 10 で走らせた results.json")
    parser.add_argument("--oracle", action="store_true", help="上限だけを出す (LLM は使わない)")
    parser.add_argument("--sizes", default="2,3,5,10", help="--oracle で見る候補の数 (カンマ区切り)")
    parser.add_argument("--model", help="GGUF のパス (計測用のフォルダーに置く。例 " + DEFAULT_MODEL_DIR + ")")
    parser.add_argument("--server-bin", default=None, help="llama-server のパス (既定: PATH の llama-server。Homebrew の llama.cpp)")
    parser.add_argument("--n", type=int, default=5, help="並べ替える候補の数 (2〜10)")
    parser.add_argument("--margin", type=float, default=0.0, help="元の第一候補より、この確率以上高いときだけ入れ替える (0〜1)")
    parser.add_argument("--threads", type=int, default=0, help="llama-server のスレッド数 (0 = 既定)")
    parser.add_argument("--gpu", action="store_true", help="GPU (Metal) を使う (既定は製品と同じ CPU だけ)")
    parser.add_argument("--limit", type=int, default=0, help="測る行数 (0 = 全部)")
    parser.add_argument("--label", default="rerank", help="結果のラベル")
    parser.add_argument("--out", default=None, help="結果の出力フォルダー (リポジトリの外を推奨)")
    args = parser.parse_args(argv)

    rows = load_rows(args.results)
    if args.limit:
        rows = rows[:args.limit]

    if args.oracle:
        sizes = sorted({int(s) for s in args.sizes.split(",") if s.strip()})
        info = oracle(rows, sizes)
        print(f"全 {info['total']} 行、第一候補で正解 {info['hits']} 行、外れ {info['misses']} 行")
        for n, count in info["recoverable"].items():
            print(f"  上位 {n} 個を並べ替えたときの上限: 外れのうち {count} 行 (正解率の上限 {(info['hits'] + count) / info['total'] * 100:.1f}%)")
        if args.out:
            os.makedirs(args.out, exist_ok=True)
            with open(os.path.join(args.out, "oracle.json"), "w", encoding="utf-8") as handle:
                json.dump(info, handle, ensure_ascii=False, indent=1)
        return 0

    if not args.model:
        raise SystemExit("--model を指定してください (--oracle のときは要りません)")
    if not args.out:
        raise SystemExit("--out を指定してください")
    if not 2 <= args.n <= len(LABELS):
        raise SystemExit(f"--n は 2〜{len(LABELS)} で指定してください")
    if not 0 <= args.margin <= 1:
        raise SystemExit("--margin は 0〜1 で指定してください")
    model = guard_model_path(args.model)
    binary = args.server_bin or shutil.which("llama-server")
    if not binary:
        raise SystemExit("llama-server が見つかりません (Homebrew なら brew install llama.cpp)。--server-bin でも指定できます")

    with Server(binary, model, threads=args.threads, gpu=args.gpu) as server:
        server.sample_memory()
        ask = lambda messages, count: server.chat(messages, top_logprobs=max(count * 2, 10))
        results = rerank(rows, ask, args.n, args.margin, on_row=server.sample_memory)
        peak = server.peak_rss_kb

    timed = [row["ms"] for row in results if row["scores"] is not None]
    hits = sum(1 for row in results if row["hit"])
    base_hits = sum(1 for row in rows if row["hit"])
    summary = {
        "label": args.label, "model": os.path.basename(model), "n": args.n, "margin": args.margin,
        "device": "GPU" if args.gpu else "CPU", "method": "選択式 (記号 1 文字の確率、元の順と逆の順の平均)",
        "total": len(results), "hits": hits, "base_hits": base_hits,
        "changed": sum(1 for row in results if row["top"] != row["original_top"]),
        "rerank_ms_p50": quantile(timed, 0.5), "rerank_ms_p95": quantile(timed, 0.95),
        "server_peak_rss_mb": round(peak / 1024, 1) if peak else None,
    }
    write_results(results, args.out, summary)
    print(f"{args.label}: {hits}/{len(results)} (元 {base_hits})、入れ替え {summary['changed']} 行、"
          f"並べ替え 1 行 p50 {summary['rerank_ms_p50']:.0f} ms / p95 {summary['rerank_ms_p95']:.0f} ms、"
          f"llama-server の最大メモリ {summary['server_peak_rss_mb']} MB")
    print(f"詳細: {os.path.join(args.out, 'rows.tsv')} (ajimee-eval.py --compare で McNemar)")
    return 0


if __name__ == "__main__":
    sys.exit(main())
