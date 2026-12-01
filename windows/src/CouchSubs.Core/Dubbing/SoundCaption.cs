// SPDX-License-Identifier: AGPL-3.0-only
using System.Text.RegularExpressions;

namespace CouchSubs.Core.Dubbing;

public static partial class SoundCaption
{
    [GeneratedRegex(@"\[(?<cue>[^\]\r\n]{1,80})\]|\((?<cue>[^)\r\n]{1,80})\)|[♪♫][^♪♫\r\n]{0,80}[♪♫]",
        RegexOptions.CultureInvariant)]
    private static partial Regex Marked();

    [GeneratedRegex(@"^(?:(?:[a-z]\s+)?(?:background\s+)?(?:music|soundtrack|song|sfx|applause|laughter|laughs?|chuckles?|sighs?|gasps?|coughs?|groans?|grunts?|sobs?|silence|static|gunshots?|gunfire|explosions?|footsteps?|sirens?|engines?|doorbell|thunder|phone\s+(?:rings?|buzzes?))(?:\b|$))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Effect();

    public static string DialogueOnly(string text)
    {
        if (text.IndexOfAny(['[', '(', '♪', '♫']) < 0) return text;
        return Marked().Replace(text, match => match.Value[0] is '♪' or '♫' ||
            Effect().IsMatch(match.Groups["cue"].Value.Trim()) ? " " : match.Value)
            .Trim();
    }
}
