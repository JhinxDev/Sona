using System.Text.Json;
namespace Sona.Core;

public sealed record Replacement(string Spoken, string Written);
public sealed record Snippet(string Trigger, string Expansion);
public enum PreferencesLoadStatus { Missing, Loaded, Unavailable }
public sealed record PreferencesLoadResult(Preferences Value, PreferencesLoadStatus Status, string? Message = null)
{
    public bool CanSave => Status != PreferencesLoadStatus.Unavailable;
}
public sealed class Preferences
{
    // Guard the destination, not just this object: UI saves use JSON-cloned candidates.
    private static readonly object persistenceGate = new();
    private static readonly HashSet<string> unavailablePaths = new(StringComparer.OrdinalIgnoreCase);
    private const string RecoveryMessage = "Saved preferences could not be read. Temporary defaults are in use. Your saved file is preserved; restore access or repair the file, then restart Sona before saving settings.";
    public bool LiveTranscription { get; set; }
    public bool PasteCompletedDraft { get; set; } = true;
    public bool EnterToSend { get; set; }
    public bool SoundEffects { get; set; } = true;
    public string Language { get; set; } = "auto";
    public string Engine { get; set; } = "Auto";
    public string Model { get; set; } = "auto";
    public int ModelIdleMinutes { get; set; } = 10;
    public string RecordingDisplay { get; set; } = "Capsule";
    public string Theme { get; set; } = "charcoal";
    public string ShortcutMode { get; set; } = "Hold";
    public bool KeepHistory { get; set; }
    public bool HistoryPaused { get; set; }
    public string Style { get; set; } = "Clean";
    public bool CleanupEnabled { get; set; }
    public string CleanupMode { get; set; } = "Always";
    public string CleanupTone { get; set; } = "formal";
    public string CleanupEngine { get; set; } = "Auto";
    public string CleanupModel { get; set; } = CleanupModelCatalog.DefaultId;
    public string CleanupInstructions { get; set; } = "";
    public int CleanupIdleMinutes { get; set; } = 10;
    // The chosen microphone is remembered by name, because Windows numbers devices by
    // position and unplugging another one moves them. Device keeps the last position:
    // it tells two devices with the same name apart and migrates older settings.
    public int Device { get; set; } = -1;
    public string DeviceName { get; set; } = "";
    public bool AutoInsert { get; set; } = true;
    public bool InsertOnReturn { get; set; }
    public bool CopyToClipboard { get; set; }
    public bool CopyOnInsertionFailure { get; set; }
    public bool CheckForUpdates { get; set; }
    public bool CloseToTray { get; set; } = true;
    public bool Startup { get; set; }
    public bool ProtectionEnabled { get; set; }
    public bool DiscordDisconnected { get; set; }
    public bool SilenceIncoming { get; set; } = true;
    public int ProtectionReleaseDelayMs { get; set; } = 200;
    public string ProtectionShortcut { get; set; } = "ctrl+shift+h";
    public List<string> WatchedApps { get; set; } = ["ChatGPT.exe", "OpenAI.ChatGPT-Desktop_2p2nqsd0c76g0", "OpenAI.Codex_2p2nqsd0c76g0"];
    public List<string> Terms { get; set; } = [];
    public List<Replacement> Vocabulary { get; set; } = [new("codex", "Codex"), new("jhinx", "Jhinx"), new("github", "GitHub"), new("next cloud", "Nextcloud"), new("power shell", "PowerShell")];
    public List<Snippet> Snippets { get; set; } = [new("review my changes", "Review the current changes for correctness, accessibility, and regressions. Preserve unrelated work.")];
    // Native-only professional settings. The CLI/MCP settings view deliberately keeps
    // its existing bounded surface; these are managed in the Sona UI.
    public List<AppMode> AppModes { get; set; } = [];
    public bool OnboardingDismissed { get; set; }

