#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""tools/upstream_words.py の自己テスト (本家のクローンも通信も使わない)。python3 tools/test_upstream_words.py"""

import contextlib
import io
import os
import pathlib
import sys
import tempfile
import unittest

sys.dont_write_bytecode = True  # tools/__pycache__ を作らない
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import upstream_words as w  # noqa: E402


class UpstreamWordsTests(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = pathlib.Path(folder.name)

    def write(self, name, text):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
        return path

    def test_reads_both_formats(self):
        self.write("dictionaries/candidates.txt", "# 見出し\nたか 高 鷹 # 注\n")
        self.write("dictionaries/brands.txt", "るいびとん\tLouis Vuitton\n")
        self.write("dictionaries/terms-it.txt", "あいおー\tIO\n")
        self.assertEqual(w.mac_pairs(self.root), {("たか", "高"), ("たか", "鷹"), ("るいびとん", "Louis Vuitton"), ("あいおー", "IO")})
        path = self.write("up.txt", "# 注\nLouis Vuitton\tCLASS PROPER_NOUN\tSPELLING louisvuitton\tREADING るいびとん\tREADING るいゔぃとん SHORTENED\n")
        self.assertEqual(list(w.upstream_pairs(path)), [("るいびとん", "Louis Vuitton"), ("るいゔぃとん", "Louis Vuitton")])

    def test_missing_excludes_known_skipped_and_repeated(self):
        upstream = [("た", "多"), ("た", "他"), ("か", "可"), ("き", "木"), ("き", "気"), ("た", "多")]
        self.assertEqual(list(w.missing(upstream, {("た", "他")}, {("か", "可"), ("き", "*")})), [("た", "多")])

    def test_bad_arguments(self):
        with contextlib.redirect_stderr(io.StringIO()):
            self.assertEqual(w.main([]), 2)
            self.assertEqual(w.main([str(self.root)]), 2)

    def test_skipped_file_has_reasons(self):
        for line in w.content_lines(w.SKIPPED):
            parts = line.split("\t")
            self.assertTrue(len(parts) == 3 and all(parts), f"読み・語・理由の 3 つがそろっていない: {line}")
        both = w.skipped(w.SKIPPED) & w.mac_pairs(w.ROOT)
        self.assertEqual(both, set(), "入れた語が、見送りの一覧にも残っている")


if __name__ == "__main__":
    unittest.main()
