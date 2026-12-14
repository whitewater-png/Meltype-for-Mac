#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""tools/llm-correct-eval.py (要件 059) の自己テスト。python3 tools/test_llm_correct_eval.py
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
spec = importlib.util.spec_from_file_location("llm_correct_eval", os.path.join(HERE, "llm-correct-eval.py"))
lc = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lc)

# 偽の llama-server: 「変換結果: X」があれば X の「誤」を「正」に直して返す。無ければ (直接変換) 読みをそのまま返す。
FAKE_SERVER = textwrap.dedent(r'''
    import json, os, sys
    from http.server import BaseHTTPRequestHandler, HTTPServer
    args = sys.argv[1:]
    if "--version" in args:
        print("version: 0 (fake)")
        sys.exit(0)
    def opt(name):
        return args[args.index(name) + 1]
    model, host, port = opt("-m"), opt("--host"), int(opt("--port"))
    with open(os.environ["FAKE_LOG"], "a") as log:
        log.write(f"{os.getpid()} {host} {port} {' '.join(args)}\n")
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
                self.send({"model_path": model})
            else:
                self.send_error(404)
        def do_POST(self):
            body = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            fields = dict(line.split(": ", 1) for line in body["messages"][-1]["content"].split("\n") if ": " in line)
            if os.environ.get("FAKE_DIE_ON") == fields["読み"]:
                os._exit(1)   # 途中で落ちるサーバー
            answer = fields["変換結果"].replace("誤", "正") if "変換結果" in fields else fields["読み"]
            self.send({"choices": [{"message": {"content": "答え: 「" + answer + "」\n補足です"}, "finish_reason": "stop"}]})
    HTTPServer((host, port), H).serve_forever()
''').lstrip()


def row(id_, reading, top, accepted, context=""):
    return {"id": id_, "reading": reading, "context": context, "has_context": bool(context), "right_context": "",
            "has_right_context": False, "source": "", "top": top, "accepted": accepted, "hit": top in accepted,
            "candidates": None, "rank": None, "cer": 0.0, "ms": 10.0}


class AnswerTests(unittest.TestCase):
    def test_clean_answer_takes_first_line_and_strips_prefix_quotes_and_think(self):
        self.assertEqual(lc.clean_answer("答え: 「今日は晴れ」\n説明"), "今日は晴れ")
        self.assertEqual(lc.clean_answer("<think>考え中</think>\n\n今日は晴れ"), "今日は晴れ")
        self.assertEqual(lc.clean_answer("\n  \n"), "")
        self.assertEqual(lc.clean_answer("<think>\n考えの途中で切れた"), "")       # 閉じていない思考は空
        self.assertEqual(lc.clean_answer("**今日\tは晴れ**"), "今日 は晴れ")       # 強調の印を外し、タブは空白に

    def test_kana_skeleton_accepts_kanji_swaps_and_rejects_paraphrase(self):
        reading = "きょうははれです"
        self.assertTrue(lc.kana_skeleton_ok(reading, "今日は晴れです"))
        self.assertTrue(lc.kana_skeleton_ok(reading, "京は張れです"))          # 漢字の取り違えは通る (目安の検査)
        self.assertFalse(lc.kana_skeleton_ok(reading, "今日は晴れでした"))      # 足された「した」
        self.assertTrue(lc.kana_skeleton_ok("こーひーをのむ", "コーヒーを飲む"))  # カタカナと長音
        self.assertTrue(lc.kana_skeleton_ok("う\u309bぃっつにのる", "ヴィッツに乗る"))   # 読みの側が「う゛」の形
        self.assertTrue(lc.kana_skeleton_ok("さんかげつ", "3ヶ月"))
        self.assertTrue(lc.kana_skeleton_ok("いっかしょ", "一ヵ所"))
        self.assertFalse(lc.kana_skeleton_ok("さんにん", "3ヶ月"))

    def test_messages_show_zenzai_answer_only_in_correct_mode(self):
        r = row("1", "よみ", "読み", ["読み"], context="前")
        correct = lc.build_messages("correct", r)[-1]["content"]
        generate = lc.build_messages("generate", r)[-1]["content"]
        self.assertIn("変換結果: 読み", correct)
        self.assertNotIn("変換結果", generate)
        self.assertIn("前の文: 前", generate)

    def test_default_prompt_v1_is_unchanged(self):
        # 既定 (v1) は、聞き方を足す前と同じ: システム文 1 つ + 問い 1 つ、例は無い
        r = row("1", "よみ", "読み", ["読み"], context="前")
        for mode in ("correct", "generate"):
            messages = lc.build_messages(mode, r)
            self.assertEqual(messages, lc.build_messages(mode, r, "v1"))
            self.assertEqual([m["role"] for m in messages], ["system", "user"])
            self.assertEqual(messages[0]["content"], lc.SYSTEM[mode])
        self.assertEqual(lc.build_messages("correct", r)[-1]["content"],
                         "前の文: 前\n読み: よみ\n変換結果: 読み\n"
                         "変換結果の表記 (漢字・カタカナ・ひらがな) の誤りだけを直した文を、1 行で答えてください。誤りが無ければ、そのまま答えてください。")

    def test_fewshot_shows_examples_as_pairs_and_keeps_question_last(self):
        r = row("1", "よみ", "読み", ["読み"], context="前")
        messages = lc.build_messages("correct", r, "fewshot")
        roles = [m["role"] for m in messages]
        self.assertEqual(roles, ["system"] + ["user", "assistant"] * len(lc.CORRECT_EXAMPLES) + ["user"])
        self.assertEqual(messages[-1]["content"], lc.build_messages("correct", r)[-1]["content"])
        # 「そのまま返す例」が半分以上
        same = sum(1 for example, answer in lc.CORRECT_EXAMPLES if example["top"] == answer)
        self.assertGreaterEqual(same * 2, len(lc.CORRECT_EXAMPLES))
        generate = lc.build_messages("generate", r, "fewshot")
        self.assertEqual(len(generate), 1 + 2 * len(lc.GENERATE_EXAMPLES) + 1)
        self.assertTrue(all("変換結果" not in m["content"] for m in generate if m["role"] == "user"))

    def test_fewshot_noreading_hides_reading_everywhere_and_is_correct_only(self):
        r = row("1", "よみ", "読み", ["読み"], context="前")
        messages = lc.build_messages("correct", r, "fewshot-noreading")
        self.assertEqual(messages[0]["content"], lc.SYSTEM_NOREADING)
        self.assertTrue(all("読み:" not in m["content"] for m in messages))
        self.assertIn("変換結果: 読み", messages[-1]["content"])
        self.assertIn("前の文: 前", messages[-1]["content"])
        with self.assertRaises(ValueError):
            lc.build_messages("generate", r, "fewshot-noreading")
        with self.assertRaises(ValueError):
            lc.build_messages("correct", r, "other")


