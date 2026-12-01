// SPDX-License-Identifier: AGPL-3.0-only
namespace CouchSubs.Core.Dubbing;

public sealed record SubtitleDisplayLine(string Text, string? Speaker = null, string? Color = null);

public static class SubtitlePresentation
{
    private static readonly string[] Colors = ["#E6D57F", "#83DCE6", "#FFAFA2", "#C6B4FE", "#A7E6AB", "#F5BE88"];

    public static IReadOnlyList<SubtitleDisplayLine> Lines(string original, string translation, Func<string, bool>? knownSpeaker)
    {
        return SubtitleDialogue.Parse(original, translation, knownSpeaker).Select(line =>
        {
            if (line.Speaker is not { } speaker) return new SubtitleDisplayLine(line.Turkish);
            var key = TextMatch.Normalize(speaker).ToUpperInvariant();
            var hash = 0u;
            foreach (var c in key) hash = unchecked(hash * 31 + c);
            var color = key switch { "JASON" => Colors[0], "LUCIA" => Colors[1], _ => Colors[hash % Colors.Length] };
            return new SubtitleDisplayLine(line.Turkish, speaker, color);
        }).ToArray();
    }

    public static bool IsReliableBox(TextBox? candidate) => candidate is { } b &&
        b.Left >= 0 && b.Top >= 0 && b.Right <= 1 && b.Bottom <= 1 &&
        b.Right - b.Left is >= .012 and <= .88 && b.Bottom - b.Top is >= .008 and <= .24;
}
