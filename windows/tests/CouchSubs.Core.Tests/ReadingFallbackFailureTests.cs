// SPDX-License-Identifier: AGPL-3.0-only

using CouchSubs.Core;
using Xunit;

namespace CouchSubs.Core.Tests;

public sealed class ReadingFallbackFailureTests
{
    [Fact]
    public void FailingExtraReadsLeaveAnEmptyReading()
    {
        var reading = ReadingFallback.FirstLines(Frame.Blank(200, 100), image =>
            image.Width == 200 && image.Height == 100 ? Reading.Empty : throw new InvalidOperationException());
        Assert.Empty(reading.Lines);
    }

    [Fact]
    public void ExtraReadThatFailsOnceIsRetried()
    {
        var failures = 0;
        var reading = ReadingFallback.FirstLines(Frame.Blank(200, 100), image =>
        {
            if (image.Height == 100) return Reading.Empty;
            if (image.Width == 400) return Reading.Empty;
            if (Interlocked.Exchange(ref failures, 1) == 0) throw new InvalidOperationException();
            return Reading.FromText("Go!");
        });
        Assert.Equal("Go!", reading.Text);
    }

    [Fact]
    public void FailingFirstReadStillSurfaces() => Assert.Throws<InvalidOperationException>(() =>
        ReadingFallback.FirstLines(Frame.Blank(200, 100), _ => throw new InvalidOperationException()));
}
