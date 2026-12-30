using System.Text;
using System.Text.RegularExpressions;
namespace Sona.Core;

public static partial class TextPipeline
{
    // Formatting acts outside literal tokens. It does not invent or paraphrase words.
    private static readonly Regex Protected = new(@"(?m)^[ \t]*```[^\r\n]*\r?\n[\s\S]*?^[ \t]*```[^\r\n]*|^[ \t]*~~~[^\r\n]*\r?\n[\s\S]*?^[ \t]*~~~[^\r\n]*|^(?: {4}|\t)[^\r\n]*(?:\r?\n(?: {4}|\t)[^\r\n]*)*|`[^`]*`|https?://\S+|\S*[/\\]\S+|\b[\w]+[._][\w.]+\b|\b[A-Za-z_]+\([^)]*\)", RegexOptions.CultureInvariant);
    // A hyphen or an apostrophe makes it another word, as in "Uh-huh".
    private static readonly Regex Filler = new(@"(?<![\w]|\w[-'’])(?:um+|uh+|erm|euh+)(?![\w]|[-'’]\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // Letters and words that show the text is Portuguese or German, and words that show it is English or French.
    private static readonly Regex PortugueseOrGerman = new(@"[ãõßäöü]|(?<![\w'’-])(?:eu|tenho|tem|temos|uma|isso|isto|esse|este|esta|muito|mais|com|para|por|em|de|da|foi|ele|ela|quero|preciso|como|que|seu|meu|minha|ser|ter|fazer|vou|vai|cada|sobre|hoje|agora|ou|os|ich|und|nicht|das|ist|ein|eine|einen|einem|einer|der|dem|zu|auf|wir|uns|sie|es|auch|sich|sind|geht|uhr|von|wie|eins|zwei|drei|vier|sechs|sieben|acht|neun|zehn|elf|halb|bin|habe|haben|kann|muss|heute|morgen|hier|noch|nur|wenn|dann|oder|aber|mein|dein|sein|é|não|você|está|estou|são|há|já|também|então|só)(?![\w'’])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex EnglishOrFrench = new(@"(?<![\w'’-])(?:(?:the|and|you|that|this|to|i|of|we|my|your|our|are|have|can|what|with|how|when|if|but|they|he|she|there|here|please|yes|think|just|le|la|les|une|est|et|pas|il|elle|ce|vous|nous|dans|pour|avec|sur|alors|donc|oui)(?!\w)|(?:j|c|l|n|qu)['’](?=\w))", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    // A mark that closes the words before it, unlike the dot that opens ".NET" or ".5".
    private static readonly Regex Mark = new(@"\G(?>[,.;:!?…]+)(?![\p{L}\p{N}_])", RegexOptions.CultureInvariant);
    private static readonly Regex CorrectionMarker = new(@"(?<![\p{L}\p{M}\p{N}_'’-])(?:correction|corrige)\s*:\s*(?=\S)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex SentenceBreak = new(@"(?:[.!?…]+[""'»”’)\]]*|\uE000(?<literal>[0-9]+)\uE001)(?=\s)|\n", RegexOptions.CultureInvariant);
    private static readonly Regex Terminator = new(@"[.!?…][""'»”’)\]]*\z", RegexOptions.CultureInvariant);
    // Case matters: "M." is a title, while "5 m." ends a sentence.
    private static readonly Regex Title = new(@"(?<![\w])(?:Mr|Mrs|Ms|Dr|Prof|Mme|Mlle|M|vs)\.\z", RegexOptions.CultureInvariant);

    public static string Apply(string transcript, Preferences settings)
    {
        if (settings.Style == "Verbatim") return transcript.Trim();
        var literal = new List<string>();
        var text = Protected.Replace(transcript, m => { literal.Add(m.Value); return $"\uE000{literal.Count - 1}\uE001"; });
        // A snippet expands only when the whole utterance matches an explicit trigger, which may hold a literal such as "node.js".
        var snippet = settings.Snippets.FirstOrDefault(s => s.Trigger.Trim().Equals(transcript.Trim().TrimEnd('.', '!', '?'), StringComparison.OrdinalIgnoreCase));
        if (snippet != null) return snippet.Expansion;
        text = RemoveFillers(text, settings.Language);
        foreach (var item in settings.Vocabulary.OrderByDescending(x => x.Spoken.Length))
        {
            if (string.IsNullOrWhiteSpace(item.Spoken)) continue;
            // A literal stays as it was said, unless the vocabulary names exactly that literal.
            for (var i = 0; i < literal.Count; i++) if (literal[i].Equals(item.Spoken.Trim(), StringComparison.OrdinalIgnoreCase)) literal[i] = item.Written;
            var source = text;
            text = Regex.Replace(source, @"(?<![\w])" + Regex.Escape(item.Spoken) + @"(?![\w])",
                m => VocabularyRules.SplitsContraction(source, m.Index + m.Length) ? m.Value : item.Written, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
        text = Regex.Replace(text, @"[ \t]{2,}", " ").Trim(' ', ',');
        text = DictationLayout.Apply(text, settings.Style);
        text = Retract(text, literal);
        for (var i = 0; i < literal.Count; i++) text = text.Replace($"\uE000{i}\uE001", literal[i], StringComparison.Ordinal);
        return text.Trim();
    }

    // A word in small letters only, so "iPhone" keeps its own spelling. Used from a fixed position.
    private static readonly Regex PlainWord = new(@"\G\p{Ll}[\p{Ll}\p{M}'’]*(?![\p{L}\p{M}\p{N}_])", RegexOptions.CultureInvariant);

    // Takes out hesitations with the spaces and commas that only belonged to them. A space the
    // recogniser wrote anywhere else, as before ".NET" or a French question mark, stays.
    private static string RemoveFillers(string text, string language)
    {
        var output = new StringBuilder(text.Length);
        var cursor = 0;
        var removed = false;
        var capital = false;
        // "Um, restart it." The capital that opened the sentence moves to the word that opens it now.
        void Take(int end)
        {
            if (cursor >= end) return;
            var first = text[cursor];
            output.Append(capital && PlainWord.IsMatch(text, cursor) ? char.ToUpperInvariant(first) : first).Append(text, cursor + 1, end - cursor - 1);
            capital = false;
        }
        foreach (Match filler in Filler.Matches(text))
        {
            // All capitals is an acronym, such as ERM.
            if (filler.Index < cursor || filler.Value.All(char.IsUpper) || IsWord(filler, text, language)) continue;
            Take(filler.Index);
            removed = true;
            capital |= char.IsUpper(filler.Value[0]) && OpensSentence(output);
            var end = filler.Index + filler.Length;
            var next = SkipSpaces(text, end);
            var spaced = next > end;
            var ownComma = next < text.Length && text[next] == ',';
            if (ownComma) next = SkipSpaces(text, next + 1);
            var mark = Mark.Match(text, next);
            if (mark.Success && mark.Value[0] is '.' or '!' or '?' or '…' && OpensSentence(output))
            {
                // "Done. Um. Next." The hesitation was a sentence of its own, so its mark goes too.
                next = SkipSpaces(text, next + mark.Length);
            }
            else if (mark.Success)
            {
                TrimSpaces(output);
                // A comma that only set the hesitation off goes with it: "I think, um." keeps one mark.
                if (output.Length > 0 && output[^1] == ',' && mark.Value[0] is ',' or '.' or '!' or '?' or '…') output.Length--;
                // French writes a space before these marks, and the recogniser wrote it.
                if (spaced && !ownComma && mark.Value[0] is '?' or '!' or ';' or ':' &&
                    (language == "fr" || filler.Value.StartsWith("eu", StringComparison.OrdinalIgnoreCase))) output.Append(' ');
            }
            else if (next == text.Length || text[next] is '\r' or '\n') TrimSpaces(output);
            else if (spaced && output.Length > 0 && output[^1] is ',' or '.' or ';' or ':' or '!' or '?' or '…') output.Append(' ');
            cursor = next;
        }
        if (!removed) return text;
        Take(text.Length);
        var result = output.ToString();
        // Nothing but hesitation was said, so no lone mark is left behind.
        return result.All(c => char.IsWhiteSpace(c) || char.IsPunctuation(c)) ? "" : result;
    }

    // "Um" is a word in Portuguese and German, as in "um carro" and "um acht Uhr". Without a chosen
    // language the other words of the text tell.
    private static bool IsWord(Match filler, string text, string language)
    {
        if (!filler.Value.Equals("um", StringComparison.OrdinalIgnoreCase)) return false;
        if (language != "auto") return language is "pt" or "de";
        var next = SkipSpaces(text, filler.Index + filler.Length);
        var setOff = next < text.Length && (text[next] == ',' ||
            text[next] is '.' or '!' or '?' or '…' && OpensSentence(new StringBuilder(text, 0, filler.Index, 0)));
        return !setOff && PortugueseOrGerman.IsMatch(text) && !EnglishOrFrench.IsMatch(text);
    }

    private static int SkipSpaces(string text, int index)
    {
        while (index < text.Length && text[index] is ' ' or '\t') index++;
        return index;
    }

    private static void TrimSpaces(StringBuilder text)
    {
        while (text.Length > 0 && text[^1] is ' ' or '\t') text.Length--;
    }

    private static bool OpensSentence(StringBuilder text)
    {
        var i = text.Length - 1;
        while (i >= 0 && text[i] is ' ' or '\t' or '"' or '\'' or '»' or '”' or '’' or ')' or ']') i--;
        return i < 0 || text[i] is '.' or '!' or '?' or '…' or '\n' or '\r';
    }

    // "Correction:" retracts only the one sentence before it, and only when it opens a sentence of
    // its own. Anything else, such as "one correction: ...", is ordinary speech and stays whole.
    private static string Retract(string text, List<string> literal)
    {
        var marker = CorrectionMarker.Match(text);
        while (marker.Success)
        {
            var before = text[..marker.Index];
            var said = before.TrimEnd().Length;
            var breaks = SentenceBreak.Matches(before).Where(b => EndsSentence(b, before, literal)).Select(b => b.Index + b.Length).ToArray();
            if (said == 0 || !breaks.Any(end => end >= said)) { marker = marker.NextMatch(); continue; }
            var start = breaks.LastOrDefault(end => end < said);
            if (start > 0) while (char.IsWhiteSpace(before[start])) start++;
            text = before[..start] + text[(marker.Index + marker.Length)..];
            marker = CorrectionMarker.Match(text, start);
        }
        return text;
    }

    private static bool EndsSentence(Match end, string text, List<string> literal)
    {
        if (end.Value == "\n") return true;
        // A URL or path takes its closing full stop into the literal token.
        if (end.Groups["literal"].Success) return Terminator.IsMatch(literal[int.Parse(end.Groups["literal"].Value, System.Globalization.CultureInfo.InvariantCulture)]);
        return !Title.IsMatch(text[..(end.Index + end.Length)]);
    }
}
