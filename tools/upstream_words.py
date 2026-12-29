#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""本家 (meltype/Meltype) の辞書にあって、Mac 版の辞書に無い「読み → 語」を並べる (要件 169)。

    python3 tools/upstream_words.py <本家の作業ツリー> [ファイル名 ...]

- 見るだけで、辞書は書き換えない。本家の辞書には、誤った読み (かずち → 数値) や、確かめられない名前もあるので、足す語は人と査読が選ぶ。
- 本家の words/*.txt の形 (表記<Tab>CLASS …<Tab>SPELLING …<Tab>READING …) だけを読む。
- 見送ると決めた語は tools/upstream-words-skipped.tsv (読み<Tab>語<Tab>理由) に書くと、次からは出ない。語を * にすると、その読みの全部。
- 終了コード: 0 (差が有っても 0)。引数や入力の誤りは 2。通信はしない。
"""
import pathlib
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
SKIPPED = ROOT / "tools" / "upstream-words-skipped.tsv"
# 「読み 語 語 …」か「読み<Tab>語」の形の、Mac 版の辞書
MAC_FILES = ["brands.txt", "loanwords.txt", "candidates.txt", "phrases.txt", "emoji.txt"]
DEFAULT_FILES = ["brands.txt", "loanwords.txt", "candidates.txt", "domain-variant-kanji.txt", "domain-greek-letters.txt"]


def content_lines(path):
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.strip() and not line.startswith("#"):
            yield line


def mac_pairs(root):
    """Mac 版の辞書にある (読み, 語)。"""
    pairs = set()
    folder = root / "dictionaries"
    for path in [folder / name for name in MAC_FILES] + sorted(folder.glob("terms-*.txt")):
        if not path.exists():
            continue
        for line in content_lines(path):
            parts = line.split("\t") if "\t" in line else line.split(" #")[0].split()
            pairs.update((parts[0], word) for word in parts[1:] if word)
    return pairs


def upstream_pairs(path):
    """本家の words/*.txt の (読み, 語)。ファイルの順。"""
    for line in content_lines(path):
        word, *fields = line.split("\t")
        for field in fields:
            kind, _, value = field.partition(" ")
            if kind == "READING" and value:
                yield value.split(" ")[0], word


def skipped(path):
    if not path.exists():
        return set()
    return {tuple(line.split("\t")[:2]) for line in content_lines(path)}


def missing(upstream, mac, skip):
    seen = set()
    for reading, word in upstream:
        pair = (reading, word)
        if pair in mac or pair in skip or (reading, "*") in skip or pair in seen:
            continue
        seen.add(pair)
        yield pair


def main(argv):
    if not argv:
        print(__doc__, file=sys.stderr)
        return 2
    words = pathlib.Path(argv[0]) / "dictionaries" / "words"
    if not words.is_dir():
        print(f"本家の辞書のフォルダーがありません: {words}", file=sys.stderr)
        return 2
    mac, skip = mac_pairs(ROOT), skipped(SKIPPED)
    for name in argv[1:] or DEFAULT_FILES:
        path = words / name
        if not path.exists():
            print(f"本家に無いファイルです: {name}", file=sys.stderr)
            return 2
        rows = list(missing(upstream_pairs(path), mac, skip))
        print(f"# {name}: {len(rows)} 件")
        for reading, word in rows:
            print(f"{reading}\t{word}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