class RunTests(unittest.TestCase):
    def test_counts_fixed_and_broken_and_status(self):
        rows = [
            row("1", "せいかい", "誤解", ["正解"]),      # 直る
            row("2", "あたり", "当たり", ["当たり"]),    # そのまま
            row("3", "こわす", "壊す", ["壊す"]),        # 壊される (言い換え)
            row("4", "から", "空", ["空"]),              # 答えが空
        ]
        answers = {"1": "正解", "2": "当たり", "3": "破壊しました", "4": ""}

        def ask(messages, max_tokens):
            reading = [l for l in messages[-1]["content"].split("\n") if l.startswith("読み: ")][0][4:]
            return answers[[r["id"] for r in rows if r["reading"] == reading][0]]
        out = lc.run(rows, "correct", ask, reject_mismatch=False)
        self.assertEqual([r["status"] for r in out], ["changed", "unchanged", "mismatch", "empty"])
        s = lc.summarize(out)
        self.assertEqual((s["hits"], s["base_hits"], s["fixed"], s["broken"]), (3, 3, 1, 1))
        self.assertEqual((s["fixed_ids"], s["broken_ids"]), (["1"], ["3"]))
        self.assertGreaterEqual(out[0]["ms"], 10.0)   # 直しは元の変換の時間を含む
        rejected = lc.run(rows, "correct", ask, reject_mismatch=True)
        self.assertEqual((rejected[2]["status"], rejected[2]["top"], rejected[2]["hit"]), ("rejected", "壊す", True))

    def test_failed_truncated_and_same_answer_rows_keep_original(self):
        import urllib.error
        base = row("1", "あたり", "当たり", ["当たり"])

        def boom(messages, max_tokens):
            raise urllib.error.URLError("時間切れ")
        out = lc.run([base], "correct", boom, reject_mismatch=False)[0]
        self.assertEqual((out["status"], out["top"], out["hit"]), ("error", "当たり", True))
        cut = lc.run([base], "correct", lambda m, n: ("当た", "length"), reject_mismatch=False)[0]
        self.assertEqual((cut["status"], cut["top"]), ("truncated", "当たり"))
        # 元の第一候補が骨組みの検査を通らない形でも、同じ答えなら unchanged (rejected にしない)
        odd = row("2", "よみ", "別の文", ["別の文"])
        same = lc.run([odd], "correct", lambda m, n: ("別の文", "stop"), reject_mismatch=True)[0]
        self.assertEqual(same["status"], "unchanged")
        self.assertEqual(lc.summarize([out, cut, same])["rows_by_status"]["error"], 1)

    def test_generate_mode_time_excludes_original_conversion(self):
        out = lc.run([row("1", "よみ", "読み", ["読み"])], "generate", lambda m, n: "読み", reject_mismatch=False)[0]
        self.assertAlmostEqual(out["ms"], out["llm_ms"], places=6)


class ServerTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.TemporaryDirectory()
        self.fake = os.path.join(self.dir.name, "llama-server")
        with open(self.fake, "w") as handle:
            handle.write(f"#!{sys.executable}\n" + FAKE_SERVER)
        os.chmod(self.fake, os.stat(self.fake).st_mode | stat.S_IXUSR)
        self.log = os.path.join(self.dir.name, "log.txt")
        os.environ["FAKE_LOG"] = self.log
        self.model = os.path.join(self.dir.name, "m.gguf")
        open(self.model, "w").close()

    def tearDown(self):
        os.environ.pop("FAKE_LOG", None)
        self.dir.cleanup()

    @staticmethod
    def alive(pid: int) -> bool:
        try:
            os.kill(pid, 0)
        except ProcessLookupError:
            return False
        with contextlib.suppress(OSError):
            with open(f"/proc/{pid}/stat") as handle:
                return handle.read().split()[2] != "Z"
        return True

    def test_server_dying_midway_stops_early_and_exits_nonzero(self):
        rows = [row("1", "せいかい", "誤解", ["正解"]), row("2", "おちる", "落ちる", ["落ちる"]), row("3", "のこり", "残り", ["残り"])]
        results = os.path.join(self.dir.name, "results.json")
        with open(results, "w", encoding="utf-8") as handle:
            json.dump({"summary": {}, "rows": rows}, handle, ensure_ascii=False)
        out = os.path.join(self.dir.name, "out-die")
        os.environ["FAKE_DIE_ON"] = "おちる"
        try:
            with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()) as err:
                code = lc.main(["--mode", "correct", "--results", results, "--model", self.model, "--server-bin", self.fake, "--out", out])
        finally:
            os.environ.pop("FAKE_DIE_ON", None)
        self.assertEqual(code, 1)
        self.assertIn("打ち切り", err.getvalue())
        with open(os.path.join(out, "results.json"), encoding="utf-8") as handle:
            data = json.load(handle)
        self.assertEqual([r["status"] for r in data["rows"]], ["changed", "error"])   # 3 行目は測っていない
        self.assertEqual((data["summary"]["complete"], data["summary"]["requested_rows"]), (False, 3))

    def run_main(self, mode, extra=()):
        rows = [row("1", "せいかい", "誤解", ["正解"]), row("2", "あたり", "当たり", ["当たり"])]
        results = os.path.join(self.dir.name, "results.json")
        with open(results, "w", encoding="utf-8") as handle:
            json.dump({"summary": {}, "rows": rows}, handle, ensure_ascii=False)
        out = os.path.join(self.dir.name, "out-" + mode)
        with contextlib.redirect_stdout(io.StringIO()):
            code = lc.main(["--mode", mode, "--results", results, "--model", self.model, "--server-bin", self.fake, "--out", out, *extra])
        self.assertEqual(code, 0)
        with open(os.path.join(out, "results.json"), encoding="utf-8") as handle:
            data = json.load(handle)
        with open(os.path.join(out, "rows.tsv"), encoding="utf-8") as handle:
            lines = handle.read().rstrip("\n").split("\n")
        return data, lines

    def test_correct_mode_end_to_end_and_server_is_stopped(self):
        data, lines = self.run_main("correct")
        self.assertEqual([r["top"] for r in data["rows"]], ["正解", "当たり"])
        self.assertEqual((data["summary"]["hits"], data["summary"]["fixed"], data["summary"]["broken"]), (2, 1, 0))
        self.assertEqual(data["summary"]["device"], "CPU")
        self.assertTrue(all(len(line.split("\t")) == 11 for line in lines))   # ajimee-eval.py --compare が読める形
        with open(self.log) as handle:
            first = handle.read().split()
        self.assertEqual(first[1], "127.0.0.1")
        time.sleep(0.2)
        self.assertFalse(self.alive(int(first[0])))

    def test_generate_mode_and_gpu_flag(self):
        data, _ = self.run_main("generate", ("--gpu",))
        self.assertEqual([r["top"] for r in data["rows"]], ["せいかい", "あたり"])   # 偽のサーバーは読みを返す
        self.assertEqual((data["summary"]["hits"], data["summary"]["broken"], data["summary"]["device"]), (0, 1, "GPU"))
        with open(self.log) as handle:
            self.assertIn("-ngl 99", handle.read())


if __name__ == "__main__":
    unittest.main()
