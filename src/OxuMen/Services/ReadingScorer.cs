using System.Globalization;
using System.Text;

namespace OxuMen.Services;

public class ReadingScore
{
    // Words in the transcript.
    public int SpokenWordCount { get; set; }

    // With a passage: words from the start of the passage up to the last
    // word the child reached. Without a passage: the spoken word count.
    public int TotalWordsRead { get; set; }

    // With a passage: passage words read correctly. Null without a passage.
    public int? CorrectWordsRead { get; set; }

    // The passage up to where the child stopped, word by word, so the
    // teacher can see which words were missed or read wrong.
    public List<ScoredWord> Words { get; set; } = new();
}

public class ScoredWord
{
    public string Text { get; set; } = string.Empty;

    public bool Correct { get; set; }
}

// Compares what the child said with the passage they were reading.
// A passage word counts as correct when it lines up with a spoken word
// (longest common subsequence), so a skipped word, a wrong word or a
// mispronunciation the model wrote differently is an error, while a
// repeated or self-corrected word is not.
public static class ReadingScorer
{
    private const int MaxWords = 3000;

    private static readonly CultureInfo Azerbaijani =
        CultureInfo.GetCultureInfo("az-Latn-AZ");

    public static ReadingScore Score(string transcript, string? passage)
    {
        var spoken = Tokenize(transcript).Select(Normalize).ToList();

        var score = new ReadingScore
        {
            SpokenWordCount = spoken.Count,
            TotalWordsRead = spoken.Count
        };

        var passageWords = Tokenize(passage);

        if (passageWords.Count == 0 || spoken.Count == 0)
        {
            if (passageWords.Count > 0)
            {
                score.CorrectWordsRead = 0;
            }

            return score;
        }

        var expected = passageWords.Select(Normalize).ToList();
        var (matched, lastSpokenMatch) = Align(expected, spoken);

        // The child reached the last passage word that lines up with
        // something they said. Words they said after that (wrong words at
        // the end) count as attempted passage words too; the rest of the
        // passage was not attempted.
        var lastReached = Array.LastIndexOf(matched, true);
        var spokenAfter = spoken.Count - (lastSpokenMatch + 1);
        var attempted = Math.Min(expected.Count, lastReached + 1 + spokenAfter);

        score.TotalWordsRead = attempted;
        score.CorrectWordsRead = matched.Take(attempted).Count(item => item);
        score.Words = passageWords
            .Take(attempted)
            .Select((word, index) => new ScoredWord
            {
                Text = word,
                Correct = matched[index]
            })
            .ToList();

        return score;
    }

    // For each expected word: does it line up with a spoken word? Also
    // the index of the last spoken word that lined up (-1 if none).
    private static (bool[] Matched, int LastSpokenMatch) Align(
        List<string> expected,
        List<string> spoken)
    {
        var n = Math.Min(expected.Count, MaxWords);
        var m = Math.Min(spoken.Count, MaxWords);

        // lengths[i, j] = LCS of expected[i..] and spoken[j..]
        var lengths = new int[n + 1, m + 1];

        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i, j] = expected[i] == spoken[j]
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        var matched = new bool[expected.Count];
        var lastSpokenMatch = -1;
        int a = 0, b = 0;

        while (a < n && b < m)
        {
            if (expected[a] == spoken[b])
            {
                matched[a] = true;
                lastSpokenMatch = b;
                a++;
                b++;
            }
            else if (lengths[a + 1, b] >= lengths[a, b + 1])
            {
                a++;
            }
            else
            {
                b++;
            }
        }

        return (matched, lastSpokenMatch);
    }

    // Splits into words; punctuation around a word is dropped, so
    // "dedi:" and "dedi" are the same word.
    private static List<string> Tokenize(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return new List<string>();
        }

        return text
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(word => word.Trim(TrimCharacters(word)))
            .Where(word => word.Any(char.IsLetterOrDigit))
            .ToList();
    }

    private static char[] TrimCharacters(string word)
    {
        return word.Where(c => !char.IsLetterOrDigit(c)).Distinct().ToArray();
    }

    // Lower case with Azerbaijani rules (I -> ı, İ -> i), letters and
    // digits only, and the various apostrophes removed.
    private static string Normalize(string word)
    {
        var lower = word.Normalize(NormalizationForm.FormC).ToLower(Azerbaijani);

        return new string(lower.Where(char.IsLetterOrDigit).ToArray());
    }
}
