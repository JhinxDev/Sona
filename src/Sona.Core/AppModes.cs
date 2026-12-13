namespace Sona.Core;

/// <summary>One ordered per-app override of the draft style, local cleanup tone, and custom instructions.</summary>
public sealed record AppMode(string App, string Style, string Tone, string Instructions = "")
{
    public static string StyleLabel(string style) => style switch { "Verbatim" => "Verbatim", "Notes" => "Notes", _ => "Clean" };
    public static string ToneLabel(string tone) => tone switch { "casual" => "Casual", "very casual" => "Lowercase", "prompt" => "AI Prompt", _ => "Polished" };
}

/// <summary>Ordered app identity to mode resolution. Never reads window titles or field text.</summary>
public static class AppModes
{
    public const int Maximum = 20;
    public const int MaximumNameLength = 160;
    public const int MaximumInstructionsLength = 500;
    private static readonly string[] Styles = ["Clean", "Verbatim", "Notes"];
    private static readonly string[] Tones = ["formal", "casual", "very casual", "prompt"];

    public static bool ValidName(string? app) =>
        !string.IsNullOrWhiteSpace(app) && app.Trim().Length <= MaximumNameLength && !app.Any(char.IsControl);

    public static bool ValidStyle(string? style) => style is not null && Styles.Contains(style, StringComparer.Ordinal);
    public static bool ValidTone(string? tone) => tone is not null && Tones.Contains(tone, StringComparer.Ordinal);

    public static string CleanInstructions(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var filtered = new string(value.Where(c => !char.IsControl(c) || c is ' ' or '\t').ToArray()).Trim();
        return filtered.Length > MaximumInstructionsLength ? filtered[..MaximumInstructionsLength].TrimEnd() : filtered;
    }

    /// <summary>First matching rule wins. Identities come from the captured destination app only.</summary>
    public static AppMode? Resolve(IEnumerable<AppMode>? modes, IEnumerable<string?>? identities)
    {
        if (modes == null || identities == null) return null;
        var keys = identities
            .Where(identity => !string.IsNullOrWhiteSpace(identity))
            .Select(identity => Normalize(identity!))
            .Where(identity => identity.Length > 0)
            .ToHashSet(StringComparer.Ordinal);
        if (keys.Count == 0) return null;
        foreach (var mode in modes)
        {
            if (mode == null || !ValidName(mode.App)) continue;
            var wanted = Normalize(mode.App);
            if (keys.Contains(wanted)) return mode;
            // "Codex.exe" and "Codex" address the same executable; a package identifier
            // and a friendly display name are compared only by exact normalized text.
            if (keys.Any(key => WithoutExecutableSuffix(key) == WithoutExecutableSuffix(wanted))) return mode;
        }
        return null;
    }

    public static string Normalize(string value) => value.Trim().ToLowerInvariant();
    private static string WithoutExecutableSuffix(string value) =>
        value.EndsWith(".exe", StringComparison.Ordinal) ? value[..^4] : value;
}
