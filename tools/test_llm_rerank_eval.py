#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""tools/llm-rerank-eval.py (要件 057) の自己テスト。python3 tools/test_llm_rerank_eval.py
(LLM も llama.cpp も使わない。llama-server は、決まった答えを返す偽のサーバー (Python) で置き換える)"""

import contextlib
import importlib.util
import io
import json
import os
import stat
import sys
import tempfile
import textwrap
import time
import unittest

sys.dont_write_bytecode = True  # tools/__pycache__ を作らない
HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("llm_rerank_eval", os.path.join(HERE, "llm-rerank-eval.py"))
lr = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lr)

# 偽の llama-server: 引数の -m / --host / --port を受け、/health・/props・/v1/chat/completions に答える。
# 答えは「候補の行のうち "正" を含むもの」の記号に確率 0.9、ほかに 0.1 を割り振る。
# 起動したことを、FAKE_LOG に「pid host port model」の 1 行で書く。
FAKE_SERVER = textwrap.dedent(r'''
    #!/usr/bin/env python3
    import json, math, os, sys
    from http.server import BaseHTTPRequestHandler, HTTPServer
    args = sys.argv[1:]
    def opt(name):
        return args[args.index(name) + 1]
    model, host, port = opt("-m"), opt("--host"), int(opt("--port"))
    with open(os.environ["FAKE_LOG"], "a") as log:
        log.write(f"{os.getpid()} {host} {port} {model} {' '.join(args)}\n")
    class H(BaseHTTPRequestHandler):
        def log_message(self, *a):
            pass
        def send(self, obj):
            body = json.dumps(obj).encode()
            self.send_response(200)
            self.send_header("Content-Type", "application/json")
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)
        def do_GET(self):
            if self.path == "/health":
                self.send({"status": "ok"})
            elif self.path == "/props":
                self.send({"model_path": os.environ.get("FAKE_PROPS_MODEL", model)})
            else:
                self.send_error(404)
        def do_POST(self):
            body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            text = body["messages"][-1]["content"]
            entries = []
            for line in text.split("\n"):
                if len(line) > 2 and line[1] == "." and line[0] in "ABCDEFGHIJ":
                    p = 0.9 if "正" in line else 0.1
                    entries.append({"token": " " + line[0], "logprob": math.log(p)})
            self.send({"choices": [{"logprobs": {"content": [{"token": "A", "top_logprobs": entries}]}}]})
    HTTPServer((host, port), H).serve_forever()
''').lstrip()


def row(id_, top, accepted, candidates, rank=None, context=""):
    return {"id": id_, "reading": "よみ", "context": context, "has_context": bool(context), "right_context": "",
            "has_right_context": False, "source": "", "top": top, "accepted": accepted,
            "hit": top in accepted, "candidates": candidates, "rank": rank, "cer": 0.0, "ms": 1.0}


class OracleTests(unittest.TestCase):
    def test_counts_only_misses_with_answer_in_rank_2_to_n(self):
        rows = [
            row("1", "正", ["正"], ["正", "誤"], rank=1),        # 当たり: 数えない
            row("2", "誤", ["正"], ["誤", "正"], rank=2),        # 2 位
            row("3", "誤", ["正"], ["誤", "x", "y", "正"], rank=4),
            row("4", "誤", ["正"], ["誤", "x"], rank=0),         # 候補に無い
        ]
        info = lr.oracle(rows, [2, 3, 5])
        self.assertEqual((info["total"], info["hits"], info["misses"]), (4, 1, 3))
        self.assertEqual(info["recoverable"], {2: 1, 3: 1, 5: 2})


class ParseTests(unittest.TestCase):
    def test_label_probs_reads_openai_shape_and_ignores_spaces_and_other_tokens(self):
        response = {"choices": [{"logprobs": {"content": [{"top_logprobs": [
            {"token": " B", "logprob": -0.1}, {"token": "A.", "logprob": -2.3}, {"token": "答", "logprob": -1.0},
            {"token": "Z", "logprob": -0.5}]}]}}]}
        probs = lr.label_probs(response, 3)
        self.assertAlmostEqual(probs[1], 0.904837, places=5)
        self.assertAlmostEqual(probs[0], 0.100259, places=5)
        self.assertEqual(probs[2], 0.0)

    def test_label_probs_returns_zeros_for_unexpected_shape(self):
        self.assertEqual(lr.label_probs({"content": "A"}, 2), [0.0, 0.0])

    def test_choose_keeps_original_unless_better_by_margin(self):
        self.assertEqual(lr.choose(["a", "b"], [0.4, 0.6], 0.0), "b")
        self.assertEqual(lr.choose(["a", "b"], [0.4, 0.6], 0.3), "a")
        self.assertEqual(lr.choose(["a", "b"], [0.0, 0.0], 0.0), "a")
        self.assertEqual(lr.choose(["a", "b"], [0.5, 0.5], 0.0), "a")   # 同点は元の順

    def test_score_averages_forward_and_reversed_order(self):
        asked = []

        def ask(messages, count):
            asked.append(messages[-1]["content"])
            # 並び順に関係なく、いつも A を選ぶ偏った LLM
            return {"choices": [{"logprobs": {"content": [{"top_logprobs": [{"token": "A", "logprob": 0.0}]}]}}]}
        scores = lr.score_candidates(ask, row("1", "x", ["y"], ["x", "y"]), ["x", "y"])
        self.assertEqual(len(asked), 2)
        self.assertIn("A. x", asked[0])
        self.assertIn("A. y", asked[1])
        self.assertEqual(scores, [0.5, 0.5])   # 偏りは打ち消し合い、元の第一候補が残る

    def test_rerank_skips_rows_with_one_candidate_or_mismatched_top(self):
        calls = []

        def ask(messages, count):
            calls.append(1)
            return {"choices": [{"logprobs": {"content": [{"top_logprobs": []}]}}]}
        rows = [row("1", "a", ["a"], ["a"]), row("2", "a", ["b"], ["c", "a"])]
        out = lr.rerank(rows, ask, 5, 0.0)
        self.assertEqual(calls, [])
        self.assertEqual([r["top"] for r in out], ["a", "a"])
        self.assertTrue(all(r["scores"] is None for r in out))


class GuardTests(unittest.TestCase):
    def test_rejects_models_in_other_apps_folders(self):
        with tempfile.TemporaryDirectory() as d:
            for sub in (".ollama/models/blobs", ".cache/huggingface/hub", ".lmstudio/models"):
                folder = os.path.join(d, sub)
                os.makedirs(folder)
                path = os.path.join(folder, "m.gguf")
                open(path, "w").close()
                with self.assertRaises(SystemExit, msg=sub):
                    lr.guard_model_path(path)

    def test_rejects_symlink_into_other_apps_folder_and_accepts_own_folder(self):
        with tempfile.TemporaryDirectory() as d:
            foreign = os.path.join(d, ".ollama", "m.gguf")
            os.makedirs(os.path.dirname(foreign))
            open(foreign, "w").close()
            link = os.path.join(d, "link.gguf")
            os.symlink(foreign, link)
            with self.assertRaises(SystemExit):
                lr.guard_model_path(link)
            own = os.path.join(d, "meltype-eval", "llm", "m.gguf")
            os.makedirs(os.path.dirname(own))
            open(own, "w").close()
            self.assertEqual(lr.guard_model_path(own), os.path.realpath(own))

    def test_free_port_is_loopback_and_nonzero(self):
        self.assertGreater(lr.free_port(), 0)


class ServerTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.fake = os.path.join(self.dir.name, "llama-server")
        with open(self.fake, "w") as handle:
            handle.write(f"#!{sys.executable}\n" + FAKE_SERVER.split("\n", 1)[1])
        os.chmod(self.fake, os.stat(self.fake).st_mode | stat.S_IXUSR)
        self.log = os.path.join(self.dir.name, "log.txt")
        os.environ["FAKE_LOG"] = self.log
        os.environ.pop("FAKE_PROPS_MODEL", None)
        self.model = os.path.join(self.dir.name, "m.gguf")
        open(self.model, "w").close()

    def tearDown(self):
        os.environ.pop("FAKE_LOG", None)
        os.environ.pop("FAKE_PROPS_MODEL", None)
        self.dir.cleanup()

    def logged(self):
        with open(self.log) as handle:
            return handle.read().split()

    @staticmethod
    def alive(pid: int) -> bool:
        try:
            os.kill(pid, 0)
        except ProcessLookupError:
            return False
        # 終わったが回収されていない (ゾンビ) のは生きていない扱い
        with contextlib.suppress(OSError):
            with open(f"/proc/{pid}/stat") as handle:
                return handle.read().split()[2] != "Z"
        return True

    def test_starts_on_loopback_free_port_cpu_only_and_stops_after_with(self):
        with lr.Server(self.fake, self.model, timeout=20) as server:
            pid, host, port = self.logged()[:3]
            self.assertEqual(host, "127.0.0.1")
            self.assertEqual(int(port), server.port)
            self.assertIn("-ngl 0", " ".join(self.logged()[4:]))
            self.assertTrue(self.alive(int(pid)))
        time.sleep(0.2)
        self.assertFalse(self.alive(int(pid)))

    def test_stops_even_when_an_error_happens_inside(self):
        with self.assertRaises(RuntimeError):
            with lr.Server(self.fake, self.model, timeout=20):
                pid = int(self.logged()[0])
                raise RuntimeError("途中の失敗")
        time.sleep(0.2)
        self.assertFalse(self.alive(pid))

    def test_refuses_when_answering_server_has_another_model(self):
        os.environ["FAKE_PROPS_MODEL"] = "/somewhere/else.gguf"
        with self.assertRaises(SystemExit):
            with lr.Server(self.fake, self.model, timeout=20):
                pass
        pid = int(self.logged()[0])
        time.sleep(0.2)
        self.assertFalse(self.alive(pid))

    def test_end_to_end_reranks_and_writes_compare_ready_rows(self):
        rows = [
            row("1", "誤り", ["正しい"], ["誤り", "正しい"], rank=2),
            row("2", "正解", ["正解"], ["正解", "せいかい"], rank=1),
            row("3", "誤", ["x"], ["誤"], rank=0),
        ]
        results = os.path.join(self.dir.name, "results.json")
        with open(results, "w", encoding="utf-8") as handle:
            json.dump({"summary": {}, "rows": rows}, handle, ensure_ascii=False)
        out = os.path.join(self.dir.name, "out")
        with contextlib.redirect_stdout(io.StringIO()):
            code = lr.main(["--results", results, "--model", self.model, "--server-bin", self.fake, "--out", out, "--n", "5"])
        self.assertEqual(code, 0)
        with open(os.path.join(out, "results.json"), encoding="utf-8") as handle:
            data = json.load(handle)
        self.assertEqual([r["top"] for r in data["rows"]], ["正しい", "正解", "誤"])
        self.assertEqual((data["summary"]["hits"], data["summary"]["base_hits"], data["summary"]["changed"]), (2, 1, 1))
        with open(os.path.join(out, "rows.tsv"), encoding="utf-8") as handle:
            lines = handle.read().rstrip("\n").split("\n")
        self.assertEqual(lines[0].split("\t")[:7], ["id", "hit", "cer", "ms", "has_context", "top", "accepted"])
        self.assertTrue(all(len(line.split("\t")) == 11 for line in lines))
        pid = int(self.logged()[0])
        time.sleep(0.2)
        self.assertFalse(self.alive(pid))


if __name__ == "__main__":
    unittest.main()
