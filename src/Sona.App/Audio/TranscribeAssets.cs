using System.Formats.Tar;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace Sona.App.Audio;

internal static class TranscribeAssets
{
    internal const string Version = "0.6.0";
    private const string ManifestName = "integrity.json";
    private static readonly SemaphoreSlim installGate = new(1, 1);
    private static readonly HashSet<string> retainedPartials = new(StringComparer.OrdinalIgnoreCase);

    public static string Root => Path.Combine(Transcriber.RuntimeRoot, "transcribe");
    public static string RuntimePath(bool cuda) => Path.Combine(Root, cuda ? $"runtime-cuda-{Version}" : $"runtime-cpu-{Version}");
    public static string MarkerDll(bool cuda) => Path.Combine(RuntimePath(cuda), "transcribe.dll");
    public static bool Present(bool cuda)
    {
        var dir = RuntimePath(cuda);
        if (!File.Exists(Path.Combine(dir, "transcribe.dll")) || !File.Exists(Path.Combine(dir, ManifestName))) return false;
        return !cuda || (File.Exists(Path.Combine(dir, "ggml-cuda.dll")) && File.Exists(Path.Combine(dir, "cublas64_12.dll")) && File.Exists(Path.Combine(dir, "cudart64_12.dll")));
    }
    public static bool CleanupPending { get { lock (retainedPartials) return retainedPartials.Count != 0; } }

    private sealed record ArchiveAsset(string Name, string Url, long Bytes, string Sha256, string RootPrefix);
    private static readonly ArchiveAsset CpuArchive = new(
        "transcribe-native-0.6.0-windows-x86_64-cpu-vulkan.tar.gz",
        $"https://github.com/transcribe-cpp/transcribe.cpp/releases/download/v{Version}/transcribe-native-0.6.0-windows-x86_64-cpu-vulkan.tar.gz",
        18044508L,
        "d30604227513b5b6545544940806379b5d4e2349efd47265d4db6611cdab453f",
        "transcribe-native-windows-x86_64-cpu-vulkan/");
    private static readonly ArchiveAsset CudaArchive = new(
        "transcribe-native-0.6.0-windows-x86_64-cuda.tar.gz",
        $"https://github.com/transcribe-cpp/transcribe.cpp/releases/download/v{Version}/transcribe-native-0.6.0-windows-x86_64-cuda.tar.gz",
        260549781L,
        "6478edc9fba3c0be3b7c8b53a657624175b61a10acbc3680ec4507f70f855246",
        "transcribe-native-windows-x86_64-cuda/");
    private static readonly ArchiveAsset CudaRuntimeZip = new(
        "cudart-llama-bin-win-cuda-12.4-x64.zip",
        "https://github.com/ggml-org/llama.cpp/releases/download/b13171/cudart-llama-bin-win-cuda-12.4-x64.zip",
        391443627L,
        "8c79a9b226de4b3cacfd1f83d24f962d0773be79f1e7b75c6af4ded7e32ae1d6",
        "");

    private sealed record FileEntry(string Path, long Bytes, string Sha256);
    private sealed record Manifest(string Runtime, string Backend, string[] ArchiveHashes, FileEntry[] Files);

    private static string[] ExpectedArchives(bool cuda) => cuda
        ? [CudaArchive.Sha256, CudaRuntimeZip.Sha256]
        : [CpuArchive.Sha256];

    public static async Task<bool> VerifyAsync(bool cuda, CancellationToken token = default)
    {
        if (!Present(cuda)) return false;
        return await VerifyAtAsync(RuntimePath(cuda), cuda, token).ConfigureAwait(false);
    }

