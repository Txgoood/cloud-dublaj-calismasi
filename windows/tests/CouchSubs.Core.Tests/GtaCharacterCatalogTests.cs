// SPDX-License-Identifier: AGPL-3.0-only
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Core.Tests;

public sealed class GtaCharacterCatalogTests
{
    [Fact]
    public void EmbeddedCatalogContainsUniqueCreditedEntriesAndSeparatesAndyFromAndrew()
    {
        var catalog = GtaCharacterCatalog.Embedded;
        Assert.Equal(1, catalog.SchemaVersion);
        Assert.Equal("GTA VI", catalog.Game);
        Assert.True(catalog.Characters.Count >= 200);
        Assert.Equal(catalog.Characters.Count, catalog.Characters.Select(character => character.Id).Distinct().Count());
        Assert.All(catalog.Characters, character =>
        {
            Assert.False(string.IsNullOrWhiteSpace(character.Name));
            Assert.NotEmpty(character.Performers);
            Assert.All(character.Performers, performer => Assert.False(string.IsNullOrWhiteSpace(performer)));
        });

        var jason = Assert.Single(catalog.Characters, character => character.Id == "jason-duval");
        Assert.Contains("Dylan Rourke", jason.Performers);
        Assert.True(jason.Matches("jason"));
        var shirley = Assert.Single(catalog.Characters, character => character.Id == "shirley-baker");
        Assert.True(shirley.Matches("carolee"));
        var andrew = Assert.Single(catalog.Characters, character => character.Id == "andrew-from-chuck-s");
        var andy = Assert.Single(catalog.Characters, character => character.Id == "andy");
        Assert.True(andrew.Matches("Andrew"));
        Assert.False(andy.Matches("Andrew"));
        Assert.False(jason.Matches("Jasop"));
    }
}
