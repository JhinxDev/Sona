using Sona.App.Audio;
using Sona.Core;

namespace Sona.App;

/// <summary>
/// The microphone is remembered by name. Windows numbers devices by position, so
/// the position is looked up again whenever it is needed.
/// </summary>
public partial class MainWindow
{
    internal Func<IReadOnlyList<string>>? MicrophonesForTests { get; set; }
    private sealed record DeviceOption(int Id, string Name, string Saved = "", bool Missing = false) { public override string ToString() => Name; }

    private IReadOnlyList<string> Microphones() => arguments.Contains("--test-ui") && MicrophonesForTests != null
        ? MicrophonesForTests()
        : Recorder.Devices().Select(x => x.Name).ToList();

    private IReadOnlyList<string>? ListedMicrophones()
    {
        try { return Microphones(); }
        catch (Exception ex) when (ex is NAudio.MmException or InvalidOperationException) { return null; }
    }

    private void RefreshDevices()
    {
        var names = ListedMicrophones();
        if (names == null) SettingsResult.Text = "Microphone list is unavailable. Windows default remains selected.";
        else MigrateMicrophone(names);
        Device.Items.Clear(); Device.Items.Add(new DeviceOption(-1, "System default"));
        var list = names ?? [];
        var labels = MicrophoneChoice.Labels(list);
        for (var i = 0; i < list.Count; i++) Device.Items.Add(new DeviceOption(i, labels[i], list[i]));
        if (preferences.DeviceName.Length == 0 && preferences.Device < 0) { Device.SelectedIndex = 0; return; }
        var found = preferences.DeviceName.Length == 0 ? -1 : MicrophoneChoice.Find(list, preferences.DeviceName, preferences.Device);
        if (found >= 0)
        {
            preferences.Device = found; preferences.DeviceName = list[found];
            Device.SelectedIndex = found + 1;
            return;
        }
        // A missing device stays chosen. Selecting something else is the owner's decision.
        var missing = new DeviceOption(-1, (preferences.DeviceName.Length > 0 ? preferences.DeviceName : "Saved microphone") + " (not connected)", preferences.DeviceName, Missing: true);
        Device.Items.Add(missing); Device.SelectedItem = missing;
    }

    // Older settings hold only a position. Read it once and write the name down.
    private void MigrateMicrophone(IReadOnlyList<string> names)
    {
        if (preferences.DeviceName.Length != 0 || preferences.Device < 0 || preferences.Device >= names.Count) return;
        preferences.DeviceName = names[preferences.Device];
        if (!preferencesLoad.CanSave) return;
        try { preferences.Save(preferencesPath); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { /* The next save writes it. */ }
    }

    /// <summary>The position to record from now, and the name of the chosen device when it is missing.</summary>
    private (int Device, string? Missing) ResolveMicrophone(string savedName, int lastPosition)
    {
        if (savedName.Length == 0 && lastPosition < 0) return (-1, null);
        var names = ListedMicrophones() ?? [];
        if (savedName.Length == 0) return lastPosition < names.Count ? (lastPosition, null) : (-1, "The saved microphone");
        var found = MicrophoneChoice.Find(names, savedName, lastPosition);
        return found >= 0 ? (found, null) : (-1, savedName);
    }

    // The agent interface speaks in positions. It sees and patches the current one.
    private Preferences WithCurrentMicrophone()
    {
        var current = preferences.Clone();
        if (current.DeviceName.Length == 0) return current;
        var found = MicrophoneChoice.Find(ListedMicrophones() ?? [], current.DeviceName, current.Device);
        if (found >= 0) current.Device = found;
        return current;
    }
}
