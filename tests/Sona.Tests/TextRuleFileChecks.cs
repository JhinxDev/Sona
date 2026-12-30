using System.Text.Json;
using Sona.Core;

// The cases in tests/shared/text-rules*.json are the text rules themselves, shared with other platforms.
internal static class TextRuleFileChecks
{
    private sealed record Rule(string Name, string Style, Replacement[]? Vocabulary, Snippet[]? Snippets, string Input, string Expected, string? Language);

    public static void Run(Action<bool, string> check)
    {
        var directory = Path.Combine(AppContext.BaseDirectory, "shared");
        var files = Directory.Exists(directory) ? Directory.GetFiles(directory, "text-rules*.json") : [];
        check(files.Length > 0, "Shared text rule files are copied next to the tests");
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        foreach (var file in files.Order(StringComparer.Ordinal))
            foreach (var rule in JsonSerializer.Deserialize<Rule[]>(File.ReadAllText(file), options)!)
            {
                var settings = new Preferences
                {
                    Style = rule.Style switch { "clean" => "Clean", "verbatim" => "Verbatim", "notes" => "Notes", _ => throw new InvalidDataException("Unknown style in " + rule.Name) },
                    Language = rule.Language ?? "auto",
                    Vocabulary = [.. rule.Vocabulary ?? []],
                    Snippets = [.. rule.Snippets ?? []]
                };
                var actual = TextPipeline.Apply(rule.Input, settings);
                var name = Path.GetFileName(file) + ": " + rule.Name;
                check(actual == rule.Expected, actual == rule.Expected ? name : name + " gave " + JsonSerializer.Serialize(actual));
            }
    }
}