    public Preferences Clone() => new()
    {
        LiveTranscription = LiveTranscription,
        PasteCompletedDraft = PasteCompletedDraft,
        EnterToSend = EnterToSend,
        SoundEffects = SoundEffects,
        Language = Language,
        Engine = Engine,
        Model = Model,
        ModelIdleMinutes = ModelIdleMinutes,
        RecordingDisplay = RecordingDisplay,
        Theme = Theme,
        ShortcutMode = ShortcutMode,
        KeepHistory = KeepHistory,
        HistoryPaused = HistoryPaused,
        Style = Style,
        CleanupEnabled = CleanupEnabled,
        CleanupMode = CleanupMode,
        CleanupTone = CleanupTone,
        CleanupEngine = CleanupEngine,
        CleanupModel = CleanupModel,
        CleanupInstructions = CleanupInstructions,
        CleanupIdleMinutes = CleanupIdleMinutes,
        Device = Device,
        DeviceName = DeviceName,
        AutoInsert = AutoInsert,
        InsertOnReturn = InsertOnReturn,
        CopyToClipboard = CopyToClipboard,
        CopyOnInsertionFailure = CopyOnInsertionFailure,
        CheckForUpdates = CheckForUpdates,
        CloseToTray = CloseToTray,
        Startup = Startup,
        ProtectionEnabled = ProtectionEnabled,
        DiscordDisconnected = DiscordDisconnected,
        SilenceIncoming = SilenceIncoming,
        ProtectionReleaseDelayMs = ProtectionReleaseDelayMs,
        ProtectionShortcut = ProtectionShortcut,
        WatchedApps = [.. WatchedApps],
        Terms = [.. Terms],
        Vocabulary = [.. Vocabulary],
        Snippets = [.. Snippets],
        AppModes = AppModes.Select(m => new AppMode(m.App, m.Style, m.Tone, m.Instructions)).ToList(),
        OnboardingDismissed = OnboardingDismissed
    };

    public bool GeneralSettingsEqual(Preferences? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        return Language == other.Language &&
            Engine == other.Engine &&
            Style == other.Style &&
            Device == other.Device &&
            DeviceName == other.DeviceName &&
            SoundEffects == other.SoundEffects &&
            PasteCompletedDraft == other.PasteCompletedDraft &&
            EnterToSend == other.EnterToSend &&
            LiveTranscription == other.LiveTranscription &&
            AutoInsert == other.AutoInsert &&
            InsertOnReturn == other.InsertOnReturn &&
            CopyToClipboard == other.CopyToClipboard &&
            CopyOnInsertionFailure == other.CopyOnInsertionFailure &&
            CheckForUpdates == other.CheckForUpdates &&
            CloseToTray == other.CloseToTray &&
            Startup == other.Startup &&
            KeepHistory == other.KeepHistory &&
            ShortcutMode == other.ShortcutMode &&
            Theme == other.Theme &&
            RecordingDisplay == other.RecordingDisplay &&
            ModelIdleMinutes == other.ModelIdleMinutes &&
            CleanupEnabled == other.CleanupEnabled &&
            CleanupMode == other.CleanupMode &&
            CleanupTone == other.CleanupTone &&
            CleanupEngine == other.CleanupEngine &&
            CleanupModel == other.CleanupModel &&
            CleanupInstructions == other.CleanupInstructions &&
            CleanupIdleMinutes == other.CleanupIdleMinutes &&
            AppModes.SequenceEqual(other.AppModes);
    }

