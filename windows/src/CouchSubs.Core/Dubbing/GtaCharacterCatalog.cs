// SPDX-License-Identifier: AGPL-3.0-only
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

    private static GtaCharacterCatalog Load()
    {
        using var source = typeof(GtaCharacterCatalog).Assembly.GetManifestResourceStream("gta-vi-characters.json")
            ?? throw new InvalidOperationException("GTA VI character catalog is missing.");
        return JsonSerializer.Deserialize<GtaCharacterCatalog>(source, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            is { SchemaVersion: 1 } catalog ? catalog
            : throw new InvalidDataException("Unsupported GTA VI character catalog.");
    }
}
