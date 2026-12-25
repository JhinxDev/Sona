using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace Sona.Core;

/// <summary>A document around a text box: its address and its page title.</summary>
public readonly record struct FieldPage(string? Address, string? Title);

/// <summary>
/// Which page a text box belongs to. An app can reuse one and the same box for
/// another chat, so the box alone does not prove that the owner is back where the
/// dictation started. Only a one-way code is kept, in memory, with a key that dies
/// with this process. Addresses, titles and names are never stored or reported.
/// </summary>
public sealed partial record FieldPlace
{
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(32);
    /// <summary>Nobody can tell on which page something started. No page is ever equal to this.</summary>
    public static FieldPlace Unclear { get; } = new("", isProof: false);
    private string Code { get; }
    /// <summary>
    /// Seeing this place again means the same chat. A bare start page only shows that no other
    /// page is open: messengers often keep it for every chat, and every new chat can start there.
    /// </summary>
    public bool IsProof { get; }
    private FieldPlace(string code, bool isProof) => (Code, IsProof) = (code, isProof);

    /// <param name="pages">Every document around the box, nearest first.</param>
    /// <returns>Null when no web address shows which page is open.</returns>
    public static FieldPlace? From(IReadOnlyList<FieldPage> pages, string? fieldName)
    {
        var shown = ShownPage(pages);
        if (WebAddress(shown.Address) is not { } uri) return null;
        // An empty "#" at the end is still the same page.
        var parts = pages.Select(page => (page.Address ?? "").TrimEnd('#')).ToList();
        var isProof = NamesOnePage(uri);
        if (!isProof && StableTitle(shown.Title) is { Length: > 0 } title && (uri.AbsolutePath != "/" || uri.Fragment.Trim('#', '!', '/').Length > 0))
        {
            // A plain address such as /inbox can stay the same while the view changes, so
            // the page title and the box's own name have to match too.
            isProof = true; parts.Add(title); parts.Add(fieldName ?? "");
        }
        var text = string.Concat(parts.Select(part => part.Length + ":" + part));
        return new(Convert.ToHexString(HMACSHA256.HashData(Key, Encoding.UTF8.GetBytes(text))), isProof);
    }

    /// <summary>Only the web page itself, for a start outside any text box.</summary>
    /// <param name="pages">Every document around the focus, nearest first.</param>
    public static FieldPlace? FromPage(IReadOnlyList<FieldPage> pages) => From([ShownPage(pages)], null);

    public override string ToString() => nameof(FieldPlace);

    // The outermost web page is the one the owner sees in the window or tab.
    private static FieldPage ShownPage(IReadOnlyList<FieldPage> pages) => pages.LastOrDefault(page => WebAddress(page.Address) != null);

    private static Uri? WebAddress(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.Host.Length > 0 ? uri : null;

    // Chats, documents and threads carry a number or a random key at the end of their
    // address. Anywhere else it may just as well name a workspace or an account.
    private static bool NamesOnePage(Uri uri) =>
        AddressPart().Matches(LastPart(uri.AbsolutePath) + " " + LastPart(uri.Fragment.Split('?')[0])).Any(match =>
        {
            var part = match.Value;
            int digits = part.Count(char.IsAsciiDigit), letters = part.Length - digits;
            return digits >= 5 || part.Length >= 8 && digits >= 2 && letters >= 2
                || part.Length >= 20 && part.Any(char.IsAsciiLetterUpper) && part.Any(char.IsAsciiLetterLower);
        });

    private static string LastPart(string path) => Uri.UnescapeDataString(path.TrimEnd('/').Split('/')[^1]);

    // Unread counters and status marks come and go without the page changing.
    private static string StableTitle(string? title) => EdgeMarks().Replace(Counter().Replace(title ?? "", ""), "");

    [GeneratedRegex("[A-Za-z0-9]+")] private static partial Regex AddressPart();
    [GeneratedRegex(@"\s*[(\[]\d[\d.,'\s]*\+?[)\]]")] private static partial Regex Counter();
    [GeneratedRegex(@"^[\W_]+|[\W_]+$")] private static partial Regex EdgeMarks();
}
