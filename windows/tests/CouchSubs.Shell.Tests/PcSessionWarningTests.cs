// SPDX-License-Identifier: AGPL-3.0-only

using CouchSubs.Shell;
using Xunit;

namespace CouchSubs.Shell.Tests;

public sealed class PcSessionWarningTests
{
    private static readonly PcSessionState Healthy = new(120000, null, false, true, false, false);

    [Fact]
    public void HealthySessionHasNoWarning() => Assert.Null(AppController.PcSessionWarning(Healthy));

    [Fact]
    public void MissingSubtitleAndAudioWaitBeforeWarning()
    {
        var fresh = Healthy with { RunningMilliseconds = 5000, SubtitleSeen = false, PxPlayAudioMissing = true };
        Assert.Null(AppController.PcSessionWarning(fresh));
        Assert.Contains("PXPlay", AppController.PcSessionWarning(fresh with { RunningMilliseconds = 30000 }));
        Assert.Contains("altyazı yok", AppController.PcSessionWarning(fresh with { RunningMilliseconds = 60000 }));
    }

    [Fact]
    public void BlackScreenOutranksOtherWarnings() => Assert.Contains("simsiyah",
        AppController.PcSessionWarning(Healthy with { BlackMilliseconds = 10000, OcrFailing = true, GeneralGame = true }));
}
