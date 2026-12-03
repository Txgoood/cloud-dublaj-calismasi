// SPDX-License-Identifier: AGPL-3.0-only
namespace CouchSubs.Core;

public readonly record struct LiveDiagnostic(DateTimeOffset At, long Tick, string Event,
    double? Milliseconds, string? Source, float? Score, long? Samples, int? Line, string? Character, float? RunnerUp, float? Rms, string? Boundary);

public static class LiveDiagnostics
{
    public static Action<LiveDiagnostic>? Sink { get; set; }

    public static void Record(string name, double? milliseconds = null, string? source = null,
        float? score = null, long? samples = null, int? line = null, long? tick = null, string? character = null, float? runnerUp = null,
        float? rms = null, string? boundary = null) =>
        Sink?.Invoke(new(DateTimeOffset.UtcNow, tick ?? Environment.TickCount64, name, milliseconds, source, score, samples, line, character, runnerUp, rms, boundary));

    public static int LineKey(string text) => StringComparer.Ordinal.GetHashCode(text);
}
