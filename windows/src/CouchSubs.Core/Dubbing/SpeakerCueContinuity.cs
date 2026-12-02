// SPDX-License-Identifier: AGPL-3.0-only
namespace CouchSubs.Core.Dubbing;

internal sealed class SpeakerCueContinuity
{
    private const int CueGraceMs = 380;
    private string? name;
    private string caption = "";
    private long confirmedAt;
    private int cueId;
    private bool confirmed;
    private string? candidate;

    public (string? Name, int Id) Observe(string text, long now)
    {
        var speaker = SubtitleDialogue.SingleCatalogSpeaker(text);
        if (speaker is null)
        {
            if (confirmed && now - confirmedAt <= CueGraceMs &&
                (string.IsNullOrWhiteSpace(text) || DialogueOcr.IsUnlabelledFragment(text, caption)))
                return (name, cueId);
            Reset();
            return default;
        }

        if (!string.Equals(name, speaker, StringComparison.Ordinal) || now - confirmedAt > 850)
        {
            name = speaker;
            caption = text;
            confirmedAt = now;
            confirmed = false;
            candidate = null;
            cueId++;
            return default;
        }

        if (!confirmed || DialogueOcr.IsSameTurn(caption, text) ||
            DialogueOcr.IsUnlabelledFragment(text[(text.IndexOf(':') + 1)..], caption))
        {
            candidate = null;
        }
        else if (candidate is not null && DialogueOcr.IsSameTurn(candidate, text))
        {
            caption = text;
            candidate = null;
            cueId++;
        }
        else candidate = text;
        confirmedAt = now;
        confirmed = true;
        return (name, cueId);
    }

    public void Reset()
    {
        name = null;
        caption = "";
        confirmed = false;
        candidate = null;
    }
}