    public static Preferences Load(string path) => LoadWithStatus(path).Value;
    public static PreferencesLoadResult LoadWithStatus(string path)
    {
        var fullPath = Path.GetFullPath(path);
        lock (persistenceGate)
        {
            try
            {
                var settings = ReadExisting(fullPath);
                settings.Normalize();
                unavailablePaths.Remove(fullPath);
                return new(settings, PreferencesLoadStatus.Loaded);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                unavailablePaths.Remove(fullPath);
                return new(new(), PreferencesLoadStatus.Missing);
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                unavailablePaths.Add(fullPath);
                return new(new(), PreferencesLoadStatus.Unavailable, RecoveryMessage);
            }
        }
    }
    private static Preferences ReadExisting(string path) =>
        JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? throw new JsonException("Preferences must be an object.");
    public void Normalize()
    {
        if (Language is not ("auto" or "en" or "fr")) Language = "auto";
        if (Engine is not ("Auto" or "FastCpu")) Engine = "Auto";
        if (Model != "auto" && !ModelCatalog.All.Any(m => m.Id == Model)) Model = "auto";
        ModelIdleMinutes = Math.Clamp(ModelIdleMinutes, 0, 240);
        if (RecordingDisplay is not ("Island" or "Wavebar" or "Capsule" or "Panel")) RecordingDisplay = "Capsule";
        Theme = ThemeCatalog.Resolve(Theme).Id;
        if (ShortcutMode is not ("Hold" or "Toggle")) ShortcutMode = "Hold";
        if (CleanupMode is not ("Always" or "Auto")) CleanupMode = "Always";
        if (CleanupTone is not ("formal" or "casual" or "very casual" or "prompt")) CleanupTone = "formal";
        if (CleanupEngine is not ("Auto" or "Cpu")) CleanupEngine = "Auto";
        CleanupModel = CleanupModelCatalog.Resolve(CleanupModel).Id;
        CleanupInstructions = Sona.Core.AppModes.CleanInstructions(CleanupInstructions);
        CleanupIdleMinutes = Math.Clamp(CleanupIdleMinutes, 0, 240);
        if (Style is not ("Clean" or "Verbatim" or "Notes")) Style = "Clean";
        if (Device < -1 || Device > 255) Device = -1;
        if (DeviceName is not { Length: <= 128 } || DeviceName.Any(char.IsControl)) DeviceName = "";
        ProtectionReleaseDelayMs = Math.Clamp(ProtectionReleaseDelayMs, 0, 5000);
        if (!Sona.Core.ProtectionShortcut.TryParse(ProtectionShortcut, out _, out _)) ProtectionShortcut = "ctrl+shift+h";
        WatchedApps = (WatchedApps ?? []).Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 160 && !x.Any(char.IsControl) && !x.Contains('\\') && !x.Contains('/')).Distinct(StringComparer.OrdinalIgnoreCase).Take(50).ToList();
        Terms = (Terms ?? []).Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 120).Distinct(StringComparer.OrdinalIgnoreCase).Take(200).ToList();
        Vocabulary = (Vocabulary ?? new Preferences().Vocabulary).Where(x => x != null && !string.IsNullOrWhiteSpace(x.Spoken) && !string.IsNullOrWhiteSpace(x.Written) && x.Spoken.Length <= 120 && x.Written.Length <= 120).DistinctBy(x => x.Spoken, StringComparer.OrdinalIgnoreCase).Take(200).ToList();
        Snippets = (Snippets ?? new Preferences().Snippets).Where(x => x != null && !string.IsNullOrWhiteSpace(x.Trigger) && !string.IsNullOrWhiteSpace(x.Expansion) && x.Trigger.Length <= 120 && x.Expansion.Length <= 4000).DistinctBy(x => x.Trigger, StringComparer.OrdinalIgnoreCase).Take(200).ToList();
        // Ordered rules: first valid rule per app wins and invalid styles/tones fall back
        // to their defaults instead of silently disabling the whole override.
        AppModes = (AppModes ?? []).Where(x => x != null && Sona.Core.AppModes.ValidName(x.App))
            .Select(x => x with
            {
                App = x.App.Trim(),
                Style = Sona.Core.AppModes.ValidStyle(x.Style) ? x.Style : "Clean",
                Tone = Sona.Core.AppModes.ValidTone(x.Tone) ? x.Tone : "formal",
                Instructions = Sona.Core.AppModes.CleanInstructions(x.Instructions)
            })
            .DistinctBy(x => x.App, StringComparer.OrdinalIgnoreCase).Take(Sona.Core.AppModes.Maximum).ToList();
    }
    public void Save(string path)
    {
        var fullPath = Path.GetFullPath(path);
        lock (persistenceGate)
        {
            if (unavailablePaths.Contains(fullPath)) throw new IOException(RecoveryMessage);
            // Detect a file that became unreadable after startup before replacing it.
            // Do not use File.Exists: it also returns false on access failures.
            try { _ = ReadExisting(fullPath); }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or System.Security.SecurityException)
            {
                unavailablePaths.Add(fullPath);
                throw new IOException(RecoveryMessage, ex);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
            AtomicFile.WriteAllText(fullPath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
    }
}