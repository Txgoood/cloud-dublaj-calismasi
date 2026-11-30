// SPDX-License-Identifier: AGPL-3.0-only
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Core.Tests;

public sealed class GtaReferenceSpeakerBankTests
{
    private static float[] Voice(int position)
    {
        var value = new float[192];
        value[position] = 1f;
        return value;
    }

    [Fact]
    public void SimilarOrMixedSpeakersAbstainAndUnknownLearningKeepsItsOwnVoice()
    {
        var bank = new GtaReferenceSpeakerBank();
        Assert.True(bank.Add("Jason", Voice(0), 15, 0.95f));
        var similar = Voice(0);
        similar[1] = 0.1f;
        Assert.True(bank.Add("Lucia", similar, 17, 0.93f));
        Assert.Null(bank.Match(Voice(0)));
        Assert.Null(bank.Match(Voice(28)));

        var cast = VoiceCast.CreateGtaCatalogCast();
        var heard = new SpokenLine("Hello.", "Merhaba.", "Ses 1") { IdentifiedByAudio = true };
        var learned = cast.VoiceFor(heard, out var assigned);
        Assert.True(assigned);
        Assert.Equal(learned, cast.VoiceFor(heard, out assigned));
        Assert.False(assigned);
    }

    [Fact]
    public void NameCorrectionAndBackupPersistWithoutMutatingRejectedProfiles()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        var backup = path + ".bak";
        try
        {
            var bank = new GtaReferenceSpeakerBank();
            Assert.True(bank.Add("Jason", Voice(0), 30, 0.96f));
            Assert.True(bank.Add("Jason Duval", Voice(0), 30, 0.96f));
            Assert.False(bank.Add("Jason", Voice(1), 1, 1f));
            Assert.Equal(60, bank.Get("Jason")!.Count);
            bank.Save(path, "test-model");
            File.Copy(path, backup);

            Assert.True(bank.Add("Jason", Voice(1), 15, 0.96f, replace: true));
            Assert.Null(bank.Match(Voice(0)));
            Assert.Equal("JASON", bank.Match(Voice(1))!.Name);

            var restored = GtaReferenceSpeakerBank.Load(backup, "test-model", 192);
            Assert.Equal(60, restored.Get("Jason Duval")!.Count);
            Assert.Equal("JASON", restored.Match(Voice(0))!.Name);
            Assert.Throws<InvalidDataException>(() => GtaReferenceSpeakerBank.Load(backup, "other-model", 192));
        }
        finally
        {
            File.Delete(path);
            File.Delete(backup);
        }
    }

    [Fact]
    public void RefinementNeedsRepeatedEvidenceAndCannotReplaceTheOriginalAnchor()
    {
        var bank = new GtaReferenceSpeakerBank();
        Assert.True(bank.Add("Jason", Voice(0), 16, 0.96f));
        Assert.True(bank.Add("Lucia", Voice(1), 16, 0.96f));
        var plausible = Voice(0);
        plausible[2] = 0.13f;
        bank.Match(plausible, allowRefinement: true, nowMs: 60_000);
        bank.Match(plausible, allowRefinement: true, nowMs: 62_000);
        Assert.Equal(0, bank.Revision);
        Assert.Null(bank.Match(Voice(18), allowRefinement: true, nowMs: 64_000));
        bank.Match(plausible, allowRefinement: true, nowMs: 66_000);
        bank.Match(plausible, allowRefinement: true, nowMs: 68_000);
        Assert.Equal(0, bank.Revision);
        bank.Match(plausible, allowRefinement: true, nowMs: 70_000);
        Assert.Equal(1, bank.Revision);
        Assert.Equal(Voice(0), bank.Get("Jason")!.Anchor);
    }

    [Fact]
    public void Build181MigrationKeepsEveryFieldAndCopiesOriginalBeforeWriting()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "bank.json");
        try
        {
            var original = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
            {
                Version = 2, ModelHash = "test-model",
                Profiles = new Dictionary<string, object>
                {
                    ["JASON"] = new { Anchor = Voice(0), Vector = Voice(0), Count = 27L, Quality = 0.93f }
                }
            });
            File.WriteAllBytes(path, original);
            var migrated = GtaReferenceSpeakerBank.Load(path, "test-model", 192, upgrade: true);
            Assert.Equal(original, File.ReadAllBytes(path + ".build181"));
            Assert.Equal(original, File.ReadAllBytes(path + ".previous"));
            var profile = Assert.IsType<GtaReferenceSpeakerBank.Profile>(migrated.Get("Jason"));
            Assert.Equal(27, profile.Count);
            Assert.Equal(0.93f, profile.Quality);
            Assert.Equal(Voice(0), profile.Anchor);
            Assert.Single(profile.References);
            Assert.Equal("JASON", GtaReferenceSpeakerBank.Load(path, "test-model", 192).Match(Voice(0))?.Name);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void SeparateUtterancesFromOnePersonAreOneIdentityAndCanWinWhenCentroidCannot()
    {
        var bank = new GtaReferenceSpeakerBank();
        var varied = Voice(0);
        varied[0] = 0.55f;
        varied[2] = 0.835f;
        Assert.True(bank.AddReferences("Jason", [Voice(0), varied], 2, 0.7f));
        Assert.True(bank.Add("Lucia", Voice(1), 3, 0.83f));
        var profile = bank.Get("Jason")!;
        Assert.Equal(2, profile.References.Length);
        Assert.True(GtaReferenceSpeakerBank.Similarity(profile.Anchor, Voice(0)) < 0.90f);
        Assert.True(GtaReferenceSpeakerBank.Similarity(profile.Anchor, varied) < 0.90f);
        Assert.Equal("JASON", bank.Match(Voice(0))?.Name);
        Assert.Equal("JASON", bank.Match(varied)?.Name);
        Assert.Equal(2, bank.Count);
    }
}
