// SPDX-License-Identifier: AGPL-3.0-only
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace CouchSubs.Core.Dubbing;

public sealed record GtaCharacter(string Id, string Name, IReadOnlyList<string> Performers,
    string CreditsSection, IReadOnlyList<string>? Aliases, string? Note, Uri? ProfileUrl, Uri? SceneUrl)
{
    public bool Matches(string query)
    {
        var compare = System.Globalization.CultureInfo.InvariantCulture.CompareInfo;
        const System.Globalization.CompareOptions options =
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace;
        return compare.IndexOf(Name, query, options) >= 0 ||
            Aliases?.Any(alias => compare.IndexOf(alias, query, options) >= 0) == true ||
            Performers.Any(performer => compare.IndexOf(performer, query, options) >= 0);
    }
}

/// <summary>Offline reference metadata. IDs are separate from the user's editable voice library.</summary>
public sealed record GtaCharacterCatalog(int SchemaVersion, string Game, Uri CreditsUrl, Uri DialogueUrl,
    IReadOnlyList<GtaCharacter> Characters)
{
    private static readonly Lazy<GtaCharacterCatalog> Catalog = new(Load);
    public static GtaCharacterCatalog Embedded => Catalog.Value;

    private static readonly Lazy<Dictionary<string, string?>> SpeakerNames = new(BuildSpeakerNames);

    private static Dictionary<string, string?> BuildSpeakerNames()
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var character in Embedded.Characters)
        {
            var key = VoiceKey(character);
            foreach (var name in new[] { character.Name, key }.Concat(character.Aliases ?? []))
            {
                var normalized = NormalizeLabel(name);
                if (!result.TryAdd(normalized, key) && result[normalized] != key)
                    result[normalized] = null;
            }
        }
        return result;
    }

    private static readonly HashSet<string> Titles = new(["SIR", "BIG", "THE", "CAPTAIN", "OFFICER", "DR", "MR", "MRS", "MS"],
        StringComparer.Ordinal);

    /// <summary>
    /// Altyazı çoğu zaman yalnız ilk adı yazar ("Kenton:" için katalogda "Kenton Rees" var). İlk ad yalnız tek karaktere
    /// aitse, tam ad olarak kayıtlı değilse ve genel bir etiket (Local, Worker) değilse takma ad olur (yalnız birebir eşleşme).
    /// </summary>
    private static readonly Lazy<Dictionary<string, string>> FirstNames = new(BuildFirstNames);

    private static Dictionary<string, string> BuildFirstNames()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var owners = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var character in Embedded.Characters)
        {
            var tokens = NormalizeLabel(character.Name).Split(' ');
            var index = 0;
            while (index < tokens.Length - 1 && Titles.Contains(tokens[index])) index++;
            if (tokens.Length < 2 || index >= tokens.Length - 1 && Titles.Contains(tokens[index])) continue;
            var first = tokens[index];
            if (first.Length < 4 || !first.All(char.IsLetter) || VoiceCast.GenericSpeakerGroup(first) is not null) continue;
            if (!owners.TryGetValue(first, out var set)) owners[first] = set = new(StringComparer.Ordinal);
            set.Add(VoiceKey(character));
        }
        foreach (var (first, keys) in owners)
            if (keys.Count == 1 && !SpeakerNames.Value.ContainsKey(first)) result[first] = keys.First();
        return result;
    }

    public static string VoiceKey(GtaCharacter character) => character.Id switch
    {
        "jason-duval" => "JASON",
        "lucia-caminos" => "LUCIA",
        _ => VoiceCast.Key(character.Name),
    };

    private static string NormalizeLabel(string name)
    {
        var text = name.ToUpperInvariant().Replace('’', '\'').Normalize(NormalizationForm.FormD);
        var letters = string.Concat(text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
        return string.Join(' ', letters.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    public static string? MatchSpeaker(string label, bool allowOcrCorrection = false)
    {
        if (string.IsNullOrWhiteSpace(label) || label.Length > 64) return null;
        var name = NormalizeLabel(label);
        if (SpeakerNames.Value.TryGetValue(name, out var exact)) return exact;
        // Yalnız birebir ilk ad; bulanık düzeltme (aşağıda) tam adlarla sınırlı kalır.
        if (FirstNames.Value.TryGetValue(name, out var firstName)) return firstName;
        if (!allowOcrCorrection || name.Length < 5 || !name.All(c => char.IsLetter(c) || c == ' '))
            return null;
        var spaces = name.Count(c => c == ' ');
        string? match = null;
        foreach (var (known, key) in SpeakerNames.Value)
        {
            if (Math.Abs(known.Length - name.Length) > 1 ||
                known.Count(c => c == ' ') != spaces ||
                !VoiceCast.IsSimilarName(name, known)) continue;
            if (key is null || (match is not null && match != key)) return null;
            match = key;
        }
        return match;
    }

    private static GtaCharacterCatalog Load()
    {
        using var source = typeof(GtaCharacterCatalog).Assembly.GetManifestResourceStream("gta-vi-characters.json")
            ?? throw new InvalidOperationException("GTA VI character catalog is missing.");
        return JsonSerializer.Deserialize<GtaCharacterCatalog>(source, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            is { SchemaVersion: 1 } catalog ? catalog
            : throw new InvalidDataException("Unsupported GTA VI character catalog.");
    }
}
