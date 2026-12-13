using System.Security.Cryptography;

namespace Sona.App.Audio;

internal static class WhisperAssets
{
    private sealed record PinnedFile(long Bytes, string Sha256, bool Required);

    private static readonly IReadOnlyDictionary<string, PinnedFile> CpuFiles = new Dictionary<string, PinnedFile>(StringComparer.OrdinalIgnoreCase)
    {
        ["ggml-base.dll"] = new(730112, "8d39c07aa87336605b9f635a620dca54717a05ee469a0a8360a98548c13f79f0", true),
        ["ggml-cpu-alderlake.dll"] = new(1020928, "ad8f82b0844638d32ae3430164253c2959c6ced3df91dfe537bf4a4659a78192", false),
        ["ggml-cpu-cannonlake.dll"] = new(1064448, "ee77279108cabd969f343d59e1b276cd4865e253fd9a95ff2964a3ffc8deb1e1", false),
        ["ggml-cpu-cascadelake.dll"] = new(1069056, "5fc36128c3fd4bdd9695a15a6fb107f0ddae8dfdfff5ebeb2c164cb86fab6c44", false),
        ["ggml-cpu-haswell.dll"] = new(1021952, "4f73242546d21ac9d969d7f0b65b59425b6735f200a282217e4bcdb1241b7412", false),
        ["ggml-cpu-icelake.dll"] = new(1069056, "0c81fb0c1eb667d16704db6769746452204765948e0acccf5a4ac0c24d48de87", false),
        ["ggml-cpu-sandybridge.dll"] = new(1051136, "7359322839c10611644a5f4905ae2bf94727f0d75199f7952c0156bbc07428a4", false),
        ["ggml-cpu-skylakex.dll"] = new(1064448, "1677c24c9dfc47e78af1a23151c39d7275198bc6195c6d3c6b303ab845527d48", false),
        ["ggml-cpu-sse42.dll"] = new(854016, "12750ca1f363f89aac65897eec07e263f529fd4935d0ee12922663c7904b95e2", false),
        ["ggml-cpu-x64.dll"] = new(859136, "c693e520294a5c4c664676d32a5adbd4dd4afc737abd7f722299833d46807ad1", false),
        ["ggml.dll"] = new(62464, "854b3c776bf7b5dfe12dc64206a81fece241582d49adff87346b934e1f006361", true),
        ["llama.dll"] = new(3212288, "17b4ba358feaf56560c89842ad8466af79bd34101e2e5e66d0dac069f4b648c2", false),
        ["parakeet.dll"] = new(579072, "b6eee996231ea539416e252b84504930231d3dcf7a86df5d89e1ed25b3fd4dfa", false),
        ["SDL2.dll"] = new(2500096, "de23db1694a3c7a4a735e7ecd3d214b2023cc2267922c6c35d30c7fc7370d677", true),
        ["whisper-server.exe"] = new(747520, "214418f6705775f8a10fa21f9e4c76f1cd64b3446253cb4d6d9ce0d7c54e9292", true),
        ["whisper.dll"] = new(1315840, "9b97c86cc0980bf630c673916b2ab7a3f8f591bc8ed59361210d21d111b61e79", true)
    };

