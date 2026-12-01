// SPDX-License-Identifier: AGPL-3.0-only
using System.IO;
using System.Text.Json;
using System.Threading.Channels;
using CouchSubs.Core;

namespace CouchSubs.App.Services;

internal static class LocalLiveDiagnostics
{
    public static void Start(string directory)
    {
        var buffer = Channel.CreateBounded<LiveDiagnostic>(new BoundedChannelOptions(512)
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.DropOldest
        });
        LiveDiagnostics.Sink = item => buffer.Writer.TryWrite(item);
        _ = Task.Run(async () =>
        {
            try
            {
                Directory.CreateDirectory(directory);
                var path = Path.Combine(directory, "live-diagnostics.jsonl");
                while (await buffer.Reader.WaitToReadAsync().ConfigureAwait(false))
                {
                    if (new FileInfo(path) is { Exists: true, Length: > 2_000_000 })
                        File.Move(path, path + ".previous", overwrite: true);
                    using var output = new StreamWriter(path, append: true);
                    for (var count = 0; count < 128 && buffer.Reader.TryRead(out var record); count++)
                        await output.WriteLineAsync(JsonSerializer.Serialize(record)).ConfigureAwait(false);
                    await Task.Delay(250).ConfigureAwait(false);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                LiveDiagnostics.Sink = null;
            }
        });
    }
}
