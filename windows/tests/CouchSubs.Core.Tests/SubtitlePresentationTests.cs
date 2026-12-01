// SPDX-License-Identifier: AGPL-3.0-only
using CouchSubs.Core.Dubbing;

namespace CouchSubs.Core.Tests;

public sealed class SubtitlePresentationTests
{
    [Fact]
    public void SourcesProvideStableSeparateSpeakerColors()
    {
        static bool Known(string name) => name.Equals("Jason", StringComparison.OrdinalIgnoreCase) || name == "Lucia";
        var colors = SubtitlePresentation.Lines("Jason: Good idea.\nLucia: Let's go.",
            "İyi fikir.\nLucia: Hadi gidelim.", Known);
        Assert.Equal(new SubtitleDisplayLine("İyi fikir.", "Jason", "#E6D57F"), colors[0]);
        Assert.Equal(new SubtitleDisplayLine("Hadi gidelim.", "Lucia", "#83DCE6"), colors[1]);
        Assert.Equal(colors[0].Color, Assert.Single(SubtitlePresentation.Lines("JASON: Yes.", "Evet.", Known)).Color);
    }

    [Fact]
    public void UnnamedDialogueKeepsWhiteTextAndCoverRequiresAValidBox()
    {
        Assert.Equal(new SubtitleDisplayLine("Bir dakika."), Assert.Single(SubtitlePresentation.Lines("Wait a minute.", "Bir dakika.", null)));
        Assert.False(SubtitlePresentation.IsReliableBox(null));
        Assert.False(SubtitlePresentation.IsReliableBox(new TextBox(.01, .01, .99, .99)));
        Assert.True(SubtitlePresentation.IsReliableBox(new TextBox(.4, .85, .6, .89)));
    }

    [Fact]
    public void LanguagePrefixIsNotANameAndOnlyGenericLabelIsNormalized()
    {
        var entries = SubtitlePresentation.Lines("In Italian: We can go.\nLocål: Hi.\nBRIÁN: Bye.",
            "İtalyanca: Gidebiliriz.\nLocål: Merhaba.\nBRIÁN: Hoşça kal.", _ => true);
        Assert.Equal(new SubtitleDisplayLine("Gidebiliriz."), entries[0]);
        Assert.Equal("Local", entries[1].Speaker);
        Assert.Equal("Merhaba.", entries[1].Text);
        Assert.Equal("BRIÁN", entries[2].Speaker);
    }
}
