#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-or-later
"""文全体で日英の区切りを選ぶ判定 (要件 183) のデータ dictionaries/lattice.bin を作る。

  python3 tools/make-lattice.py --mozc <mozc>/src/data --upstream <meltype/Meltype>/dictionaries --out dictionaries/lattice.bin

入るもの: 日本語の読みと、品詞の組 (まとめて減らしたもの) ごとの重み、品詞のつながりの重み、英単語の重み、英字の並びの重み。
漢字の表記は入れない。出典とライセンスは THIRD-PARTY-NOTICES.md。numpy が要る。
"""
import argparse, collections, glob, os, re, struct, sys
import numpy as np

NO = 10**6
def words(path):
    for line in open(path, encoding='utf-8'):
        if line.startswith('#'): continue
        yield line.split(' #')[0].split()

def main():
    p = argparse.ArgumentParser()
    p.add_argument('--mozc', required=True); p.add_argument('--upstream', required=True); p.add_argument('--out', required=True)
    p.add_argument('--classes', type=int, default=1000); p.add_argument('--max-cost', type=int, default=7750)
    p.add_argument('--max-length', type=int, default=12); p.add_argument('--slack', type=int, default=1000); p.add_argument('--power', type=float, default=0.5); p.add_argument('--fpower', type=float, default=0.5); p.add_argument('--context', type=float, default=0.8); p.add_argument('--spread', type=int, default=4000); p.add_argument('--short', type=int, default=8000); p.add_argument('--clip', type=int, default=12000)
    p.add_argument('--acronym', type=int, default=4500)
    a = p.parse_args()
    here = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'dictionaries')
    oss = os.path.join(a.mozc, 'dictionary_oss')
    raw = np.array(open(os.path.join(oss, 'connection_single_column.txt')).read().split(), dtype=np.int32)
    n = raw[0]; conn = raw[1:].reshape(n, n)
    names = [l.split(' ', 1)[1].strip() for l in open(os.path.join(oss, 'id.def'), encoding='utf-8')]
    first = lambda s: next(i for i, x in enumerate(names) if x.startswith(s))
    noun, verbal, number, counter = first('名詞,一般'), first('名詞,サ変接続'), first('名詞,数'), first('名詞,接尾,助数詞')

    # 読み → (左の品詞, 右の品詞) → 重み
    entries, latin, katakana = {}, {}, {}
    for f in sorted(glob.glob(os.path.join(oss, 'dictionary0*.txt'))) :
        for line in open(f, encoding='utf-8'):
            r, l, rr, c, s = line.rstrip('\n').split('\t')[:5]
            l, rr, c = int(l), int(rr), int(c)
            if re.fullmatch('[A-Za-z]{2,}', s): latin[s.lower()] = min(latin.get(s.lower(), NO), c + (1000 if s != s.lower() else 0))
            if re.fullmatch('[ァ-ヶー]+', s): katakana[s] = min(katakana.get(s, NO), c)
            if not re.fullmatch('[ぁ-ゖーゔ]+', r) or len(r) > a.max_length or c > a.max_cost: continue
            k = (r, l, rr)
            if entries.get(k, NO) > c: entries[k] = c
    print('entries', len(entries), file=sys.stderr)

    # 品詞をまとめる: つながりの重みが似ているものを k-means で 1 つにする (よく使う品詞ほど重くみる)
    # 文の頭には来にくい語・来やすい語
    needs = np.array([x.startswith(('助詞', '名詞,接尾')) or x.endswith(',の') for x in names])
    ending = np.array([x.startswith(('助動詞', '動詞,接尾', '動詞,非自立', '形容詞,接尾', '形容詞,非自立')) for x in names])
    loose = np.where(ending, 1100, np.where(needs, 4000, 0))
    opens = np.array([x.startswith(('感動詞', 'フィラー', '副詞', '連体詞', '名詞,代名詞', '名詞,副詞可能')) for x in names])
    loose = loose - np.where(opens, 1400, 0)
    # 語の左側と右側は別々にまとめる (つながりの重みは左右で違うため)。0 は文の境目、1 は名詞、2 は数
    useL, useR = np.zeros(n), np.zeros(n)
    for (r, l, rr), c in entries.items(): useL[l] += np.exp(-c / 500); useR[rr] += np.exp(-c / 500)
    def cluster(rows, own, other, extra=None):
        """rows: 自分の品詞ごとの、相手の品詞とのつながりの重み"""
        ids = [i for i in range(1, n) if own[i] > 0 or i in (noun, number)]
        w = (other + other.sum() * 1e-6) ** (a.fpower / 2); w /= np.sqrt((w ** 2).sum())
        feat = (np.minimum(rows[ids], a.clip) * w).astype(np.float32); feat -= feat.mean(0)
        if extra is not None: feat = np.concatenate([feat, extra[ids, None].astype(np.float32) * 0.3], axis=1)
        mass = (own[ids] + own.sum() * 1e-7) ** a.power
        k = min(a.classes, len(ids)) - 2
        free = [q for q, i in enumerate(ids) if i not in (noun, number)]
        F, m = feat[free], mass[free]
        # いちばん損の大きい品詞から順に中心にする
        near = np.full(len(F), np.inf); C = []
        pick = int(m.argmax())
        for _ in range(min(k, len(F))):
            C.append(F[pick]); near = np.minimum(near, ((F - F[pick]) ** 2).sum(1)); pick = int((near * m).argmax())
        C = np.array(C)
        for _ in range(30):
            at = ((F ** 2).sum(1)[:, None] - 2 * F @ C.T + (C ** 2).sum(1)[None]).argmin(1)
            for q in range(len(C)):
                if (at == q).any(): C[q] = np.average(F[at == q], axis=0, weights=m[at == q])
        group = {0: 0, noun: 1, number: 2}
        for q, c in zip(free, at): group[ids[q]] = int(c) + 3
        return group
    left, right = cluster(conn.T, useL, useR, loose), cluster(conn, useR, useL)
    K = max(max(left.values()), max(right.values())) + 1
    def weights(group, use):
        W = np.zeros((n, K))
        for i, g in group.items(): W[i, g] = use[i] + 1e-9
        return W / np.maximum(W.sum(0), 1e-30)
    WL, WR = weights(left, useL), weights(right, useR)
    G = WR.T @ conn @ WL   # [右の品詞の組, 左の品詞の組]
    # 英単語: 日本語にとっては名詞かサ変名詞
    isnoun = np.array([x.startswith('名詞,') and not x.startswith(('名詞,副詞可能', '名詞,接尾', '名詞,非自立', '名詞,数', '名詞,代名詞')) for x in names])
    before = np.minimum(conn[:, noun], conn[:, verbal]) + 100 * isnoun
    after = np.minimum(conn[noun], conn[verbal]) + 100 * isnoun
    before[number] = min(before[number], conn[number, counter] + 1500); after[number] = 0
    Gi = np.clip(np.round(G / 50) * 50, 0, 12750).astype(np.int16)

    table = collections.defaultdict(dict)
    for (r, l, rr), c in entries.items():
        key = (left[l], right[rr])
        if table[r].get(key, NO) > c: table[r][key] = c
    # 同じ読みの中で、つながりをみても必ず負ける組と、短い語をつないだほうが軽い語は、区切りを選ぶ役に立たないので外す。
    # worse[a][b]: 品詞の組 b を a に替えたとき、前後のつながりがどれだけ重くなりうるか (--context は、つながりの珍しい端を見ない割合)
    Gs = Gi.astype(np.int32)
    def worse(M):
        out = np.zeros((K, K), np.int32)
        top = min(K - 1, int(K * a.context))
        for x in range(K): out[x] = np.maximum(0, np.partition(M[x][None] - M, top, axis=1)[:, top] if top < K - 1 else (M[x][None] - M).max(1))
        return out.tolist()
    lefts, rights, join = worse(Gs.T), worse(Gs), Gs.tolist()
    kept = {}
    dropped = 0
    for r in sorted(table, key=len):
        out = []
        for (l, rr), c in sorted(table[r].items(), key=lambda x: x[1]):
            if out and c > out[0][2] + a.spread: break
            if any(c >= c2 + lefts[l2][l] + rights[rr2][rr] for l2, rr2, c2 in out): continue
            out.append((l, rr, c))
        if len(r) >= 3 and a.slack >= 0:
            limit = out[-1][2] + a.slack
            best = {}
            for i in range(1, len(r)):
                A, B = kept.get(r[:i]), kept.get(r[i:])
                if not A or not B: continue
                for l1, r1, c1 in A:
                    if c1 > limit: break
                    row = join[r1]
                    for l2, r2, c2 in B:
                        t = c1 + c2 + row[l2]
                        if t <= limit and best.get((l1, r2), NO) > t: best[l1, r2] = t
            if best:
                n0 = len(out)
                out = [(l, rr, c) for l, rr, c in out if not any(t + lefts[l2][l] + rights[rr2][rr] <= c + a.slack for (l2, rr2), t in best.items())]
                dropped += n0 - len(out)
        if out: kept[r] = out
    print('readings', len(kept), 'pairs', sum(map(len, kept.values())), 'dropped', dropped, file=sys.stderr)

    # 英単語
    up = lambda *x: os.path.join(a.upstream, *x)
    CV = 'aiueo'
    mora = re.compile(r"(?:(?:[kstnhmyrwgzdbpjf]|[kgnhmrbpzjs]y|sh|ch|ts|ky|([kstpgdbzjfhmr])\1|tch)?[aiueo]|n(?![aiueoy])|nn)+")
    romaji = lambda s: mora.fullmatch(s) is not None
    cost = {}; text = {}; marks = collections.Counter()
    def add(word, c):
        word = word.lower()
        if re.fullmatch('[a-z]{2,}', word) and cost.get(word, NO) > c: cost[word] = c
    for f in (up('special', 'english-words.generated.txt'), os.path.join(here, 'english-words.txt')):
        for l in words(f):
            for x in l: add(x, 6700 if len(x) > 3 else a.short)
    # 一覧の見出しで、ローマ字としても読める語とした所の語だけを重くする (node・name は日本語の文でもよく打つ)
    for f in (up('engine', 'english.txt'), os.path.join(here, 'english.txt')):
        both = False
        for line in open(f, encoding='utf-8'):
            if line.startswith('# ---'): both = any(x in line for x in ('日本語由来', '前後が英語のときだけ', 'ローマ字としても読めてしまう一般的な英単語'))
            if line.startswith('#'): continue
            for x in line.split(' #')[0].split(): add(x, 6000 if romaji(x.lower()) and (both or x.lower() == 'no') else 5000)
    for f in (up('engine', 'propernouns.txt'), os.path.join(here, 'propernouns.txt')):
        for l in words(f):
            for x in l: add(x, 6000 if romaji(x.lower()) else 5000)
    for l in words(up('special', 'english-abbreviations.txt')):
        if len(l[0]) >= 2 and l[0] not in ('cuz', 'sup') and not romaji(l[0]): add(l[0], 5000)
    # 手で作った語の辞書 (外部のデータから作ったものは使わない) の、英字で書く名前
    for f in sorted(glob.glob(up('words', '*.txt'))):
        if 'generated' in f or 'wikipedia' in f or 'contributors' in f or 'voice-synthesis' in f: continue
        for line in open(f, encoding='utf-8'):
            if line.startswith('#'): continue
            x = line.rstrip('\n').split('\t'); spelled = [y.split()[1].lower() for y in x[1:] if y.startswith('SPELLING ') and 'RARE' not in y]
            if len(x[0]) >= 3 and x[0].lower() in spelled: add(x[0], 5000 if len(x[0]) >= 4 and not romaji(x[0].lower()) else 6000)
    for f in (up('special', 'english-even-if-romaji.txt'), os.path.join(here, 'english-readable.txt')):
        for l in words(f):
            for x in l: add(x, 5000)
    for f in ('english-in-japanese-more.txt',):
        for l in words(up('engine', f)):
            if len(l) == 2: add(l[0], int(l[1]))
    # 読みから英字の名前を出す辞書 (かな書きの読みがあるので、英字で打つことは少し珍しい)。大文字の名前を小文字で打つことは、もっと珍しい
    for f in sorted(glob.glob(os.path.join(here, 'terms-*.txt'))) + sorted(glob.glob(up('words', '*.txt'))):
        if 'words' in f and ('generated' in f or 'wikipedia' in f or 'contributors' in f or 'voice-synthesis' in f): continue
        for line in open(f, encoding='utf-8'):
            if line.startswith('#'): continue
            x = line.rstrip('\n').split('\t'); x = x[1:] if 'terms-' in f else x[:1]
            for y in x: add(y, 7500 if y == y.lower() else 8500)
    for x, c in latin.items(): add(x, c + 1600)
    for f in (up('special', 'katakana-spellings.generated.txt'), up('engine', 'loanwords.txt')):
        for l in words(f):
            c = min((katakana.get(x, NO) for x in l[1:]), default=NO)
            if c < NO: add(l[0], c + 2500)
    first = set(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'lattice-acronyms.txt'), encoding='utf-8').read().split('# IT の略語 (2 回目')[0].split())
    for l in words(os.path.join(os.path.dirname(os.path.abspath(__file__)), 'lattice-acronyms.txt')):
        for x in l:
            # 後の節の語で、ローマ字としても読めるもの (ama・mou・ide) は、日本語のことが多い
            add(x, 5000 if x in ('name', 'home', 'mode', 'memo', 'use') else 6500 if romaji(x) and x in first else 8500 if romaji(x) else a.acronym)
    base = dict(cost)
    for x, c in base.items():
        if c >= 6700 or len(x) < 4: continue
        y = x[-1] == 'y' and x[-2] not in CV
        stem = x + x[-1] if x + x[-1] + 'ing' in base else x[:-1] if x[-1] == 'e' else x
        for form in (x[:-1] + 'ies' if y else x + 'es' if x.endswith(('s', 'x', 'z', 'ch', 'sh')) else x + 's', x[:-1] + 'ied' if y else stem + 'ed', stem + 'ing'): add(form, c + 1900)
    for l in words(up('special', 'romanized-japanese.txt')):
        for x in l:
            if romaji(x.lower()): cost.pop(x.lower(), None)
    # nihon|map が niho|nmap になるので入れない (nvmrc も、にほん|vmrc)。nvim・nmap の重みは CompositionText.WithListedNames が nvme の綴りで読む (要件 181)
    for x in ('nvim', 'nmap', 'nvmrc'): cost.pop(x, None)
    print('english', len(cost), K, file=sys.stderr)
    # 英字の並びの重み (3 文字組)
    three = np.zeros((27, 27, 27))
    for x in cost:
        s = [0, 0] + [ord(c) - 96 for c in x] + [0]
        for i in range(2, len(s)): three[s[i-2], s[i-1], s[i]] += 1
    two = three.sum(0)
    one = (two + 1) / (two.sum(1, keepdims=True) + 27)
    letters = -500 * np.log((three + 27 * one[None]) / (three.sum(2, keepdims=True) + 27))

    alphabet = sorted({c for r in kept for c in r}); code = {c: i + 1 for i, c in enumerate(alphabet)}
    def trie(items):
        """(記号の列, 値の番号) の木を、浅い順に並べる: 記号・最初の子・値。子は続けて並び、兄弟の終わりは次の節の最初の子で分かる"""
        root = {}
        for s, v in items:
            d = root
            for c in s: d = d.setdefault(c, {})
            d[-1] = v
        label, child, value = [0], [], []
        queue = collections.deque([root])
        while queue:
            d = queue.popleft(); value.append(d.get(-1, -1)); child.append(len(label))
            for c in sorted(x for x in d if x != -1): label.append(c); queue.append(d[c])
        return np.array(label, np.uint8), np.array(child, np.uint32), np.array(value, np.int32)
    def ranked(bits):
        """0/1 の列を 64 個ずつの印と、その前までの 1 の数にする"""
        b = np.packbits(bits, bitorder='little'); b = np.concatenate([b, np.zeros(-len(b) % 8, np.uint8)])
        return b, np.concatenate([[0], np.cumsum(np.unpackbits(b, bitorder='little').reshape(-1, 64).sum(1))]).astype(np.uint32)
    def pack(t):
        """値の有る節・子の有る節・兄弟の先頭の節を、1 節 1 ビットの印で持つ。k 番目の「子の有る節」の子は、k 番目の「兄弟の先頭」から始まる"""
        label, child, value = t
        n = len(label)
        ends = np.append(child[1:], n)
        inner = ends > child
        heads = np.zeros(n + 1, bool); heads[child[inner]] = True; heads[n] = True   # 最後の番人
        at = np.flatnonzero(heads)
        V, N, H = ranked(value >= 0), ranked(inner), ranked(heads)
        # 64 個ごとの「兄弟の先頭」が、どの 64 節の中にあるか
        return [label, V[0], V[1], N[0], N[1], H[0], H[1], (at[::64] // 64).astype(np.uint32)], value[value >= 0]
    starts, pairs = [], []
    combos = {}
    rs = sorted(kept)
    for i, r in enumerate(rs):
        starts.append(len(pairs)); pairs += [(combos.setdefault((l, rr), len(combos)), min(255, round(c / 50))) for l, rr, c in kept[r]]
    starts.append(len(pairs))
    J, v = pack(trie([([code[c] for c in r], i) for i, r in enumerate(rs)]))
    es = sorted(cost)
    E, w = pack(trie([([ord(c) - 96 for c in x], i) for i, x in enumerate(es)]))
    # 語の組は、木の値の順に続けて置く。1 語の組の最後に印を付ける (最初の場所は 16 語ごとに持つ)
    print('combos', len(combos), file=sys.stderr)
    P, firsts, at = [], [], 0
    for n, i in enumerate(v):
        if n % 16 == 0: firsts.append(at)
        mine = pairs[starts[i]:starts[i + 1]]; at += len(mine)
        P += [(x & 255, x >> 8 | (128 if q + 1 == len(mine) else 0), c) for q, (x, c) in enumerate(mine)]
    out = []
    put = lambda arr: out.append(np.ascontiguousarray(arr).tobytes())
    put(np.array([ord(c) for c in alphabet], np.uint16))
    put((Gi // 50).astype(np.uint8)); put(np.round(WR.T @ before).astype(np.int16)); put(np.round(WL.T @ after).astype(np.int16)); put(np.round(WL.T @ loose).astype(np.int16))
    put(np.array(list(combos), np.uint16)); put(np.clip(np.round(letters), 0, 32000).astype(np.int16))
    put(np.array(firsts, np.uint32)); put(np.array(P, np.uint8)); put(np.array([min(255, round(cost[es[i]] / 50)) for i in w], np.uint8))
    for x in J + E: put(x)
    head = struct.pack('<4sIIIII', b'MLT2', K, 1, 2, len(out), 0)
    at = len(head) + 8 * len(out); sect = b''; body = b''
    for x in out:
        pad = -(at + len(body)) % 8; body += b'\0' * pad
        sect += struct.pack('<II', at + len(body), len(x)); body += x
    open(a.out, 'wb').write(head + sect + body)
    print('sections', [len(x) for x in out], 'total', len(head + sect + body), file=sys.stderr)

if __name__ == '__main__':
    main()
