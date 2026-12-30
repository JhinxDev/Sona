namespace Sona.Core;

public sealed record VocabularyRules(List<string> Terms, List<Replacement> Replacements)
{
    public static VocabularyRules Parse(string source)
    {
        var terms = new List<string>(); var replacements = new List<Replacement>(); var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in source.Split('\n').Where(x => !string.IsNullOrWhiteSpace(x)))
        {
            var line = raw.Trim(); var equals = line.IndexOf('=');
            var key = (equals < 0 ? line : line[..equals]).Trim(); var value = equals < 0 ? key : line[(equals + 1)..].Trim();
            if (key.Length == 0 || value.Length == 0) throw new FormatException("Add an exact term, or use spoken phrase = exact spelling.");
            if (key.Length > 120 || value.Length > 120) throw new FormatException("Vocabulary terms and spellings must fit in 120 characters.");
            if (!seen.Add(key)) throw new FormatException("Each vocabulary term or spoken correction must be unique.");
            if (equals < 0) terms.Add(key); else replacements.Add(new(key, value));
            if (seen.Count > 200) throw new FormatException("Keep at most 200 vocabulary entries.");
        }
        return new(terms, replacements);
    }

    // "don" must not rewrite "don't", nor "it" the start of "it's". A longer word keeps its
    // possessive, so "jhinx's" is still corrected.
    internal static bool SplitsContraction(string text, int end)
    {
        if (end + 1 >= text.Length || text[end] is not ('\'' or '’') || !char.IsLetter(text[end + 1])) return false;
        if (text[end + 1] is 't' or 'T' && (end + 2 == text.Length || !char.IsLetterOrDigit(text[end + 2]))) return true;
        var start = end;
        while (start > 0 && char.IsLetterOrDigit(text[start - 1])) start--;
        return end - start is 1 or 2;
    }
}
