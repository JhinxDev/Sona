namespace Sona.Core;

/// <summary>Downloads have no total time limit. They give up only after a while without any data.</summary>
public static class DownloadStall
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);

    public static Task<HttpResponseMessage> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken token, TimeSpan? limit = null) =>
        AwaitDataAsync(wait => client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, wait), token, limit ?? Limit);

    public static Task<int> ReadAsync(Stream source, Memory<byte> buffer, CancellationToken token, TimeSpan? limit = null) =>
        AwaitDataAsync(wait => source.ReadAsync(buffer, wait).AsTask(), token, limit ?? Limit);

    // The clock runs only while waiting for the server, never while hashing or writing.
    private static async Task<T> AwaitDataAsync<T>(Func<CancellationToken, Task<T>> receive, CancellationToken token, TimeSpan limit)
    {
        using var silence = CancellationTokenSource.CreateLinkedTokenSource(token);
        silence.CancelAfter(limit);
        try { return await receive(silence.Token).ConfigureAwait(false); }
        catch (Exception ex) when (silence.IsCancellationRequested && !token.IsCancellationRequested && ex is OperationCanceledException or IOException or HttpRequestException)
        { throw new IOException($"The download stopped because no data arrived for {limit.TotalSeconds:0} seconds. Check the connection and try again.", ex); }
    }
}

/// <summary>Unfinished download files left by a stop or a crash. Finished files never carry these names.</summary>
public static class PartialDownloads
{
    // Held for a whole installation, so that no other Sona mistakes a running download for a stale one.
    public static FileStream Lock(string directory)
    {
        try { return new FileStream(Path.Combine(directory, ".install.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose); }
        catch (IOException ex) when ((ex.HResult & 0xFFFF) is 32 or 33)
        { throw new IOException("Another download is already using this folder.", ex); }
    }

    /// <summary>Removes entries named exactly a prefix plus 32 hex digits that nothing has open.</summary>
    public static void RemoveStale(string directory, params string[] prefixes)
    {
        try
        {
            if (!Directory.Exists(directory) || IsLink(directory)) return;
            foreach (var path in Directory.GetFileSystemEntries(directory))
            {
                var name = Path.GetFileName(path);
                if (!prefixes.Any(prefix => name.Length == prefix.Length + 32 && name.StartsWith(prefix, StringComparison.Ordinal) &&
                    name.AsSpan(prefix.Length).IndexOfAnyExcept("0123456789abcdef") < 0)) continue;
                try
                {
                    if (!Unused(path)) continue;
                    if (Directory.Exists(path)) Directory.Delete(path, true); else File.Delete(path);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Left for the next download. */ }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* Cleanup never blocks a download. */ }
    }

    // A link, or a file that is open anywhere inside, keeps the whole entry. Probing an open file throws.
    private static bool Unused(string path)
    {
        if (IsLink(path)) return false;
        if (Directory.Exists(path)) return Directory.EnumerateFileSystemEntries(path).All(Unused);
        using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        return true;
    }

    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
