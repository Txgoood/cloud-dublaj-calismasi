// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Text.Json;
using CouchSubs.Core.Dubbing;
using SherpaOnnx;

namespace CouchSubs.App.Services;

/// <summary>
/// Runs ONLY in a dedicated child process launched with --speaker-worker.
/// All native Sherpa calls are isolated from the WPF/PS5/audio parent.
/// Input is bounded line-delimited JSON. Learned profiles are local; raw PCM is never persisted.
/// </summary>
internal static class IsolatedSpeakerWorker
{
    private sealed record Packet(string? Pcm, int Channels, int Rate, bool Speech,
        string? Game, string? RenameFrom, string? RenameTo, bool ForgetGame, string? ForgetSpeaker,
        string? Label, int Utterance, long Sequence, long Scope);
    private static void Reply(object value)
    {
        Console.Out.WriteLine(JsonSerializer.Serialize(value));
        Console.Out.Flush();
    }

    public static int Run()
    {
        // Never allow app startup paths, Velopack or WPF in the inference child.
        try
        {
            var model = SherpaSpeakerService.ModelPath;
            if (!File.Exists(model))
            {
                Reply(new { protocol = 1, ready = false, modelLoaded = false });
                return 2;
            }
            var external = Environment.GetEnvironmentVariable("COUCHSUBS_PXPLAY_SPEAKER") == "1";
            using var extractor = new GtaSpeakerEncoder(model, requestGpu: (external || File.Exists(GtaReferenceSpeakerBank.DefaultPath)) &&
                Environment.GetEnvironmentVariable("COUCHSUBS_DISABLE_SPEAKER_DIRECTML") != "1");
            if (extractor.Dimensions <= 0)
            {
                Reply(new { protocol = 1, ready = false, modelLoaded = false });
                return 3;
            }
            var registry = new HybridSpeakerRegistry();
            var references = new GtaReferenceSpeakerBank();
            string? refinementId = null;
            DateTime? baseWriteTime = null;
            var refinementPath = GtaReferenceSpeakerBank.DefaultPath + ".refined";
            if (File.Exists(GtaReferenceSpeakerBank.DefaultPath))
            {
                try
                {
                    var referenceModelHash = GtaReferenceSpeakerBank.ModelHash(model);
                    references = GtaReferenceSpeakerBank.Load(GtaReferenceSpeakerBank.DefaultPath, referenceModelHash, extractor.Dimensions, upgrade: true);
                    baseWriteTime = File.GetLastWriteTimeUtc(GtaReferenceSpeakerBank.DefaultPath);
                    refinementId = referenceModelHash + ":" + GtaReferenceSpeakerBank.ModelHash(GtaReferenceSpeakerBank.DefaultPath);
                    if (File.Exists(refinementPath))
                        references = GtaReferenceSpeakerBank.Load(refinementPath, refinementId, extractor.Dimensions);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
                { /* An invalid local reference file must not disable game learning. */ }
            }
            var learned = new GtaReferenceSpeakerBank();
            var learnedPath = GtaReferenceSpeakerBank.DefaultPath + ".pxplay";
            string? learnedModel = null;
            if (external)
            {
                try
                {
                    var hash = GtaReferenceSpeakerBank.ModelHash(model);
                    learned = GtaReferenceSpeakerBank.Load(learnedPath, hash, extractor.Dimensions);
                    learnedModel = hash;
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) { }
            }
            var learning = new PxPlayProfileLearning(references, learned);
            void SaveLearned()
            {
                if (learnedModel is null) return;
                try { learned.Save(learnedPath, learnedModel); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            }
            var memory = new GameSpeakerMemory(GameSpeakerMemory.DefaultDirectory);
            string? activeGame = null;
            var samples = new float[32000];
            var count = 0;
            string? windowLabel = null;
            var windowUtterance = 0;
            long lastSequence = 0, lastScope = 0;
            var attempted = new HashSet<(string Name, int Utterance)>();
            Reply(new { protocol = 1, ready = true, modelLoaded = true });
            string? input;
            while ((input = Console.In.ReadLine()) is not null)
            {
                if (input.Length is 0 or > 150000) return 4;
                Packet? packet;
                try { packet = JsonSerializer.Deserialize<Packet>(input, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }); }
                catch (JsonException) { return 5; }
                if (packet is null) return 6;
                var requestedGame = GameSpeakerMemory.NormalizeGame(packet.Game);
                if (!string.Equals(activeGame, requestedGame, StringComparison.OrdinalIgnoreCase))
                {
                    activeGame = requestedGame;
                    registry.Reset();
                    memory.Load(activeGame, registry);
                    count = 0;
                    references.ResetContinuity();
                    learning.Reset();
                    attempted.Clear();
                }
                if (packet.Scope != lastScope || packet.Sequence != lastSequence + 1)
                {
                    count = 0;
                    references.ResetContinuity();
                }
                lastScope = packet.Scope;
                lastSequence = packet.Sequence;
                if (packet.ForgetGame)
                {
                    count = 0;
                    registry.Reset();
                    memory.Delete(activeGame);
                    if (external && GtaReferenceSpeakerBank.AppliesTo(activeGame))
                    {
                        learning.Reset();
                        foreach (var character in GtaCharacterCatalog.Embedded.Characters)
                            learned.Forget(character.Name);
                        SaveLearned();
                    }
                    Reply(new { protocol = 1, ready = true, modelLoaded = true });
                    continue;
                }
                if (packet.RenameFrom is not null && packet.RenameTo is not null)
                {
                    count = 0;
                    if (registry.Rename(packet.RenameFrom, packet.RenameTo))
                        memory.Save(activeGame, registry);
                    Reply(new { protocol = 1, ready = true, modelLoaded = true });
                    continue;
                }
                if (packet.ForgetSpeaker is not null)
                {
                    count = 0;
                    if (external && GtaReferenceSpeakerBank.AppliesTo(activeGame))
                    {
                        learning.Reset();
                        if (learned.Forget(packet.ForgetSpeaker)) SaveLearned();
                    }
                    if (registry.Forget(packet.ForgetSpeaker))
                        memory.Save(activeGame, registry);
                    Reply(new { protocol = 1, ready = true, modelLoaded = true });
                    continue;
                }
                if (packet.Channels is < 1 or > 2 ||
                    (packet.Rate != 16000 && packet.Rate != 48000) ||
                    packet.Pcm is null || packet.Pcm.Length > 130000) return 6;
                byte[] bytes;
                try { bytes = Convert.FromBase64String(packet.Pcm); }
                catch (FormatException) { return 7; }
                if (bytes.Length is < 2 or > 192000 || bytes.Length % (2 * packet.Channels) != 0) return 8;
                if (!packet.Speech)
                {
                    count = 0;
                    references.ResetContinuity();
                    Reply(new { protocol = 1, ready = true, modelLoaded = true });
                    continue;
                }
                if (external && packet.Label is not null &&
                    (packet.Label != windowLabel || packet.Utterance != windowUtterance)) count = 0;
                var data = new short[bytes.Length / 2];
                Buffer.BlockCopy(bytes, 0, data, 0, bytes.Length);
                var frames = data.Length / packet.Channels;
                var stride = packet.Rate / 16000;
                SpeakerIdentityResult? identity = null;
                double? inferenceMs = null;
                long? learnedSamples = null;
                string? learnedCharacter = null;
                for (var frame = 0; frame < frames; frame += stride)
                {
                    var sum = 0f;
                    var taps = 0;
                    for (var tap = 0; tap < stride && frame + tap < frames; tap++)
                    {
                        var position = (frame + tap) * packet.Channels;
                        sum += packet.Channels == 2
                            ? (data[position] + data[position + 1]) / 65536f
                            : data[position] / 32768f;
                        taps++;
                    }
                    if (count == 0)
                    {
                        windowLabel = packet.Label;
                        windowUtterance = packet.Utterance;
                    }
                    else if (windowLabel != packet.Label || windowUtterance != packet.Utterance)
                        windowLabel = null;
                    samples[count++] = sum / taps;
                    if (count < samples.Length) continue;
                    var started = System.Diagnostics.Stopwatch.GetTimestamp();
                    var vector = extractor.Extract(samples);
                    if (vector.Length > 0)
                    {
                        var before = registry.Count;
                        var revision = references.Revision;
                        var gta = GtaReferenceSpeakerBank.AppliesTo(activeGame);
                        var result = gta ? references.Match(vector, allowRefinement: !external,
                            Environment.TickCount64, supplemental: external ? learned : null) : null;
                        if (external && gta && learnedModel is not null && windowLabel is { } label &&
                            attempted.Count < 16384 && attempted.Add((label, windowUtterance)))
                        {
                            // Compare actual halves independently using the warmed fixed-size graph.
                            var repeated = new float[samples.Length];
                            var half = samples.Length / 2;
                            float[] EmbedHalf(int offset)
                            {
                                Array.Copy(samples, offset, repeated, 0, half);
                                Array.Copy(samples, offset, repeated, half, half);
                                return extractor.Extract(repeated);
                            }
                            if (learning.Observe(label, windowUtterance, vector, EmbedHalf(0), EmbedHalf(half)))
                            {
                                SaveLearned();
                                learnedSamples = learned.Get(label)?.Count;
                                learnedCharacter = label;
                            }
                        }
                        if (!external) result ??= registry.Resolve(new SpeakerEvidence(null, vector, 0.95f, true, true));
                        identity = result is { Name: { } named, FromReferenceBank: true } ? result with
                        {
                            ReferenceSamples = (references.Get(named)?.Count ?? 0) + (external ? learned.Get(named)?.Count ?? 0 : 0)
                        } : result;
                        if (refinementId is not null && revision != references.Revision &&
                            baseWriteTime == File.GetLastWriteTimeUtc(GtaReferenceSpeakerBank.DefaultPath))
                        {
                            try { references.Save(refinementPath, refinementId); }
                            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                        }
                        if (registry.Count != before)
                            memory.Save(activeGame, registry);
                    }
                    inferenceMs = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    count = 0;
                }
                Reply(new { protocol = 1, ready = true, modelLoaded = true, speaker = identity?.Name, confidence = identity?.Confidence, reference = identity?.FromReferenceBank == true, backend = extractor.Backend,
                    inferenceMs, referenceSamples = identity?.ReferenceSamples, learnedSamples, learnedCharacter });
            }
            return 0;
        }
        catch (Exception)
        {
            // Native faults can terminate this process; never affect the parent.
            try { Reply(new { protocol = 1, ready = false, modelLoaded = false }); }
            catch { }
            return 9;
        }
    }
}
