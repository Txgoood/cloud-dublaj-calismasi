// SPDX-License-Identifier: AGPL-3.0-only
using CouchSubs.Core.Dubbing;
using Xunit;

namespace CouchSubs.Core.Tests;

public sealed class PxPlayProfileLearningTests
{
    [Fact]
    public void CatalogCueRejectsTyposAndMultipleTurns()
    {
        var jason = GtaCharacterCatalog.MatchSpeaker("Jason");
        Assert.NotNull(jason);
        Assert.Equal(jason, SubtitleDialogue.SingleCatalogSpeaker("Jason: Could you send someone\nto bring my car around?"));
        Assert.Null(SubtitleDialogue.SingleCatalogSpeaker("Jasop: Bring my car around."));
        Assert.Null(SubtitleDialogue.SingleCatalogSpeaker("Jason: Bring my car around.\nJoey: Sure."));
        Assert.Null(SubtitleDialogue.SingleCatalogSpeaker("Jason: Bring my car around.\n— Sure."));
        Assert.Null(SubtitleDialogue.SingleCatalogSpeaker("Hey, Jason."));
    }

    [Fact]
    public void LearningRequiresThreeDistinctCoherentTurnsAndPreservesBaseline()
    {
        var baseline = new GtaReferenceSpeakerBank();
        var learned = new GtaReferenceSpeakerBank();
        var learning = new PxPlayProfileLearning(baseline, learned);
        var jason = GtaCharacterCatalog.MatchSpeaker("Jason")!;
        var lucia = GtaCharacterCatalog.MatchSpeaker("Lucia")!;
        var voice = Voice(0);
        var other = Voice(3);
        Assert.True(baseline.Add(lucia, other, 1, 1));

        Assert.False(learning.Observe(jason, 1, voice, voice, other));
        Assert.False(learning.Observe(jason, 1, other, other, other));
        Assert.False(learning.Observe(jason, 1, voice, voice, voice));
        Assert.False(learning.Observe(jason, 1, voice, voice, voice));
        Assert.False(learning.Observe(jason, 2, Voice(0, 0.1f), voice, voice));
        Assert.Null(learned.Get(jason));
        Assert.True(learning.Observe(jason, 3, Voice(0, -0.1f), voice, voice));

        Assert.Null(baseline.Get(jason));
        Assert.Equal(3, learned.Get(jason)?.Count);
        Assert.Equal(1, baseline.Get(lucia)?.Count);
        Assert.Equal(jason, baseline.Match(voice, supplemental: learned)?.Name);
        Assert.Equal(lucia, baseline.Match(other, supplemental: learned)?.Name);
        Assert.Null(baseline.Match(Voice(8), supplemental: learned));
    }

    [Fact]
    public void RunnerUpInAnotherBankCanVetoAName()
    {
        var baseline = new GtaReferenceSpeakerBank();
        var supplemental = new GtaReferenceSpeakerBank();
        var voice = Voice(0);
        Assert.True(baseline.Add("Jason", voice, 1, 1));
        Assert.True(supplemental.Add("Lucia", Voice(0, 0.15f), 1, 1));
        Assert.Null(baseline.Match(voice, supplemental: supplemental));
    }

    private static float[] Voice(int index, float variation = 0)
    {
        var vector = new float[16];
        vector[index] = 1;
        vector[index + 1] = variation;
        return vector;
    }
}
