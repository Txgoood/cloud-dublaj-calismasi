// SPDX-License-Identifier: AGPL-3.0-only
namespace CouchSubs.Core;

/// <summary>Holds changing sentence fragments without delaying short, ordinary menu choices.</summary>
public sealed class AdaptiveScreenText
{
    private sealed record Observation(TextBox Box, string Text, long First, long Last, int Wait);
    private readonly List<Observation> observations = [];

    public bool CanShow(string text, TextBox box, long now, bool english = true)
    {
        if (SubtitleStabilizer.EndsSentence(text)) return true;
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length >= 2 && english && IncompleteEnglishTail(words[^1])) return false;
        // Compact mid-screen panel labels also keep the immediate path.
        if (words.Length < 3 || words.Length == 3 && box.Top >= .20 && box.Bottom <= .75) return true;
        // Short title-case options form menus. Sentence-case text is more likely
        // to be a prompt or a message revealed progressively.
        if (words.Length <= 5 && words.Skip(1).All(word => !char.IsLower(word[0]))) return true;

        observations.RemoveAll(item => now - item.Last > 3000);
        var index = observations.FindIndex(item =>
            Math.Abs(item.Box.Left - box.Left) < .035 && Math.Abs(item.Box.Top - box.Top) < .022);
        if (index < 0)
        {
            if (observations.Count >= 64) observations.RemoveAt(0);
            observations.Add(new(box, text, now, now, 400));
            return false;
        }
        var previous = observations[index];
        if (!string.Equals(previous.Text, text, StringComparison.Ordinal))
        {
            var expanded = text.StartsWith(previous.Text + " ", StringComparison.OrdinalIgnoreCase) ||
                previous.Text.StartsWith(text + " ", StringComparison.OrdinalIgnoreCase);
            observations[index] = new(box, text, now, now, expanded ? Math.Min(950, previous.Wait + 200) : 400);
            return false;
        }
        observations[index] = previous with { Last = now };
        return now - previous.First >= previous.Wait && !text.EndsWith(',') && !text.EndsWith(':');
    }

    private static bool IncompleteEnglishTail(string word) => word.ToLowerInvariant() is
        "a" or "an" or "the" or "your" or "our" or "their" or "my" or "and" or "or" or
        "to" or "of" or "for" or "with" or "from" or "into" or "at";
}
