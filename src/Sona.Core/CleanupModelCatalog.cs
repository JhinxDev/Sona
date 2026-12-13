namespace Sona.Core;

public sealed record CleanupLocalModel(
    string Id,
    string Name,
    string File,
    long Bytes,
    string Sha256,
    int ParametersMillions,
    string Protocol,
    int JobMemoryLimitMiB,
    string Repository,
    string Revision,
    string License,
    string Description,
    string Measurements)
{
    public string DownloadUrl => $"https://huggingface.co/{Repository}/resolve/{Revision}/{File}";
    public string SizeLabel => Bytes >= 1024L * 1024 * 1024 ? $"{Bytes / 1073741824d:0.2} GiB" : $"{Bytes / 1048576d:0.0} MiB";
    public bool UsesChatApi => Protocol == "chat";
}

public static class CleanupModelCatalog
{
    public const string DefaultId = "spokenly-cleanup-1";
    public const string RecommendedGpuId = "qwen3.5-4b";

    public static IReadOnlyList<CleanupLocalModel> All { get; } = Array.AsReadOnly(new[]
    {
        new CleanupLocalModel(
            "spokenly-cleanup-1",
            "Spokenly Cleanup 1",
            "cleanup-1-q8_0.gguf",
            639442784L,
            "66509e0fe1578d2ac4b0773c79a6c83e8d6f218618dfe11e4532beacd999b6e8",
            600,
            "completion",
            3072,
            "spokenly/cleanup-1-gguf",
            "79936c95e5c0ea9162ae7a435e64cb3127020e36",
            "Apache-2.0",
            "Ultra-fast CPU/GPU dictation cleaner tuned for low-latency prose, fillers, and quick self-corrections.",
            "RTX 4080 SUPER: 85 ms short median, 604 MiB VRAM."),
        new CleanupLocalModel(
            "qwen3.5-4b",
            "Qwen3.5-4B",
            "Qwen3.5-4B-Q4_K_M.gguf",
            2740937888L,
            "00fe7986ff5f6b463e62455821146049db6f9313603938a70800d1fb69ef11a4",
            4000,
            "chat",
            6144,
            "unsloth/Qwen3.5-4B-GGUF",
            "e87f176479d0855a907a41277aca2f8ee7a09523",
            "Apache-2.0",
            "Harness-grade local cleanup model for GPU. Best AI Prompt formatting, spoken lists, technical prose, and bilingual clarity.",
            "RTX 4080 SUPER: 342 ms short median, 2.6 GiB VRAM."),
        new CleanupLocalModel(
            "gemma-4-e2b",
            "Gemma 4 E2B",
            "gemma-4-E2B-it-Q4_K_M.gguf",
            3106738272L,
            "740185b21d22ceb83a11c3aa62ad5842ef32c70f6096d756bbee85a1e4ec34b8",
            2300,
            "chat",
            4096,
            "unsloth/gemma-4-E2B-it-GGUF",
            "0314792d7f1f7e229411f620751375812bb9faf2",
            "Apache-2.0",
            "Balanced mid-size chat cleanup model with custom instruction and AI Prompt support.",
            "RTX 4080 SUPER: 180 ms short median, 1.4 GiB VRAM.")
    });

    public static CleanupLocalModel? Find(string? id) =>
        string.IsNullOrWhiteSpace(id) ? null : All.FirstOrDefault(m => m.Id == id);

    public static CleanupLocalModel Resolve(string? id) =>
        Find(id) ?? Find(DefaultId)!;
}
