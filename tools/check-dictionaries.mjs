// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro
//
// dictionaries/*.txt の形式を確かめる。手元で実行する (CI (.github/workflows/ci.yml) でも Pull Request ごとに流す)。
//   node tools/check-dictionaries.mjs [ファイル …]   … 省略するとすべての辞書
//   node tools/check-dictionaries.mjs --self-test    … この検査自身の自己テスト (一時の辞書で確かめる)
// 読み込めない行 (エラー) があれば終了コード 1。直した方がよい行 (警告) は表示だけ。
// 指定したファイルが dictionaries/ に無いときもエラー (終了コード 1)。
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const defaultRoot = fileURLToPath(new URL('../dictionaries/', import.meta.url));
const hiragana = /^[ぁ-ゖー゛゜ゔ]+$/;
const kana = /^[ぁ-ゖァ-ヺー・ゔヴ]+$/;
const ascii = /^[\x21-\x7e]+$/;
// 全角の記号 (英数字は除く) と長音だけの読み。-> を打った読み ー＞ など (要件 088)
const fullWidthSymbols = /^[ー\uFF01-\uFF0F\uFF1A-\uFF20\uFF3B-\uFF40\uFF5B-\uFF5E]+$/;

/** 辞書ごとの形式。line は # 以降を除いた行。 */
const formats = {
  // 読み 候補 候補 … (空白区切り)。記号の行 (/ @ . ,) は読みが記号、-> を打った読みは全角の記号 (ー＞)
  'candidates.txt': spaced((reading, rest) => [
    hiragana.test(reading) || /^[\x21-\x7e]+$/.test(reading) || fullWidthSymbols.test(reading) ? null : `読み「${reading}」がひらがなでも記号でもない`,
    rest.length === 0 ? '候補が無い' : null,
  ]),
  'brands.txt': spaced((reading, rest) => [
    hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`,
    rest.length === 0 ? '候補が無い' : null,
    ...rest.filter(w => !ascii.test(w.replace(/[ÈÉÊËÀÂÔÛÙ'’&-]/g, 'x'))).map(w => `「${w}」が英字でない`),
  ]),
  'loanwords.txt': spaced((reading, rest) => [hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`, rest.length === 0 ? '候補が無い' : null]),
  'propernouns-auto.txt': words(w => /^[A-Za-z][A-Za-z0-9]*$/.test(w) ? null : `「${w}」が英字の語でない`),
  'propernouns.txt': words(w => /^[A-Za-z][A-Za-z0-9.+&'-]*$/.test(w) ? null : `「${w}」が英字の語でない`),
  'english.txt': words(w => /^[a-z][a-z0-9_'-]*$/.test(w) ? null : `「${w}」が小文字の英字の語でない`),
  'english-words.txt': words(w => /^[a-z]{2,}$/.test(w) ? null : `「${w}」が小文字の英字の語でない`),
  // 空白区切りの語 (多い順)。1 文字の語 (a・i) と、短縮形のアポストロフィ (it's) が入る
  'english-frequent.txt': words(w => /^[a-z]+(?:'[a-z]+)*$/.test(w) ? null : `「${w}」が小文字の英字 (とアポストロフィ) の語でない`),
  // 空白区切りの語。4 文字以上 (CompositionDetector の Length >= 4)、小文字の a-z だけ (ParseWords)、64 文字まで (WordList.MaxWordLength)
  'english-readable.txt': words(w => /^[a-z]{4,64}$/.test(w) ? null : `「${w}」が 4〜64 文字の小文字の英字の語でない`),
  'english-readable-head.txt': words(w => /^[a-z]{4,64}$/.test(w) ? null : `「${w}」が 4〜64 文字の小文字の英字の語でない`),
  'english-readable-particle.txt': words(w => /^[a-z]{4,64}$/.test(w) ? null : `「${w}」が 4〜64 文字の小文字の英字の語でない`),
  'english-before-ha.txt': words(w => /^[a-z]{4,64}$/.test(w) ? null : `「${w}」が 4〜64 文字の小文字の英字の語でない`),
  'japanese.txt': words(w => /^[a-z]+$/.test(w) ? null : `「${w}」が小文字のローマ字でない`),
  'contexts.txt': line => {
    const [left, right] = line.split(' : ');
    if (right === undefined) return ['「読み 候補 : 手がかり …」の形でない'];
    const [reading, word, extra] = left.trim().split(/\s+/);
    return [hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`, word ? null : '候補が無い', extra ? '候補は 1 つだけ' : null, right.trim() ? null : '手がかりが無い'];
  },
  'phrases.txt': tabbed(2, 2, ([reading]) => [hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`]),
  'misspellings.txt': tabbed(1, 2, fields => fields.map(f => kana.test(f) ? null : `「${f}」がかなでない`)),
  'translations.txt': tabbed(3, 3, ([, kind]) => [['n', 'na', 'i', 'v', 'adv'].includes(kind) ? null : `品詞「${kind}」が n / na / i / v / adv でない`]),
  'meanings.txt': tabbed(3, 3, ([, reading]) => [reading === '' || hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`]),
  'readings.txt': tabbed(1, 2, ([reading]) => [hiragana.test(reading) ? null : `読み「${reading}」がひらがなでない`]),
  'emoji.txt': tabbed(2, 99, () => []),
  'emoji-cldr.txt': tabbed(2, 99, () => []),
};

function spaced(check) {
  return line => {
    const [reading, ...rest] = line.split(/[ \t　]+/).filter(Boolean);
    return check(reading, rest);
  };
}

function words(check) {
  return line => line.split(/\s+/).filter(Boolean).map(check);
}

function tabbed(min, max, check) {
  return line => {
    const fields = line.split('\t');
    if (fields.length < min || fields.length > max) return [`タブ区切りの欄が ${fields.length} 個 (${min === max ? min : `${min}〜${max}`} 個のはず)`];
    if (fields.some(f => f !== f.trim())) return ['欄の前後に空白がある'];
    return check(fields);
  };
}

/**
 * 文字化けの印を返す (無ければ null)。line はコメントを除いた行。
 * U+FFFD は壊れた UTF-8 のバイトも含む (readFileSync の 'utf8' が置き換えて読む)。
 * ?? は、環境依存の字が ? に化けた形 (本家 #3126)。顔文字に入りうる絵文字の辞書では見ない。〓 や 1 文字の ? は対象外。
 */
export function garbled(line, file) {
  if (line.includes('\uFFFD')) return '文字化け (置換文字 U+FFFD。壊れた UTF-8 のバイトを含む)';
  if (!file.startsWith('emoji') && line.includes('??')) return '文字化け (?? が入っている。元の字に直す)';
  return null;
}

/** 行頭の # だけをコメントにする辞書 (語に # が入る: 顔文字、C# など)。 */
const lineHeadComment = file => file.startsWith('emoji') || file.startsWith('terms-');

/** root の下の辞書 (names) を検査する。names を省略すると root の下の .txt をすべて。 */
export function checkDictionaries(root, names) {
  const files = names ?? fs.readdirSync(root).filter(f => f.endsWith('.txt'));
  let errors = 0, warnings = 0, checked = 0;
  const report = [];
  for (const file of files) {
    const full = path.join(root, file);
    if (!fs.existsSync(full)) { report.push(`::error file=dictionaries/${file}::見つかりません`); errors++; continue; }
    const text = fs.readFileSync(full, 'utf8');
    // 文字化けは、どの辞書でも行ごとに見る (専門用語集も)
    text.split('\n').forEach((raw, i) => {
      const line = raw.replace(/\r$/, '');
      const hash = lineHeadComment(file) ? (line.trimStart().startsWith('#') ? 0 : -1) : line.indexOf('#');
      const problem = garbled(hash >= 0 ? line.slice(0, hash) : line, file);
      if (problem) { report.push(`::error file=dictionaries/${file},line=${i + 1}::${problem}`); errors++; }
    });
    if (file.startsWith('terms-')) continue; // 専門用語集の形式は tools/check-terms.mjs で確かめる
    checked++;
    const format = formats[file];
    if (text.charCodeAt(0) === 0xfeff) { report.push(`::warning file=dictionaries/${file}::先頭に BOM がある`); warnings++; }
    if (!format) { report.push(`::warning file=dictionaries/${file}::形式を確かめる決まりが無い辞書 (tools/check-dictionaries.mjs に足してください)`); warnings++; continue; }
    const seen = new Map();
    text.split('\n').forEach((raw, i) => {
      const lineNo = i + 1;
      let line = raw.replace(/\r$/, '');
      // 絵文字の辞書は顔文字に # が入るので、行頭の # だけがコメント
      const hash = file.startsWith('emoji') ? (line.trimStart().startsWith('#') ? 0 : -1) : line.indexOf('#');
      if (hash >= 0) line = line.slice(0, hash);
      if (line.trim() === '') return;
      if (/[ \t]$/.test(raw.replace(/\r$/, '')) && hash < 0) { report.push(`::warning file=dictionaries/${file},line=${lineNo}::行の終わりに空白がある`); warnings++; }
      for (const problem of format(line.trim() === line || file.startsWith('emoji') ? line : line.trim()).filter(Boolean)) {
        report.push(`::error file=dictionaries/${file},line=${lineNo}::${problem}`);
        errors++;
      }
      const key = line.trim();
      if (seen.has(key)) { report.push(`::warning file=dictionaries/${file},line=${lineNo}::${seen.get(key)} 行目と同じ行`); warnings++; }
      else seen.set(key, lineNo);
    });
  }
  return { report, errors, warnings, checked };
}

/** 一時の辞書で、この検査自身を確かめる。失敗が 1 つでもあれば 1 を返す。 */
function selfTest() {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'check-dictionaries-'));
  const run = (name, content) => {
    fs.writeFileSync(path.join(dir, name), content);
    const result = checkDictionaries(dir, [name]);
    fs.rmSync(path.join(dir, name));
    return result;
  };
  const hasError = (result, word) => result.report.some(r => r.startsWith('::error') && r.includes(word));
  const cases = [
    ['propernouns.txt の ?? はエラー', () => hasError(run('propernouns.txt', 'GitHub\nFoo??\n'), '文字化け')],
    ['phrases.txt の語の欄の ?? はエラー (漢字が化けた形)', () => hasError(run('phrases.txt', 'てすと\t??\n'), '文字化け')],
    ['置換文字 U+FFFD はエラー', () => hasError(run('phrases.txt', 'てすと\t試\uFFFD\n'), '文字化け')],
    ['壊れた UTF-8 のバイトはエラー (U+FFFD として読まれる)', () => hasError(run('phrases.txt', Buffer.concat([Buffer.from('てすと\t'), Buffer.from([0xe8, 0xa9]), Buffer.from('\n')])), '文字化け')],
    ['terms-*.txt の ?? もエラー (形式は check-terms.mjs、文字化けはここ)', () => hasError(run('terms-test.txt', '# 名称: テスト\n# 出典: 自作\n# ライセンス: 自作\nぎょうれつしき\t行??\n'), '文字化け')],
    ['terms-*.txt は行頭の # だけがコメント (C# の後ろの ?? はエラー)', () => hasError(run('terms-test.txt', '# 名称: テスト\n# 出典: 自作\n# ライセンス: 自作\nしーしゃーぷ\tC#??\n'), '文字化け')],
    ['絵文字の辞書の U+FFFD はエラー', () => hasError(run('emoji.txt', 'えがお\t\uFFFD\n'), '文字化け')],
    ['絵文字の辞書の ?? はエラーにしない (顔文字に入りうる)', () => run('emoji.txt', 'はてな\t(・・??)\n').errors === 0],
    ['コメントの中の ?? はエラーにしない', () => run('propernouns.txt', '# 化けた例: Foo??\nGitHub # ?? はここ\n').errors === 0],
    ['〓 と 1 文字の ? はエラーにしない', () => run('phrases.txt', 'げた\t〓\nはてな\t?\n').errors === 0],
    ['正常な辞書はエラー 0', () => run('propernouns.txt', 'GitHub\nVisualStudio\n').errors === 0],
    ['english-frequent.txt は 1 文字の語とアポストロフィを含む語を通す', () => run('english-frequent.txt', "the a i it's\n").errors === 0],
    ['english-frequent.txt の大文字・数字・かな・端のアポストロフィはエラー', () => run('english-frequent.txt', "The mp3 ねこ 'tis\n").errors === 4],
    ['terms-*.txt は文字化けのほかは見ない (形式は check-terms.mjs)', () => run('terms-test.txt', 'カタカナ\t語\n').errors === 0],
  ];
  let failed = 0;
  try {
    for (const [name, test] of cases) {
      let ok = false;
      try { ok = test(); } catch (e) { console.log(`  例外: ${e.message}`); }
      console.log(`${ok ? 'PASS' : 'FAIL'}  ${name}`);
      if (!ok) failed++;
    }
  } finally {
    fs.rmSync(dir, { recursive: true, force: true });
  }
  console.log(`自己テスト: ${cases.length - failed}/${cases.length}`);
  return failed > 0 ? 1 : 0;
}

function isDirectRun() {
  try {
    return !!process.argv[1] && fs.realpathSync(process.argv[1]) === fs.realpathSync(fileURLToPath(import.meta.url));
  } catch {
    return false;
  }
}

if (isDirectRun()) {
  const args = process.argv.slice(2);
  if (args[0] === '--self-test') process.exitCode = selfTest();
  else {
    const names = args.length > 0 ? args.map(f => path.basename(f)).filter(f => f.endsWith('.txt')) : undefined;
    const { report, errors, warnings, checked } = checkDictionaries(defaultRoot, names);
    console.log(report.join('\n'));
    console.log(`辞書の形式: ${checked} ファイル (terms-*.txt は文字化けだけ。形式は check-terms.mjs で確かめる)、エラー ${errors}、警告 ${warnings}`);
    process.exitCode = errors > 0 ? 1 : 0;
  }
}
