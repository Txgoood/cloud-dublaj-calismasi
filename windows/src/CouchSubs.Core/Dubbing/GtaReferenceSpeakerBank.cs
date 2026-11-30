// SPDX-License-Identifier: AGPL-3.0-only
using System.Security.Cryptography;
using System.Text.Json;

namespace CouchSubs.Core.Dubbing;

/// <summary>Model-specific reference vectors stored locally, independently of learned game speakers.</summary>
public sealed class GtaReferenceSpeakerBank
{
    private sealed record StoredBank(int Version, string ModelHash, Dictionary<string, Profile> Profiles);
    public sealed record Profile(float[] Anchor, float[] Vector, long Count, float Quality);
    private readonly Dictionary<string, Profile> profiles = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (int Streak, long LastUpdate)> refinement = new(StringComparer.Ordinal);
    public static string DefaultPath => Path.Combine(GameSpeakerMemory.DefaultDirectory, "gta-vi-references.json");
    public int Count => profiles.Count;
    public int Revision { get; private set; }

    public static bool AppliesTo(string? game) => game?.Trim().ToUpperInvariant() is
        "GTA 6" or "GTA VI" or "GRAND THEFT AUTO 6" or "GRAND THEFT AUTO VI";

    public static string ModelHash(string model)
    {
        using var input = File.OpenRead(model);
        return Convert.ToHexString(SHA256.HashData(input));
    }

    public static GtaReferenceSpeakerBank Load(string path, string modelHash, int dimensions)
    {
        var bank = new GtaReferenceSpeakerBank();
        if (!File.Exists(path)) return bank;
        if (new FileInfo(path).Length > 4_000_000)
            throw new InvalidDataException("Speaker reference file is too large.");
        using var file = File.OpenRead(path);
        var saved = JsonSerializer.Deserialize<StoredBank>(file);
        if (saved is not { Version: 2, Profiles: not null } || saved.ModelHash != modelHash ||
            saved.Profiles.Count > GtaCharacterCatalog.Embedded.Characters.Count)
            throw new InvalidDataException("Speaker references do not match the installed model.");
        foreach (var (name, profile) in saved.Profiles)
        {
            if (GtaCharacterCatalog.MatchSpeaker(name) != name ||
                profile is not { Anchor: not null, Vector: not null, Count: > 0, Quality: >= 0 and <= 1 } ||
                profile.Anchor.Length != dimensions || profile.Vector.Length != dimensions ||
                Normalize(profile.Anchor) is not { } anchor || Normalize(profile.Vector) is not { } vector ||
                Similarity(anchor, vector) < 0.94f)
                throw new InvalidDataException("Invalid speaker reference.");
            bank.profiles.Add(name, profile with { Anchor = anchor, Vector = vector });
        }
        return bank;
    }

    public Profile? Get(string name) => GtaCharacterCatalog.MatchSpeaker(name) is { } key
        ? profiles.GetValueOrDefault(key) : null;

    public bool Add(string name, float[] vector, int count, float quality, bool replace = false)
    {
        var key = GtaCharacterCatalog.MatchSpeaker(name);
        var normalized = Normalize(vector);
        if (key is null || normalized is null || count < 1 || quality is not (>= 0 and <= 1)) return false;
        if (!replace && profiles.TryGetValue(key, out var old))
        {
            var agreement = Similarity(old.Anchor, normalized);
            if (agreement < 0.85f || old.Count > long.MaxValue - count) return false;
            var combinedCount = old.Count + count;
            var weight = (float)((double)count / combinedCount);
            var combined = Blend(old.Anchor, normalized, weight);
            if (Similarity(old.Anchor, combined) < 0.94f) return false;
            profiles[key] = new Profile(combined, combined, combinedCount,
                Math.Min(Math.Min(old.Count > 1 ? old.Quality : 1f, count > 1 ? quality : 1f), agreement));
        }
        else profiles[key] = new Profile(normalized, normalized, count, quality);
        return true;
    }

    public bool Forget(string name) =>
        GtaCharacterCatalog.MatchSpeaker(name) is { } key && profiles.Remove(key);

    public void Save(string path, string modelHash)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temporary, JsonSerializer.Serialize(new StoredBank(2, modelHash, profiles)));
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public SpeakerIdentityResult? Match(float[] input, bool allowRefinement = false, long nowMs = 0)
    {
        if (profiles.Count == 0 || Normalize(input) is not { } vector) return null;
        string? name = null;
        float first = -1, second = -1;
        foreach (var (candidate, profile) in profiles)
        {
            if (vector.Length != profile.Vector.Length) continue;
            var score = Similarity(vector, profile.Vector);
            if (score > first)
            {
                second = first;
                first = score;
                name = candidate;
            }
            else second = Math.Max(second, score);
        }
        if (name is null || first < 0.90f || first - second < 0.08f)
        {
            if (allowRefinement) ResetContinuity();
            return null;
        }
        if (allowRefinement) Refine(name, vector, first, second, nowMs);
        return new SpeakerIdentityResult(name, SpeakerIdentitySource.VoiceEmbedding, first, FromReferenceBank: true);
    }

    private string? lastConfirmed;

    public void ResetContinuity()
    {
        if (lastConfirmed is { } key && refinement.TryGetValue(key, out var state))
            refinement[key] = (0, state.LastUpdate);
        lastConfirmed = null;
    }

    private void Refine(string name, float[] vector, float first, float second, long nowMs)
    {
        var profile = profiles[name];
        if (lastConfirmed != name) ResetContinuity();
        if (profile.Count < 3 || first < 0.97f || first - second < 0.13f ||
            Similarity(profile.Anchor, vector) < 0.97f)
        {
            ResetContinuity();
            return;
        }
        lastConfirmed = name;
        var (streak, lastUpdate) = refinement.GetValueOrDefault(name);
        streak++;
        if (streak < 3 || nowMs - lastUpdate < 60_000)
        {
            refinement[name] = (Math.Min(streak, 3), lastUpdate);
            return;
        }
        var updated = Blend(profile.Vector, vector, 0.03f);
        if (Similarity(profile.Anchor, updated) >= 0.98f)
        {
            profiles[name] = profile with { Vector = updated };
            Revision++;
        }
        refinement[name] = (0, nowMs);
    }

    private static float[] Blend(float[] left, float[] right, float weight)
    {
        var averaged = new float[left.Length];
        for (var i = 0; i < left.Length; i++) averaged[i] = (1 - weight) * left[i] + weight * right[i];
        return Normalize(averaged)!;
    }

    public static float Similarity(float[] left, float[] right)
    {
        if (left.Length != right.Length) return -1;
        var score = 0f;
        for (var i = 0; i < left.Length; i++) score += left[i] * right[i];
        return Math.Clamp(score, -1f, 1f);
    }

    public static float[]? Normalize(float[] vector)
    {
        if (vector.Length is < 16 or > 4096 || vector.Any(value => !float.IsFinite(value))) return null;
        var norm = Math.Sqrt(vector.Sum(value => (double)value * value));
        return norm > 1e-8 ? vector.Select(value => (float)(value / norm)).ToArray() : null;
    }
}
