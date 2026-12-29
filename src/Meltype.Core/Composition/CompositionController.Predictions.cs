// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Yukishiro

using Meltype.Input;

namespace Meltype.Composition;

// 予測変換: 候補の引き直し・選択・確定。
public sealed partial class CompositionController
{
    /// <summary>予測候補を番号で選んで確定する (Mac の候補ウィンドウをクリックしたとき)。</summary>
    internal void SelectPrediction(int index)
    {
        if (_converting || index < 0 || index >= _predictions.Count) return;
        CommitPrediction(_predictions[index]);
        UpdateView();
    }

    private void ResetPrediction()
    {
        _predicting = false;
        _predictionIndex = 0;
        _predictions = [];
    }

    /// <summary>
    /// 変換前の表示のたびに、今の読みで予測候補を引き直す (英語で終わっているとき・表示モードが日本語でないときは出さない)。
    /// 読みは、見えているとおりの文字から打ちかけの子音を除いたもの (<see cref="CompositionText.PredictionReading"/>。要件 129)。
    /// </summary>
    private void RefreshPredictions()
    {
        _predictions = [];
        // 固定した文節があるときは、予測を出さない (予測を確定すると固定した文節が消えてしまうため)。
        if (_headCount == 0 && _options.Prediction() && _text.Mode is DisplayMode.Auto or DisplayMode.Hiragana && !_text.IsAlphanumeric && !EndsWithEnglish(final: false))
        {
            var reading = _text.PredictionReading(out var shown);
            if (reading.Length >= _options.PredictionMinLength())
                _predictions = CollectPredictions(reading, _options.UserDictionary, _options.History, _options.Predictions, _forgottenPredictions);
            if (RegisteredPredictions(reading, shown) is { Count: > 0 } registered)
                _predictions = [.. registered.Concat(_predictions).Distinct().Take(MaxPredictions)];
        }
        if (_predictions.Count == 0) _predicting = false;
        else _predictionIndex = Math.Min(_predictionIndex, _predictions.Count - 1);
    }

    /// <summary>
    /// 英字の入る読みの登録 (おk → OK) を、末尾の子音を除く前の読み (shown) で引いた語 (要件 129)。予測の先頭に置く。除いた子音が無ければ空。
    /// 辞書の語だけを引く: この読みを変換エンジンに聞くと崩れた語 (有賀to) が返り、履歴にもそれを選んだ記録が残っていることがある。
    /// </summary>
    private List<string> RegisteredPredictions(string reading, string shown) =>
        shown.Length > reading.Length && shown.Length >= _options.PredictionMinLength()
            ? CollectPredictions(shown, _options.UserDictionary, _options.History, null, _forgottenPredictions, dictionaryOnly: true)
            : [];

    /// <summary>
    /// 予測候補を、ユーザー辞書 → 専門用語集 → 変換エンジン → 変換履歴の順に集める (重複と、読みそのままのひらがなは除く。最大 8 個)。
    /// 出どころの順は崩さず、同じ出どころの中を使用頻度 (回数が多い・最近使った) の順にする。
    /// ユーザー辞書とエンジンの予測は、履歴に使用実績のある語を上に引き上げ (実績の無い語は元の順のまま)、
    /// 履歴由来の予測は頻度スコア順 (ConversionHistory.StartingWith) で並ぶ。
    /// ユーザー辞書・自作の専門用語集・履歴の前方一致は、全件をなめずに読みの順の索引で引く (要件 098。結果と順は変えていない)。
    /// static にしてあるのは、テストが変える前の写し (LegacyPrediction098) と同じ入力で照合するため。予測のエンジン (predictions) は、
    /// 今までどおり、ユーザー辞書・専門用語集で 8 個に満たないときだけ呼ぶ。
    /// </summary>
    internal static List<string> CollectPredictions(string reading, UserDictionary? userDictionary, ConversionHistory? conversionHistory,
        Func<string, IReadOnlyList<string>>? predictions, IReadOnlySet<string> forgotten, bool dictionaryOnly = false)
    {
        var usage = conversionHistory?.Usage() ?? [];
        double Used(string word) => usage.TryGetValue(word, out var score) ? score : 0;
        // OrderByDescending は安定なので、実績の無い語 (スコア 0) は元の並びを保つ。
        IEnumerable<string> Sources()
        {
            if (userDictionary is { } dictionary)
            {
                foreach (var word in dictionary.PredictWords(reading).OrderByDescending(Used)) yield return word;
            }
            if (userDictionary is { } termSource)
            {
                // 自作の専門用語集の語は、ユーザー辞書の語の次 (同梱の専門用語集の語の使用実績に負けない)
                foreach (var word in termSource.PredictUserTerms(reading).OrderByDescending(Used)) yield return word;
                foreach (var word in termSource.PredictTerms(reading).OrderByDescending(Used)) yield return word;
            }
            // 辞書の語だけを引くとき (RegisteredPredictions)。履歴は、使った実績の順に並べるためだけに使う
            if (dictionaryOnly) yield break;
            if (reading.Length <= MaxPredictionReadingLength && predictions?.Invoke(reading) is { } engine)
            {
                foreach (var word in engine.OrderByDescending(Used).Where(w => !forgotten.Contains(w))) yield return word;
            }
            if (conversionHistory is { } history)
            {
                foreach (var (_, text) in history.StartingWith(reading).Where(e => !forgotten.Contains(e.Text))) yield return text;
            }
        }
        return Sources().Where(w => w.Length > 0 && w != reading).Distinct().Take(MaxPredictions).ToList();
    }

