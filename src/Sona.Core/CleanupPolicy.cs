using System.Text.RegularExpressions;
namespace Sona.Core;

// Auto is deliberately narrow: it bypasses only short, already formatted text.
// Uncertainty stays on the model path; basic literal-preserving rules still run.
public static class CleanupPolicy
{
    private static readonly Regex Words = new(@"[\p{L}\p{N}_]+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex RepairCue = new(
        @"(?:\b(?:um+|uh+|erm|euh+|like|basically|literally|actually|correction|corrige|sorry|scratch that|make that|wait no|no wait|non attends|plut\u00f4t|en fait|finalement|i mean|je veux dire|or rather|rather)\b|,\s*(?:no|non)\b)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50));
    private static readonly Regex PositiveRetract = new(
        @"\b(?:wait\s+actually|actually\s+do|no\s+wait|sorry\s+do|finalement\s+(?:oui|utilise|gardons|fais))\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50));
    private static readonly Regex ListCue = new(
        @"\b(?:first|step\s+(?:one|1)|item\s+(?:one|1)|number\s+one|num\u00e9ro\s+un|bullet(?:\s+point)?)\b.*\b(?:second|step\s+(?:two|2)|item\s+(?:two|2)|number\s+two|deuxi\u00e8me|deuxi\u00e8mement)\b",
        RegexOptions.IgnoreCase | RegexOptions.Singleline | RegexOptions.CultureInvariant,
        TimeSpan.FromMilliseconds(50));

    public static bool HasCorrectionCue(string text)
    {
        try { return RepairCue.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    public static bool HasPositiveRetractionCue(string text)
    {
        try { return PositiveRetract.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    public static bool HasSpokenListCue(string text)
    {
        try { return ListCue.IsMatch(text); }
        catch (RegexMatchTimeoutException) { return false; }
    }

    public static bool SkipModel(string original, Preferences p, string? activeInstructions = null)
    {
        if (p.CleanupMode != "Auto" || p.CleanupTone != "formal" || p.Style != "Clean") return false;
        if (!string.IsNullOrWhiteSpace(p.CleanupInstructions) || !string.IsNullOrWhiteSpace(activeInstructions)) return false;
        var text = original.Trim();
        if (text.Length is < 2 or > 180 || !char.IsUpper(text[0]) || text[^1] is not ('.' or '!' or '?') ||
            text[..^1].IndexOfAny(['.', '!', '?', '\r', '\n', ';', ':', '[', ']', '{', '}', '<', '>']) >= 0) return false;
        try
        {
            if (RepairCue.IsMatch(text) || ListCue.IsMatch(text)) return false;
            var words = Words.Matches(text);
            if (words.Count is 0 or > 28) return false;
            for (var i = 1; i < words.Count; i++)
                if (words[i].Value.Equals(words[i - 1].Value, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }
        catch (RegexMatchTimeoutException) { return false; }
    }
}
