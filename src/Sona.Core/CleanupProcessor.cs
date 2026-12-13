namespace Sona.Core;

public sealed record CleanupOutput(string Text, bool Applied, string Outcome);
public static class CleanupProcessor
{
    public static Task<CleanupOutput> RunAsync(string original, Preferences settings, string app,
        Func<string, CancellationToken, Task<string>> runModel, CancellationToken token, string? activeInstructions = null) =>
        RunPreparedAsync(original, settings, app, (req, ct) => runModel(req.Prompt, ct), token, activeInstructions);

    public static async Task<CleanupOutput> RunPreparedAsync(string original, Preferences settings, string app,
        Func<ProtectedCleanup, CancellationToken, Task<string>> runModel, CancellationToken token, string? activeInstructions = null)
    {
        token.ThrowIfCancellationRequested();
        var basic = TextPipeline.Apply(original, settings);
        var snippet = settings.Snippets.Any(s => s.Trigger.Trim().Equals(original.Trim().TrimEnd('.', '!', '?'), StringComparison.OrdinalIgnoreCase));
        if (!settings.CleanupEnabled || settings.Style == "Verbatim" || snippet) return new(basic, false, "bypassed");
        if (CleanupPolicy.SkipModel(original, settings, activeInstructions)) return new(basic, false, "already-clean");
        var request = CleanupRules.Prepare(original, settings, app, activeInstructions, settings.CleanupModel);
        if (request == null) return new(basic, false, "preserved");
        try
        {
            var output = await runModel(request, token);
            token.ThrowIfCancellationRequested();
            if (!request.TryRestore(output, out var restored)) return new(basic, false, "preserved");
            return new(TextPipeline.Apply(restored, settings), true, "polished");
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is IOException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException or InvalidOperationException)
        { token.ThrowIfCancellationRequested(); return new(basic, false, "unavailable"); }
    }
}