    private const int MaxPredictions = 8;

    /// <summary>
    /// 予測変換を出す読みの長さの上限 (文字数)。変換エンジンの予測は読みの長さに比例して時間がかかり、
    /// 長い読みの続きが予測で当たることはまず無いので、文章が長くなったら出さない (1 文字打つたびに重くなるのを避ける)。
    /// </summary>
    internal const int MaxPredictionReadingLength = 40;

    /// <summary>
    /// Tab で予測候補に入っている間のキー。処理したら true。↓ で次、↑ で前 (先頭から上は入力に戻る)、Tab で次・Shift+Tab で前 (一巡して入力に戻る)、Enter で確定、
    /// Esc で入力に戻る。選んだ予測があるときに文字として入るキー (英字・数字・記号、かな入力ではかなキー) を打つと、選んだ予測で確定してから、そのキーで新しい入力を始める (本家 #1187 #1214)。
    /// それ以外のキーは予測から抜けて、入力として普通に処理する (Space は今までどおり変換、BackSpace は確定しない)。
    /// </summary>
    private bool HandlePredictionKey(KeyEvent e)
    {
        var vk = e.Vk;
        switch (vk)
        {
            case VirtualKeys.Tab:
                // 本家と同じ: Tab で次、Shift+Tab で前。最後の次・先頭の前は選ばない状態に戻る (一巡)。
                var step = _swallowedShift.Count > 0 || _host.IsShiftDown() ? -1 : 1;
                var next = (_predictionIndex + 1 + step + _predictions.Count + 1) % (_predictions.Count + 1) - 1;
                if (next < 0) _predicting = false;
                else _predictionIndex = next;
                return true;
            case VirtualKeys.Down:
                _predictionIndex = Math.Min(_predictionIndex + 1, _predictions.Count - 1);
                return true;
            case VirtualKeys.Up:
                if (_predictionIndex == 0) _predicting = false;
                else _predictionIndex--;
                return true;
            case 0x2E when _predictionIndex >= 0: // Delete (予測を選んでいるときだけ)
                {
                    var text = _predictions[_predictionIndex];
                    _forgottenPredictions.Add(text);
                    _options.ForgetPrediction?.Invoke(text);
                    _options.History?.ForgetText(text);
                    // 同じ読みの予測を引き直す。ユーザー辞書・専門用語集の語は消さない (限界) ので、残ることがある。
                    // 変換エンジンは辞書の語を忘れないため、消した語は _forgottenPredictions で除く。
                    RefreshPredictions();
                    // 本家と同じ: Delete の後は予測の選択から抜ける (次の Delete で別の語を消さない)。
                    _predicting = false;
                    _predictionIndex = -1;
                    return true;
                }
            case VirtualKeys.Return:
                CommitPrediction(_predictions[_predictionIndex]);
                return true;
            case VirtualKeys.Escape:
                _predicting = false;
                return true;
            default:
                // 本家 #1187 #1214: Tab で選んだ語を、続けて打った文字に捨てられない。選んだ語で確定して、打った文字から新しい入力を始める。
                if (_predictionIndex >= 0 && _predictionIndex < _predictions.Count && vk != VirtualKeys.Back && TypesCharacter(e))
                {
                    CommitPrediction(_predictions[_predictionIndex]);
                    StartWith(e);
                    return true;
                }
                _predicting = false;
                return false;
        }
    }

    /// <summary>予測候補を確定する。読み → 語を履歴に「予測から」の印つきで覚えて、次から予測の上位に出す (変換の最初の候補にはしない。Q17)。</summary>
    private void CommitPrediction(string text)
    {
        // 予測を引いた読みで覚える (要件 129)。子音を除く前の読みで引いた登録語 (おk → OK) は、その読みで覚える
        var reading = _text.PredictionReading(out var shown);
        if (RegisteredPredictions(reading, shown).Contains(text)) reading = shown;
        CommitText(text, english: false, _text.TypedRaw, hasJapanese: true);
        if (!_options.LearningPaused()) _options.History?.Remember(reading, text, fromPrediction: true);
    }
}
