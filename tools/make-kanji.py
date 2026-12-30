#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""漢字の候補の並べ替え (要件 185) のデータ dictionaries/kanji.bin を作る。

  python3 tools/make-kanji.py --mozc <mozc>/src/data --out dictionaries/kanji.bin

入るもの: Mozc の辞書の読みと表記、品詞の組 (まとめて減らしたもの) と重み、品詞のつながりの重み。
出典とライセンスは THIRD-PARTY-NOTICES.md。numpy が要る。読む側は src/Meltype.Core/Composition/KanjiLattice.cs。
"""
import argparse, collections, glob, os, re, struct, sys
os.environ["OPENBLAS_NUM_THREADS"] = "1"  # スレッドの数で、出来上がりが変わらないように
import numpy as np


# 文のつなぎに使う動詞。活用の形ごとに 1 組にする。辞書には 1 語ずつしか無くて軽く数えられ、
# まとめると、かなと漢字の重みが逆になる (時間があれば → 時間が有れば)。助詞・助動詞と、やすい・にくい なども同じ
HELPERS = set("""ある いる おる なる みる おく くる しまう よる いく ゆく できる くれる もらう いただく くださる やる する いう ちゃう とく
有る 居る 成る 見る 置く 来る 行く 出来る 言う""".split())


def cluster(rows, mass, other, fixed, k):
    """つながりの重みが似ている品詞を 1 つの組にする。fixed の品詞は 1 つで 1 組 (番号は並びのとおり)。"""
    group = {i: q for q, i in enumerate(fixed)}
    free = [i for i in np.flatnonzero(mass) if i not in group]
    # よく使う品詞とのつながりほど、違いを重くみる
    weight = (other + other.sum() * 1e-5) ** 0.25; weight /= np.sqrt((weight ** 2).mean())
    F, m = (rows[free] * weight).astype(np.float32), mass[free] ** 0.5
    k = min(k, len(free))
    near, centers, pick = np.full(len(F), np.inf), [], int(m.argmax())
    for _ in range(k):
        centers.append(F[pick]); near = np.minimum(near, ((F - F[pick]) ** 2).mean(1)); pick = int((near * m).argmax())
    C = np.array(centers)
    for _ in range(15):
        at = ((F ** 2).sum(1)[:, None] - 2 * F @ C.T + (C ** 2).sum(1)[None]).argmin(1)
        for q in range(k):
            if (at == q).any(): C[q] = np.average(F[at == q], axis=0, weights=m[at == q])
    for i, q in zip(free, at): group[int(i)] = int(q) + len(fixed)
    return group, len(fixed) + k


def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mozc', required=True); p.add_argument('--out', required=True)
    p.add_argument('--classes', type=int, default=1000); p.add_argument('--max-cost', type=int, default=8500)
    a = p.parse_args()
    oss = os.path.join(a.mozc, 'dictionary_oss')
    raw = np.array(open(os.path.join(oss, 'connection_single_column.txt')).read().split(), dtype=np.int32)
    n = raw[0]; conn = raw[1:].reshape(n, n)
    names = [l.split(' ', 1)[1].strip() for l in open(os.path.join(oss, 'id.def'), encoding='utf-8')]
    noun = next(i for i, x in enumerate(names) if x.startswith('名詞,一般'))
    number = next(i for i, x in enumerate(names) if x.startswith('名詞,数,アラビア'))

    # 読み → (表記, 左の品詞, 右の品詞) → 重み
    entries = collections.defaultdict(dict)
    for f in sorted(glob.glob(os.path.join(oss, 'dictionary0*.txt'))):
        for line in open(f, encoding='utf-8'):
            r, l, rr, c, s = line.rstrip('\n').split('\t')[:5]
            l, rr, c = int(l), int(rr), int(c)
            if c > a.max_cost or not re.fullmatch('[ぁ-ゖー]{1,15}', r) or len(s) > 15 or any(ord(x) > 0xFFFF for x in s): continue
            # めったに選ばれない人名と、活用する語の珍しい表記は入れない (大きさを減らすため。並べ替えの答えは変わらないと測れた)
            if '人名' in names[l] and c > 7000 or names[l].startswith(('動詞', '形容詞')) and c > 7800: continue
            d = entries[r]; key = (s, l, rr)
            if d.get(key, 1 << 30) > c: d[key] = c
    massL, massR = np.zeros(n), np.zeros(n)
    for d in entries.values():
        for (s, l, rr), c in d.items(): w = np.exp(-c / 1000); massL[l] += w; massR[rr] += w
    helper = lambda x: x.startswith(('助動詞', '助詞', '形容詞,非自立')) or x.startswith('動詞') and x.split(',')[-1] in HELPERS
    alone = lambda mass: [0, noun, number] + [i for i, x in enumerate(names) if i not in (0, noun, number) and mass[i] > 0 and helper(x)]
    left, nl = cluster(conn.T, massL, massR, alone(massL), a.classes)
    right, nr = cluster(conn, massR, massL, alone(massR), a.classes)
    # 組どうしのつながりの重みは、組の中の品詞の、よく使うほど重い平均
    WL, WR = np.zeros((n, nl)), np.zeros((n, nr))
    for i, q in left.items(): WL[i, q] = massL[i] + 1e-9
    for i, q in right.items(): WR[i, q] = massR[i] + 1e-9
    WL /= WL.sum(0); WR /= WR.sum(0)
    connect = np.clip(np.round(WR.T @ conn @ WL / 64), 0, 255).astype(np.uint8)

    # 表記の字は、よく使う順の番号にする (前の 192 字は 1 バイト)
    katakana = lambda s: ''.join(chr(ord(c) + 0x60) if 'ぁ' <= c <= 'ゖ' else c for c in s)
    def parts(r, s):
        """読みと同じ終わり (送りがな) を除いた前の部分と、終わりの長さ"""
        k = 0
        while k < min(len(r), len(s) - 1, 15) and r[-1 - k] == s[-1 - k]: k += 1
        return s[:len(s) - k], k
    used = collections.Counter()
    for r, d in entries.items():
        for s in {s for s, _, _ in d}:
            if s not in (r, katakana(r)): used.update(parts(r, s)[0])
    chars = sorted(used, key=lambda c: (-used[c], c)); code = {c: i for i, c in enumerate(chars)}
    def text(s):
        out = b''
        for c in s:
            i = code[c]
            out += bytes([i]) if i < 192 else bytes([192 + (i - 192 >> 8), i - 192 & 255])
        return out
    assert len(chars) < 192 + 64 * 256
    pairs, blocks, data, last, count = {}, [], bytearray(), '', 0
    kana = lambda r: bytes(0 if c == 'ー' else ord(c) - 0x3040 for c in r)
    for i, (r, d) in enumerate(sorted(entries.items(), key=lambda e: kana(e[0]))):
        if i % 16 == 0: blocks.append(len(data)); last = ''
        same = len(os.path.commonprefix([last, r])); last = r
        body, previous = b'', None
        best = {}
        for (s, l, rr), c in d.items(): best[s] = min(best.get(s, 1 << 30), c)
        # 同じ組で同じ表記のものは、軽い方だけ
        light = {}
        for (s, l, rr), c in d.items():
            key = (s, pairs.setdefault((left[l], right[rr]), len(pairs))); light[key] = min(light.get(key, 1 << 30), c)
        for (s, pair), c in sorted(light.items(), key=lambda e: (best[e[0][0]], e[0][0], e[1])):
            kind = 3 if s == previous else 0 if s == r else 1 if s == katakana(r) else 2
            head = pair | kind << 14
            body += struct.pack('<HB', head, round(c / 50))
            if kind == 2:
                front, k = parts(r, s); body += bytes([len(front) << 4 | k]) + text(front)
            previous = s; count += 1
        data += bytes([same << 4 | len(r) - same]) + kana(r[same:]) + struct.pack('<H', len(body)) + body
    assert len(pairs) < 1 << 14
    sections = [connect.tobytes(), np.array(list(pairs), np.uint16).tobytes(), np.array([ord(c) for c in chars], np.uint16).tobytes(),
                np.array(blocks, np.uint32).tobytes(), bytes(data)]
    head = struct.pack('<4sIII', b'MKJ1', nl, nr, len(sections)); at = len(head) + 8 * len(sections); table = body = b''
    for x in sections:
        table += struct.pack('<II', at + len(body), len(x)); body += x + b'\0' * (-len(x) % 4)
    open(a.out, 'wb').write(head + table + body)
    print(f'readings {len(entries)}, entries {count}, pairs {len(pairs)}, chars {len(chars)}, bytes {at + len(body)}', [len(x) for x in sections], file=sys.stderr)


if __name__ == '__main__': main()
