namespace Sona.Core;

// Finds the saved microphone in the list Windows reports right now.
public static class MicrophoneChoice
{
    /// <summary>The classic recording API reports at most this many characters of a device name.</summary>
    public const int NameLength = 31;
    private static string Shorten(string name) => name.Length > NameLength ? name[..NameLength] : name;

    /// <summary>
    /// The position of the saved microphone, or -1 when it is not connected. Two devices
    /// with the same name are told apart by the position the chosen one had last.
    /// </summary>
    public static int Find(IReadOnlyList<string> names, string savedName, int lastPosition)
    {
        if (savedName.Length == 0) return -1;
        var wanted = Shorten(savedName);
        bool Matches(int index) => string.Equals(Shorten(names[index]), wanted, StringComparison.Ordinal);
        if (lastPosition >= 0 && lastPosition < names.Count && Matches(lastPosition)) return lastPosition;
        for (var index = 0; index < names.Count; index++) if (Matches(index)) return index;
        return -1;
    }

    /// <summary>The names to show. Equal names get a number so that they can be chosen apart.</summary>
    public static IReadOnlyList<string> Labels(IReadOnlyList<string> names)
    {
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        return names.Select(name =>
        {
            var number = seen[name] = seen.GetValueOrDefault(name) + 1;
            return number == 1 ? name : $"{name} ({number})";
        }).ToList();
    }
}
