// SPDX-License-Identifier: AGPL-3.0-only
namespace CouchSubs.Core.Dubbing;

public sealed class PxPlayProfileLearning(GtaReferenceSpeakerBank baseline, GtaReferenceSpeakerBank learned)
{
    private const int RequiredUtterances = 3;
    private const float Agreement = 0.80f;
    private readonly Dictionary<string, List<float[]>> pending = new(StringComparer.Ordinal);
    private readonly HashSet<(string Name, int Utterance)> used = [];

    public void Reset()
    {
        pending.Clear();
        used.Clear();
    }

    public bool Observe(string name, int utterance, float[] vector, float[] firstHalf, float[] secondHalf)
    {
        if (GtaCharacterCatalog.MatchSpeaker(name) != name ||
            GtaReferenceSpeakerBank.Normalize(vector) is not { } normalized ||
            GtaReferenceSpeakerBank.Normalize(firstHalf) is not { } first ||
            GtaReferenceSpeakerBank.Normalize(secondHalf) is not { } second ||
            GtaReferenceSpeakerBank.Similarity(first, second) < Agreement ||
            GtaReferenceSpeakerBank.Similarity(first, normalized) < Agreement ||
            GtaReferenceSpeakerBank.Similarity(second, normalized) < Agreement)
            return false;
        if (baseline.Conflicts(name, normalized, 0.82f) || learned.Conflicts(name, normalized, 0.82f))
            return false;

        var saved = baseline.Get(name) ?? learned.Get(name);
        if (saved is not null && (GtaReferenceSpeakerBank.Similarity(saved.Anchor, normalized) < 0.90f ||
            baseline.Match(normalized, supplemental: learned)?.Name != name))
            return false;

        if (used.Count >= 16384 || !used.Add((name, utterance))) return false;
        if (!pending.TryGetValue(name, out var batch)) pending[name] = batch = [];
        if (batch.Any(sample => GtaReferenceSpeakerBank.Similarity(sample, normalized) < Agreement))
            batch.Clear();
        batch.Add(normalized);
        if (batch.Count < RequiredUtterances) return false;
        var added = learned.AddReferences(name, batch, batch.Count, Agreement);
        pending.Remove(name);
        return added;
    }
}