    private static async Task<bool> VerifyAtAsync(string directory, bool cuda, CancellationToken token)
    {
        CheckPlainPath(directory);
        var manifestPath = Path.Combine(directory, ManifestName);
        CheckPlainPath(manifestPath);
        if (!File.Exists(manifestPath) || new FileInfo(manifestPath).Length > 256 * 1024) return false;
        Manifest? manifest;
        try { manifest = JsonSerializer.Deserialize<Manifest>(await File.ReadAllBytesAsync(manifestPath, token).ConfigureAwait(false)); }
        catch (JsonException) { return false; }
        if (manifest == null || manifest.Runtime != Version || manifest.Backend != (cuda ? "cuda" : "cpu") ||
            manifest.ArchiveHashes == null || !manifest.ArchiveHashes.SequenceEqual(ExpectedArchives(cuda)) ||
            manifest.Files == null || manifest.Files.Length is < 1 or > 512) return false;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in manifest.Files)
        {
            if (file == null || string.IsNullOrEmpty(file.Path) || !names.Add(file.Path) || file.Bytes < 0 || file.Sha256 is not { Length: 64 }) return false;
            var path = ContainedPath(directory, file.Path);
            CheckPlainPath(path);
            if (!File.Exists(path) || new FileInfo(path).Length != file.Bytes || !file.Sha256.Equals(await HashAsync(path, token).ConfigureAwait(false), StringComparison.OrdinalIgnoreCase)) return false;
        }
        return RequiredFiles(names, cuda) && names.SetEquals(RuntimeFiles(directory));
    }

    public static Task WriteManifestAsync(bool cuda, CancellationToken token = default) =>
        WriteManifestAtAsync(RuntimePath(cuda), cuda, token);

    private static async Task WriteManifestAtAsync(string directory, bool cuda, CancellationToken token)
    {
        var files = RuntimeFiles(directory);
        if (!RequiredFiles(files, cuda)) throw new IOException("Transcribe runtime DLLs or license notices are missing.");
        var entries = new List<FileEntry>();
        foreach (var name in files.Order(StringComparer.OrdinalIgnoreCase))
        {
            token.ThrowIfCancellationRequested();
            var path = ContainedPath(directory, name);
            entries.Add(new(name, new FileInfo(path).Length, await HashAsync(path, token).ConfigureAwait(false)));
        }
        var manifest = new Manifest(Version, cuda ? "cuda" : "cpu", ExpectedArchives(cuda), entries.ToArray());
        await using var output = new FileStream(Path.Combine(directory, ManifestName), FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, true);
        await output.WriteAsync(JsonSerializer.SerializeToUtf8Bytes(manifest), token).ConfigureAwait(false);
    }

    public static async Task InstallAsync(bool cuda, IProgress<int>? progress, CancellationToken token)
    {
        if (!await installGate.WaitAsync(0, token).ConfigureAwait(false)) throw new IOException("A Qwen3-ASR runtime download is already running.");
        var owned = new List<string>();
        try
        {
            if (CleanupPending) throw new IOException("Retry Transcribe partial download cleanup first.");
            CheckPlainPath(Root); Directory.CreateDirectory(Root); CheckPlainPath(Root);
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromMinutes(30));
            var runtime = RuntimePath(cuda); CheckPlainPath(runtime);
            if (File.Exists(runtime)) throw new IOException("An existing Transcribe runtime path was preserved.");
            if (Directory.Exists(runtime))
            {
                if (!await VerifyAsync(cuda, token).ConfigureAwait(false)) throw new IOException("The existing Transcribe runtime differs or is unreceipted and was preserved.");
                progress?.Report(100); return;
            }

            using var client = new HttpClient { Timeout = Timeout.InfiniteTimeSpan };
            var mainArchive = cuda ? CudaArchive : CpuArchive;
            var mainDownload = Path.Combine(Root, ".download-" + Guid.NewGuid().ToString("N"));
            owned.Add(mainDownload);
            await DownloadAsync(client, mainArchive, mainDownload, cuda ? new Progress<int>(p => progress?.Report(p / 2)) : progress, deadline.Token).ConfigureAwait(false);

            string? cudartDownload = null;
            if (cuda)
            {
                cudartDownload = Path.Combine(Root, ".download-" + Guid.NewGuid().ToString("N"));
                owned.Add(cudartDownload);
                await DownloadAsync(client, CudaRuntimeZip, cudartDownload, new Progress<int>(p => progress?.Report(50 + p * 40 / 100)), deadline.Token).ConfigureAwait(false);
            }

            var stage = Path.Combine(Root, ".runtime-" + Guid.NewGuid().ToString("N"));
            owned.Add(stage);
            Directory.CreateDirectory(stage);
            await ExtractTarGzAsync(mainDownload, stage, mainArchive, deadline.Token).ConfigureAwait(false);
            if (cudartDownload != null) await ExtractCudaZipAsync(cudartDownload, stage, deadline.Token).ConfigureAwait(false);
            await WriteManifestAtAsync(stage, cuda, deadline.Token).ConfigureAwait(false);
            if (!await VerifyAtAsync(stage, cuda, deadline.Token).ConfigureAwait(false)) throw new IOException("Transcribe staging integrity verification failed.");
            deadline.Token.ThrowIfCancellationRequested(); CheckPlainPath(runtime);
            Directory.Move(stage, runtime); owned.Remove(stage);
            progress?.Report(100);
        }
        finally
        {
            try
            {
                Exception? failure = null;
                foreach (var path in owned)
                {
                    try { await DeleteOwnedPartialAsync(path).ConfigureAwait(false); }
                    catch (IOException ex) { failure ??= ex; }
                }
                if (failure != null) throw new IOException("A Transcribe partial is still locked. Retry download cleanup.", failure);
            }
            finally { installGate.Release(); }
        }
    }

    public static async Task RetryCleanupAsync()
    {
        await installGate.WaitAsync().ConfigureAwait(false);
        try
        {
            string[] paths; lock (retainedPartials) paths = retainedPartials.ToArray();
            Exception? failure = null;
            foreach (var path in paths)
            {
                try { await DeleteOwnedPartialAsync(path).ConfigureAwait(false); }
                catch (IOException ex) { failure ??= ex; }
            }
            if (failure != null) throw new IOException("A Transcribe partial still needs cleanup.", failure);
        }
        finally { installGate.Release(); }
    }

    private static async Task DeleteOwnedPartialAsync(string path)
    {
        try
        {
            var exact = ContainedPath(Root, Path.GetRelativePath(Root, path));
            var name = Path.GetFileName(exact);
            if (!name.StartsWith(".download-", StringComparison.Ordinal) && !name.StartsWith(".runtime-", StringComparison.Ordinal))
                throw new IOException("Transcribe refused an unowned cleanup path.");
            CheckPlainPath(exact);
            if (Directory.Exists(exact)) CheckTree(exact);
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    if (Directory.Exists(exact)) Directory.Delete(exact, true); else File.Delete(exact);
                    lock (retainedPartials) retainedPartials.Remove(path);
                    return;
                }
                catch (IOException) when (attempt < 20) { await Task.Delay(50).ConfigureAwait(false); }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            lock (retainedPartials) retainedPartials.Add(path);
            throw new IOException("A task-owned Transcribe partial needs retry.", ex);
        }
    }

    private static async Task DownloadAsync(HttpClient client, ArchiveAsset asset, string path, IProgress<int>? progress, CancellationToken token)
    {
        CheckPlainPath(path);
        using var request = new HttpRequestMessage(HttpMethod.Get, asset.Url); request.Headers.UserAgent.ParseAdd("Sona-Transcribe/1");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength is long length && length != asset.Bytes) throw new IOException("Transcribe archive size differs from its pin.");
        await using var source = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[131072]; long total = 0;
        try
        {
            int read;
            while ((read = await source.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
            {
                total += read; if (total > asset.Bytes) throw new IOException("Transcribe download exceeded its pinned size.");
                hash.AppendData(buffer, 0, read); await output.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);
                progress?.Report((int)(total * 90 / asset.Bytes));
            }
            if (total != asset.Bytes || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase)) throw new IOException("Transcribe archive failed its pinned hash check.");
            await output.FlushAsync(token).ConfigureAwait(false);
        }
        finally { Array.Clear(buffer); }
    }

    private static async Task ExtractTarGzAsync(string archivePath, string stage, ArchiveAsset asset, CancellationToken token)
    {
        await using var file = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
        await using var gzip = new GZipStream(file, CompressionMode.Decompress);
        await using var reader = new TarReader(gzip);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        TarEntry? entry;
        while ((entry = await reader.GetNextEntryAsync(false, token).ConfigureAwait(false)) != null)
        {
            token.ThrowIfCancellationRequested();
            if (entry.EntryType is TarEntryType.SymbolicLink or TarEntryType.HardLink) throw new IOException("Linked Transcribe archive entries are not allowed.");
            var name = entry.Name.Replace('\\', '/').TrimStart('.', '/');
            if (entry.EntryType == TarEntryType.Directory) continue;
            if (entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile)) continue;
            if (!name.StartsWith(asset.RootPrefix, StringComparison.Ordinal)) throw new IOException("Transcribe archive root differs from its pin.");
            var relative = name[asset.RootPrefix.Length..];
            if (!AllowedRuntimeFile(relative) || !targets.Add(relative)) continue;
            total = checked(total + entry.Length);
            if (entry.Length < 0 || entry.Length > 1024L * 1024 * 1024 || total > 2048L * 1024 * 1024) throw new IOException("Transcribe archive exceeded its extraction bound.");
            var target = ContainedPath(stage, relative);
            CheckPlainPath(target);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (entry.DataStream != null)
            {
                await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
                await entry.DataStream.CopyToAsync(output, token).ConfigureAwait(false);
                if (output.Length != entry.Length) throw new IOException("Transcribe extracted member size differs.");
            }
        }
    }

    private static async Task ExtractCudaZipAsync(string archivePath, string stage, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(archivePath);
        if (zip.Entries.Count > 512) throw new IOException("CUDA runtime archive has too many entries.");
        long total = 0;
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000) throw new IOException("Linked CUDA archive entries are not allowed.");
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
            var name = Path.GetFileName(entry.FullName);
            if (!name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) continue;
            total += entry.Length;
            if (entry.Length > 1024L * 1024 * 1024 || total > 2L * 1024 * 1024 * 1024) throw new IOException("CUDA runtime exceeded its extraction limit.");
            var target = ContainedPath(stage, name);
            CheckPlainPath(target);
            if (File.Exists(target)) continue;
            await using var input = entry.Open();
            await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true);
            await input.CopyToAsync(output, token).ConfigureAwait(false);
            if (output.Length != entry.Length) throw new IOException("CUDA extracted member size differs.");
        }
    }

    private static bool RequiredFiles(HashSet<string> names, bool cuda)
    {
        var baseOk = names.Contains("transcribe.dll") && names.Contains("ggml.dll") && names.Contains("ggml-base.dll") && names.Contains("licenses/LICENSE");
        if (!baseOk) return false;
        return !cuda || (names.Contains("ggml-cuda.dll") && names.Contains("cublas64_12.dll") && names.Contains("cudart64_12.dll"));
    }

    private static bool AllowedRuntimeFile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains('\\')) return false;
        if (name.StartsWith("licenses/", StringComparison.Ordinal)) return name.Length > 9;
        return !name.Contains('/') && (name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || name == "contract.json");
    }

    private static HashSet<string> RuntimeFiles(string directory)
    {
        CheckPlainPath(directory); CheckTree(directory);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(directory, path).Replace('\\', '/');
            if (name == ManifestName) continue;
            if (!AllowedRuntimeFile(name) || !names.Add(name) || names.Count > 512) throw new IOException("Transcribe runtime contains an unexpected file.");
        }
        return names;
    }

    private static void CheckTree(string directory)
    {
        CheckPlainPath(directory);
        foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
        {
            CheckPlainPath(entry);
            if (Directory.Exists(entry)) CheckTree(entry);
        }
    }

    private static string ContainedPath(string directory, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || relative.Contains(':') || Path.IsPathRooted(relative)) throw new IOException("Transcribe path escaped its runtime directory.");
        var segments = relative.Replace('\\', '/').Split('/');
        if (segments.Any(p => p.Length == 0 || p is "." or ".." || p.EndsWith('.') || p.EndsWith(' '))) throw new IOException("Transcribe path has an unsafe segment.");
        var root = Path.GetFullPath(directory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(root, relative));
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new IOException("Transcribe path escaped its runtime directory.");
        return path;
    }

    private static void CheckPlainPath(string path)
    {
        for (var current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked Transcribe paths were preserved.");
    }

    private static async Task<string> HashAsync(string path, CancellationToken token)
    {
        CheckPlainPath(path);
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
        return Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false)).ToLowerInvariant();
    }
}
