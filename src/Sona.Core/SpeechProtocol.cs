using System.Text.Json;
namespace Sona.Core;

// Local speech workers share a bounded text reply. NeMo-Speech and Transcribe
// readiness and inventory must identify the requested device and pinned model.
public static class SpeechProtocol
{
    public const int MaximumBytes = 1024 * 1024;
    public const string ParakeetVersion = "0.3.1";
    public const string ParakeetNativeId = "parakeet-tdt-0.6b-v3.oss-align.q8_0";
    public const string NemotronNativeId = "nemotron-3.5-asr-streaming-0.6b.q8_0";
    public const string TranscribeWorkerVersion = "0.6.0";

    public static string ExpectedNemoId(string catalogModelId) => catalogModelId switch
    {
        "nemotron-3.5-asr" => NemotronNativeId,
        _ => ParakeetNativeId
    };
    private static JsonDocument Parse(byte[] bytes)
    {
        if (bytes.Length > MaximumBytes) throw new IOException("Local speech response exceeded its limit.");
        return JsonDocument.Parse(bytes);
    }
    public static string Text(byte[] bytes)
    {
        using var json = Parse(bytes);
        if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("text", out var value) || value.ValueKind != JsonValueKind.String)
            throw new IOException("Local speech returned an invalid text response.");
        var text = value.GetString() ?? "";
        if (text.Length > 24000) throw new IOException("Local speech text exceeded its limit.");
        return text.Trim();
    }
    public static bool ParakeetReady(byte[] bytes, bool cuda)
    {
        using var json = Parse(bytes); var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("ready", out var ready) || ready.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("device", out var device) || device.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("capabilities", out var caps) || caps.ValueKind != JsonValueKind.Array) return false;
        var target = device.GetString();
        var matches = cuda ? string.Equals(target, "CUDA0", StringComparison.OrdinalIgnoreCase) || string.Equals(target, "cuda:0", StringComparison.OrdinalIgnoreCase) : string.Equals(target, "cpu", StringComparison.OrdinalIgnoreCase);
        return matches && caps.EnumerateArray().Any(c => c.ValueKind == JsonValueKind.String && c.GetString() == "asr");
    }
    public static bool ParakeetIdentity(byte[] versionBytes, byte[] inventoryBytes) =>
        ParakeetIdentity(versionBytes, inventoryBytes, "parakeet-v3");

    public static bool ParakeetIdentity(byte[] versionBytes, byte[] inventoryBytes, string expectedCatalogModelId)
    {
        var expectedId = ExpectedNemoId(expectedCatalogModelId);
        using var version = Parse(versionBytes); using var inventory = Parse(inventoryBytes);
        return version.RootElement.ValueKind == JsonValueKind.Object && version.RootElement.TryGetProperty("version", out var v) && v.ValueKind == JsonValueKind.String && v.GetString() == ParakeetVersion &&
            inventory.RootElement.ValueKind == JsonValueKind.Object && inventory.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Array && data.EnumerateArray().Any(m =>
                m.ValueKind == JsonValueKind.Object && m.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() == expectedId &&
                m.TryGetProperty("capability", out var capability) && capability.ValueKind == JsonValueKind.String && capability.GetString() == "transcription");
    }

    public static bool TranscribeWorkerReady(byte[] readyBytes, string expectedModelId, bool requireCuda)
    {
        using var json = Parse(readyBytes);
        var root = json.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return false;
        var hasReadyFlag = root.TryGetProperty("ready", out var readyProp) && readyProp.ValueKind == JsonValueKind.True;
        var hasReadyStatus = root.TryGetProperty("status", out var statusProp) && statusProp.ValueKind == JsonValueKind.String && statusProp.GetString() == "ready";
        if (!hasReadyFlag && !hasReadyStatus) return false;
        if (root.TryGetProperty("ready", out var explicitReady) && explicitReady.ValueKind == JsonValueKind.False) return false;
        if (!root.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String || version.GetString() != TranscribeWorkerVersion) return false;
        string? actualModel = null;
        if (root.TryGetProperty("model", out var modelProp) && modelProp.ValueKind == JsonValueKind.String)
            actualModel = modelProp.GetString();
        else if (root.TryGetProperty("model_id", out var modelIdProp) && modelIdProp.ValueKind == JsonValueKind.String)
            actualModel = modelIdProp.GetString();
        if (actualModel != expectedModelId) return false;
        if (!root.TryGetProperty("backend", out var backend) || backend.ValueKind != JsonValueKind.String) return false;
        var b = backend.GetString() ?? "";
        return requireCuda
            ? b.StartsWith("cuda", StringComparison.OrdinalIgnoreCase)
            : b.StartsWith("cpu", StringComparison.OrdinalIgnoreCase) || b.StartsWith("vulkan", StringComparison.OrdinalIgnoreCase);
    }
}
