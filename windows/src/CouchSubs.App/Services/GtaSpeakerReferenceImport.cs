// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Text.Json;
using NAudio.Wave.SampleProviders;
using CouchSubs.Core.Dubbing;
using NAudio.Wave;
using Microsoft.ML.OnnxRuntime;
using SherpaOnnx;

namespace CouchSubs.App.Services;

/// <summary>Builds local recognition references from explicitly supplied labelled WAV files.</summary>
internal static class GtaSpeakerReferenceImport
{
    public static int Run(string action, string character, IReadOnlyList<string> paths, string bankPath)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try
        {
            if (GtaCharacterCatalog.MatchSpeaker(character) is null ||
                action is not ("add" or "replace" or "test" or "status" or "remove" or "restore") ||
                paths.Count > 30)
                throw new InvalidDataException("Geçersiz karakter veya ses profili işlemi.");
            var model = SherpaSpeakerService.ModelPath;
            var hash = GtaReferenceSpeakerBank.ModelHash(model);
            using var extractor = new SpeakerEmbeddingExtractor(new SpeakerEmbeddingExtractorConfig
            { Model = SherpaSpeakerService.NativeModelPath(model), NumThreads = 1, Debug = 0, Provider = "cpu" });
            using var vadOptions = new SessionOptions { InterOpNumThreads = 1, IntraOpNumThreads = 1 };
            using var vad = (action is "add" or "replace" or "test") && SileroVadService.IsBundled
                ? new InferenceSession(SileroVadService.ModelPath, vadOptions) : null;
            var firstPath = paths.FirstOrDefault();
            if (action == "restore" && (firstPath is null || !File.Exists(firstPath)))
                throw new InvalidDataException("Geçerli bir yedek dosyası seç.");
            var bank = GtaReferenceSpeakerBank.Load(action == "restore" && firstPath is not null ? firstPath : bankPath, hash, extractor.Dim);
            if (action == "test")
            {
                if (firstPath is null) throw new InvalidDataException("Bir ses dosyası seç.");
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var vector = Extract(firstPath, extractor, vad);
                var result = bank.Match(vector);
                Console.WriteLine(JsonSerializer.Serialize(new { name = result?.Name, confidence = result?.Confidence, elapsedMs = clock.Elapsed.TotalMilliseconds }));
                return 0;
            }
            if (action == "remove") bank.Forget(character);
            if (action is "add" or "replace")
            {
                var examples = paths.Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(path => Extract(path, extractor, vad)).ToArray();
                if (examples.Length == 0) throw new InvalidDataException("En az bir ses örneği seç.");
                var expected = examples[0];
                var quality = 1f;
                foreach (var sample in examples.Skip(1))
                {
                    quality = Math.Min(quality, GtaReferenceSpeakerBank.Similarity(expected, sample));
                    if (quality < 0.80f) throw new InvalidDataException("Ses örnekleri birbirinden fazla farklı. Profili korudum.");
                }
                var average = new float[extractor.Dim];
                foreach (var sample in examples)
                    for (var i = 0; i < average.Length; i++) average[i] += sample[i];
                if (!bank.Add(character, average, examples.Length, examples.Length == 1 ? 0 : quality, action == "replace"))
                    throw new InvalidDataException("Yeni örnek mevcut profille uyuşmuyor. Profili korudum.");
            }
            if (action != "status") bank.Save(bankPath, hash);
            var profile = bank.Get(character);
            Console.WriteLine(JsonSerializer.Serialize(new { count = profile?.Count ?? 0, quality = profile?.Quality ?? 0f }));
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error.Message);
            return 2;
        }
    }

    private static float[] Extract(string path, SpeakerEmbeddingExtractor extractor, InferenceSession? vad)
    {
        using var reader = Open(path, out var provider);
        if (provider.WaveFormat.Channels == 2)
            provider = new StereoToMonoSampleProvider(provider);
        if (provider.WaveFormat.Channels != 1)
            throw new InvalidDataException("Mono veya stereo bir ses dosyası seç.");
        if (provider.WaveFormat.SampleRate != 16000)
            provider = new WdlResamplingSampleProvider(provider, 16000);
        var input = new float[16000 * 12];
        int length = 0;
        while (length < input.Length)
        {
            var read = provider.Read(input, length, input.Length - length);
            if (read <= 0) break;
            length += read;
        }
        if (length < 31000) throw new InvalidDataException("Yaklaşık iki saniyelik konuşma gerekli.");
        // Select a window with sustained audible content, skipping leading/trailing quiet.
        var best = 0;
        var bestScore = -1;
        for (int start = 0; start + 31000 <= length; start += 1600)
        {
            var score = 0;
            for (int end = start; end + 800 <= Math.Min(start + 32000, length); end += 800)
            {
                var energy = 0f;
                for (int sample = end; sample < end + 800; sample++)
                    energy += input[sample] * input[sample];
                if (energy / 800 > 0.00004f) score++;
            }
            if (score > bestScore) { best = start; bestScore = score; }
        }
        if (bestScore < 20) throw new InvalidDataException("Örnekte yeterli konuşma bulunamadı.");
        var samples = new float[32000];
        Array.Copy(input, best, samples, 0, Math.Min(samples.Length, length - best));
        if (vad is not null && !HasSpeech(samples, vad))
            throw new InvalidDataException("Konuşma algılanamadı. Sessizlik veya yalnız arka plan sesi örnek olarak kullanılmaz.");
        using var stream = extractor.CreateStream();
        stream.AcceptWaveform(16000, samples);
        stream.InputFinished();
        return extractor.IsReady(stream) && GtaReferenceSpeakerBank.Normalize(extractor.Compute(stream)) is { } vector
            ? vector : throw new InvalidDataException("Ses örneğinden iz çıkarılamadı.");
    }

    private static bool HasSpeech(float[] samples, InferenceSession vad)
    {
        var input = new float[576];
        var state = new float[256];
        using var sampleRate = OrtValue.CreateTensorValueFromMemory(new long[] { 16000 }, []);
        using var runtime = new RunOptions();
        var speech = 0;
        for (var offset = 0; offset + 512 <= samples.Length; offset += 512)
        {
            Array.Copy(samples, offset, input, 64, 512);
            using var audio = OrtValue.CreateTensorValueFromMemory(input, [1, 576]);
            using var memory = OrtValue.CreateTensorValueFromMemory(state, [2, 1, 128]);
            using var result = vad.Run(runtime, ["input", "state", "sr"], [audio, memory, sampleRate], ["output", "stateN"]);
            if (result[0].GetTensorDataAsSpan<float>()[0] >= 0.55f) speech++;
            result[1].GetTensorDataAsSpan<float>().CopyTo(state);
            Array.Copy(input, 512, input, 0, 64);
        }
        return speech >= 12;
    }

    private static IDisposable Open(string path, out ISampleProvider samples)
    {
        if (Path.GetExtension(path).Equals(".ogg", StringComparison.OrdinalIgnoreCase))
        {
            var vorbis = new NVorbis.VorbisReader(path);
            samples = new VorbisSamples(vorbis);
            return vorbis;
        }
        WaveStream wave = Path.GetExtension(path).Equals(".wav", StringComparison.OrdinalIgnoreCase)
            ? new WaveFileReader(path) : new MediaFoundationReader(path);
        try
        {
            samples = wave.ToSampleProvider();
            return wave;
        }
        catch
        {
            wave.Dispose();
            throw;
        }
    }

    private sealed class VorbisSamples(NVorbis.VorbisReader reader) : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(reader.SampleRate, reader.Channels);
        public int Read(float[] buffer, int offset, int count) => reader.ReadSamples(buffer, offset, count);
    }
}
