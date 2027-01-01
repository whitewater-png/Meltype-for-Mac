#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
# Copyright (C) 2026 Yukishiro
#
# 入れ替えのとき、前の IME が終わってから辞書の管理画面を閉じるか確かめる (要件 198)。Linux でも動く。
# 対象: mac/install.sh・mac/build.sh・mac/pkg/scripts/postinstall。
# 止める部分だけを取り出し、pgrep・pkill・killall を偽物に替えて bash で実行する。本物の Meltype には触れない。
# 実機で IME が起動し直すか (macOS の起動役の動き) は、ここでは分からない。
import os
import re
import stat
import subprocess
import tempfile
import threading
import time
import unittest

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
SCRIPTS = ["mac/install.sh", "mac/build.sh", "mac/pkg/scripts/postinstall"]
FUNCTION = re.compile(r"^wait_for_exit\(\) \{\n.*?^\}\n", re.M | re.S)
BLOCK = re.compile(r"^ *old_ime=.*?^ *pkill [^\n]*MeltypeDictionary\.app/[^\n]*\n", re.M | re.S)

# 偽の止めるコマンド。IME: $DELAY 秒後に身代わりを終わらせる (空なら止まらない IME のつもり)。管理画面: 閉じた時刻を書く。
FAKE_STOP = """#!/bin/bash
if [[ "$*" == *MeltypeDictionary.app/* ]]; then
    touch "$OUT"
elif [[ "$*" == *Meltype* && -n "$DELAY" ]]; then
    (sleep "$DELAY"; kill "$PID") >/dev/null 2>&1 &
fi
"""
FAKE_PGREP = """#!/bin/bash
echo "$*" >> "$OUT.pgrep"
[[ -n "$PID" ]] || exit 1
echo "$PID"
"""

LAST_PGREP = []   # 最後の run() で pgrep に渡った引数


def run(script, alive=True, delay="0.5"):
    """(前の IME が終わってから管理画面を閉じるまでの秒, 全体の秒, 終了コード)。IME が終わらなければ最初の値は None。"""
    with open(os.path.join(ROOT, script), encoding="utf-8") as f:
        text = f.read()
    functions, blocks = FUNCTION.findall(text), BLOCK.findall(text)
    assert len(functions) == 1 and len(blocks) == 1, "%s: 止める部分を取り出せない" % script
    with tempfile.TemporaryDirectory() as work:
        for name, body in (("pgrep", FAKE_PGREP), ("pkill", FAKE_STOP), ("killall", FAKE_STOP)):
            path = os.path.join(work, name)
            with open(path, "w", encoding="utf-8") as f:
                f.write(body)
            os.chmod(path, os.stat(path).st_mode | stat.S_IXUSR)
        ended = []
        ime = subprocess.Popen(["sleep", "60"]) if alive else None
        if ime:
            watcher = threading.Thread(target=lambda: (ime.wait(), ended.append(time.time())))
            watcher.start()
        out = os.path.join(work, "closed")
        env = {"PATH": work + ":/usr/bin:/bin", "OUT": out, "PID": str(ime.pid) if ime else "", "DELAY": delay}
        program = 'set -euo pipefail\nTARGET=/t; APP=/t/Meltype.app; CONSOLE_UID=501\n' + functions[0] + blocks[0]
        try:
            start = time.time()
            code = subprocess.run(["/bin/bash", "-c", program], env=env, timeout=30).returncode
            total = time.time() - start
            still_running = ime is not None and ime.poll() is None
        finally:
            if ime:
                if ime.poll() is None:
                    ime.kill()
                watcher.join()
        closed = os.stat(out).st_mtime
        with open(out + ".pgrep", encoding="utf-8") as f:
            LAST_PGREP[:] = f.read().splitlines()
        return (None if not ime or still_running else closed - ended[0]), total, code


class InstallStopOrder(unittest.TestCase):
    def test_dictionary_closes_after_ime_exit(self):
        for script in SCRIPTS:
            with self.subTest(script):
                gap, _, code = run(script)
                self.assertEqual(code, 0)
                self.assertIsNotNone(gap, "前の IME が動いているうちに管理画面を閉じた")
                self.assertGreater(gap, 0.8)

    def test_no_wait_when_ime_is_not_running(self):
        for script in SCRIPTS:
            with self.subTest(script):
                _, total, code = run(script, alive=False)
                self.assertEqual(code, 0)
                self.assertLess(total, 0.8)

    def test_finds_the_right_ime(self):
        """install.sh: 更新機能では IME が祖先なので -a が要る (無いと番号が取れず、待たない)。postinstall: root で動くので、ログイン中の人のものだけ。"""
        user = str(os.getuid())
        for script, expected in zip(SCRIPTS, ("-a -U %s -x Meltype" % user, "-U %s -x Meltype" % user, "-U 501 -x Meltype")):
            with self.subTest(script):
                run(script, alive=False)
                self.assertEqual(LAST_PGREP, [expected])

    def test_gives_up_when_ime_does_not_exit(self):
        for script in SCRIPTS:
            with self.subTest(script):
                gap, total, code = run(script, delay="")
                self.assertEqual(code, 0)
                self.assertIsNone(gap)
                self.assertGreater(total, 5)
                self.assertLess(total, 12)


if __name__ == "__main__":
    unittest.main()