    private static readonly IReadOnlyDictionary<string, PinnedFile> CudaFiles = new Dictionary<string, PinnedFile>(StringComparer.OrdinalIgnoreCase)
    {
        ["cublas64_12.dll"] = new(100033536, "e40202fe4223c1cd2d2dce7beec59e1ed61c7801bd827309183be9b50e358f4c", true),
        ["cublasLt64_12.dll"] = new(473551360, "2a896460bef60ed57ef32b0875812f355a6984e671d638bb632f5e8c1d7a831f", true),
        ["cudart64_12.dll"] = new(553984, "d28e42265da7462162a54da6b7a99ea4fa2caf8139d862bb500db875d0b32dfc", true),
        ["ggml-base.dll"] = new(698880, "b54a7ed111effca72ed1b9b06b826a246441539f05c54077c2358d32201ac25c", true),
        ["ggml-cpu-alderlake.dll"] = new(983552, "fcbab62541129821c4012312f82928e6545d61444d6edd674bc75384a02a2432", false),
        ["ggml-cpu-cannonlake.dll"] = new(1028608, "bc806ac33b512a6042ef1b94d85d28d7592e32d37212463016bad44bb598904c", false),
        ["ggml-cpu-cascadelake.dll"] = new(1029632, "1a8f127ff05c52d8b988fd48fff40cb1059428e3860a490590110cacc5e18228", false),
        ["ggml-cpu-haswell.dll"] = new(984576, "8204e9a317921f307ae72bf66a7b1551fb67c9bcfa3e771f7fbfcffe97c6859c", false),
        ["ggml-cpu-icelake.dll"] = new(1029632, "6e8d70c7c7d87af8fb81be798e41f37e84193e3a3cc72bd37cf40b268479d651", false),
        ["ggml-cpu-sandybridge.dll"] = new(1005056, "28541d727eb91403d19c42b42e3ccbe13816e825fd0d4ab6aa7c7c21e82c8738", false),
        ["ggml-cpu-skylakex.dll"] = new(1028608, "fe17afbfc70eba22bc362ff84c85606ab7ebdc5bc8b6479ccc3ec223cad04602", false),
        ["ggml-cpu-sse42.dll"] = new(843264, "0b31b5eb1eec69626fae17f6688c25082b109f678cea8cf8136060f365cfbbeb", false),
        ["ggml-cpu-x64.dll"] = new(844288, "62e8f400b01dcaba5a4ec263dff7d225a290d2b6c487fbb8f180c8788bd409b8", false),
        ["ggml-cuda.dll"] = new(681573376, "8d3577a656c3cee098d59f607feb979f88b92512a7c07d58c928db40a92fcdff", true),
        ["ggml.dll"] = new(60416, "2f78d9b76139cec82e8b6e039e5e79167bd3f51382fd69032969b8b0d701fffe", true),
        ["llama.dll"] = new(3228672, "b54cd52e8ceb29dc136ef52e3a6ff2a7c7a53f3595897a6cb69ec74a98bf821c", false),
        ["nvblas64_12.dll"] = new(331776, "e42a77405e6e4b1cc661dcfcddead35ec62dcf59c6f9be1a3b5fab73d1f4c616", false),
        ["nvrtc-builtins64_124.dll"] = new(5367808, "79888dba26c51475ea21fc7b47d2b9dd5b1ffaecc8e5ea22a49fa5f5a722eb43", true),
        ["nvrtc64_120_0.dll"] = new(44738048, "3aa3cd8aa10437e212760c0e1ed730807811ec3bc330216dbfde4b26211d2243", true),
        ["parakeet.dll"] = new(571904, "47147bf1605db00afafce3a580b6a49d87b7e296d31c1b4862505f699a2f86b7", false),
        ["SDL2.dll"] = new(2500096, "de23db1694a3c7a4a735e7ecd3d214b2023cc2267922c6c35d30c7fc7370d677", true),
        ["whisper-server.exe"] = new(729088, "38c73c6a55b28634990307fadb69b098f2736a23a49774e70d1d110b51529ab1", true),
        ["whisper.dll"] = new(1313792, "c7d9775804955884e1a12bb2cdefb92d66150e5ddd15fee9d665737cc380c842", true)
    };

    public static string RuntimePath(bool cuda) => Path.Combine(Transcriber.RuntimeRoot, cuda ? "whisper-cuda" : "whisper", "Release");

    public static Task<bool> VerifyAsync(bool cuda, CancellationToken token = default) => VerifyAtAsync(RuntimePath(cuda), cuda, token);

    internal static async Task<bool> VerifyAtAsync(string directory, bool cuda, CancellationToken token = default)
    {
        if (!Directory.Exists(directory) || HasReparsePoint(directory)) return false;
        var table = cuda ? CudaFiles : CpuFiles;
        foreach (var pair in table)
        {
            if (!pair.Value.Required) continue;
            var path = Path.Combine(directory, pair.Key);
            if (!await MatchesAsync(path, pair.Value, token).ConfigureAwait(false)) return false;
        }
        var cpuBackendCount = 0;
        foreach (var path in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            var name = Path.GetFileName(path);
            if (!table.TryGetValue(name, out var pinned)) return false;
            if (!pinned.Required && !await MatchesAsync(path, pinned, token).ConfigureAwait(false)) return false;
            if (name.StartsWith("ggml-cpu-", StringComparison.OrdinalIgnoreCase)) cpuBackendCount++;
        }
        return cpuBackendCount > 0;
    }

    private static async Task<bool> MatchesAsync(string path, PinnedFile expected, CancellationToken token)
    {
        if (!File.Exists(path) || HasReparsePoint(path)) return false;
        var info = new FileInfo(path);
        if (info.Length != expected.Bytes) return false;
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 131072, true);
        var actual = Convert.ToHexString(await SHA256.HashDataAsync(input, token).ConfigureAwait(false)).ToLowerInvariant();
        return actual.Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasReparsePoint(string path)
    {
        for (var current = Path.GetFullPath(path); current != null; current = Path.GetDirectoryName(current))
            if ((File.Exists(current) || Directory.Exists(current)) && (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                return true;
        return false;
    }
}
