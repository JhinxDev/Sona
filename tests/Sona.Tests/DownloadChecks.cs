using System.Net;
using Sona.Core;

internal static class DownloadChecks
{
    public static async Task RunAsync(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "sona-download-checks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var limit = TimeSpan.FromMilliseconds(400);
        async Task<Exception?> Install(HttpMessageHandler handler, CancellationToken token = default)
        {
            using var client = new HttpClient(handler);
            try { await new ModelStore(root).InstallAsync("tiny", null, token, client, limit); return null; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException or HttpRequestException) { return ex; }
        }
        try
        {
            var stalled = await Install(new FixtureHandler(() => new PacedStream(1, TimeSpan.Zero, stall: true)));
            check(stalled is IOException && stalled.Message.Contains("no data arrived", StringComparison.Ordinal) && Directory.GetFileSystemEntries(root).Length == 0,
                "A download that stops sending gives up, says why and leaves nothing behind");
            var unanswered = await Install(new FixtureHandler(null));
            check(unanswered is IOException && unanswered.Message.Contains("no data arrived", StringComparison.Ordinal), "A server that never answers is given up the same way");
            var started = System.Diagnostics.Stopwatch.StartNew();
            var slow = await Install(new FixtureHandler(() => new PacedStream(8, TimeSpan.FromMilliseconds(100), stall: false)));
            check(started.Elapsed > limit && slow is IOException && slow.Message.Contains("integrity", StringComparison.Ordinal),
                "A slow download that keeps sending has no total time limit");
            using (var cancel = new CancellationTokenSource(150))
                check(await Install(new FixtureHandler(() => new PacedStream(1, TimeSpan.Zero, stall: true)), cancel.Token) is OperationCanceledException,
                    "Cancelling a quiet download stays a cancellation");

            string Name(string prefix) => Path.Combine(root, prefix + Guid.NewGuid().ToString("N"));
            var stale = Name(".sona-download-"); File.WriteAllText(stale, "left by a crash");
            var running = Name(".sona-download-");
            var stage = Name(".runtime-"); Directory.CreateDirectory(Path.Combine(stage, "licenses")); File.WriteAllText(Path.Combine(stage, "licenses", "LICENSE"), "x");
            var busy = Name(".runtime-"); Directory.CreateDirectory(busy); File.WriteAllText(Path.Combine(busy, "a.dll"), "x");
            var finished = new[] { Path.Combine(root, "other-model.bin"), Path.Combine(root, ".sona-download-notes.txt"), Path.Combine(root, ".download-keep") };
            foreach (var file in finished) File.WriteAllText(file, "keep");
            using (var held = new FileStream(running, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var open = new FileStream(Path.Combine(busy, "b.dll"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                _ = await Install(new FixtureHandler(() => new PacedStream(1, TimeSpan.Zero, stall: false)));
                check(!File.Exists(stale) && File.Exists(running), "A new download removes a stale partial and leaves a running one");
                PartialDownloads.RemoveStale(root, ".runtime-");
                check(!Directory.Exists(stage) && File.Exists(Path.Combine(busy, "a.dll")), "Stale staging folders go, and one with an open file is left whole");
            }
            check(finished.All(File.Exists), "Finished and unrelated files are never removed as partial downloads");
            using (PartialDownloads.Lock(root))
            {
                var waiting = Name(".sona-download-"); File.WriteAllText(waiting, "another process");
                var second = await Install(new FixtureHandler(() => new PacedStream(1, TimeSpan.Zero, stall: false)));
                check(second is IOException && second.Message.Contains("already using", StringComparison.Ordinal) && File.Exists(waiting),
                    "A folder that another download holds is not touched");
            }
        }
        finally { Directory.Delete(root, true); }
    }

    // Without a body the server never answers at all.
    private sealed class FixtureHandler(Func<Stream>? body) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (body == null) await Task.Delay(Timeout.Infinite, token);
            return new(HttpStatusCode.OK) { Content = new StreamContent(body!()) };
        }
    }

    // Sends one byte at a time, then ends or goes quiet.
    private sealed class PacedStream(int chunks, TimeSpan pause, bool stall) : Stream
    {
        private int sent;
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (sent == chunks)
            {
                if (stall) await Task.Delay(Timeout.Infinite, token);
                return 0;
            }
            await Task.Delay(pause, token);
            sent++; buffer.Span[0] = 1; return 1;
        }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
