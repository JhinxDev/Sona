using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Sona.App;
using Sona.Core;

/// <summary>Draws every page with synthetic drafts, without a microphone, a live profile or the focus.</summary>
internal static class PageGallery
{
    private static readonly string[] Pages = ["DictationTab", "HistoryTab", "ModesTab", "VocabularyTab", "SnippetsTab", "FileTab", "ModelsTab", "SettingsTab"];
    private static readonly string[] Sections = ["SettingsGeneralNav", "SettingsAppearanceNav", "SettingsAudioNav", "SettingsCleanupNav", "SettingsDiscordNav", "SettingsPrivacyNav", "SettingsAboutNav"];

    public static object Run(string output, string theme, int width, int height, bool welcome, int scale = 1)
    {
        output = Path.GetFullPath(output);
        if (Directory.Exists(output)) throw new IOException("Fresh evidence directory required.");
        var profile = Path.Combine(output, "profile");
        Directory.CreateDirectory(profile);
        new Preferences { Theme = theme, RecordingDisplay = "Island", SoundEffects = false, KeepHistory = true, OnboardingDismissed = !welcome, AppModes = [new("Discord", "Clean", "casual"), new("Code", "Notes", "prompt")] }.Save(Path.Combine(profile, "preferences.json"));
        if (!welcome)
        {
            var now = DateTimeOffset.Now;
            HistoryStore.Save(Path.Combine(profile, "history.json"),
            [
                new(Guid.NewGuid(), now.AddMinutes(-4), "so the demo is on thursday um at three", "So the demo is on Thursday at three.", Inserted: true),
                new(Guid.NewGuid(), now.AddMinutes(-52), "remind me to order the usb c cables", "Remind me to order the USB-C cables and check whether the desk lamp is back in stock before Friday.", Saved: true),
                new(Guid.NewGuid(), now.AddDays(-1), "on se voit demain", "On se voit demain à dix heures devant la bibliothèque.", Inserted: true)
            ]);
        }
        Environment.SetEnvironmentVariable("SONA_DATA", profile);
        Exception? failure = null;
        var files = new List<string>();
        var thread = new Thread(() =>
        {
            var app = new ThemeResourceTestApplication();
            app.InitializeComponent();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async () =>
            {
                MainWindow? window = null;
                try
                {
                    window = new MainWindow(["--test-ui"]) { Width = width, Height = height, Left = -20000, Top = -20000, WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                    window.Show();
                    var pages = (TabControl)window.FindName("Pages");
                    async Task Capture(string name)
                    {
                        await Task.Delay(120);
                        window.UpdateLayout();
                        Save((FrameworkElement)window.Content, name);
                    }
                    void Save(FrameworkElement root, string name)
                    {
                        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * scale), (int)Math.Ceiling(root.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                        var backdrop = new DrawingVisual();
                        using (var context = backdrop.RenderOpen()) context.DrawRectangle(window.Background is SolidColorBrush { Color.A: 255 } brush ? brush : Brushes.Black, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight));
                        bitmap.Render(backdrop);
                        bitmap.Render(root);
                        var png = new PngBitmapEncoder();
                        png.Frames.Add(BitmapFrame.Create(bitmap));
                        var path = Path.Combine(output, name + ".png");
                        using (var file = File.Create(path)) png.Save(file);
                        files.Add(name);
                    }
                    async Task CaptureDraft()
                    {
                        var draft = (TextBox)window.FindName("Draft"); var original = (TextBox)window.FindName("Original");
                        original.Text = "um can you move the review to thursday at three and send the blue folder to martin before lunch";
                        draft.Text = "Can you move the review to Thursday at three and send the blue folder to Martin before lunch?";
                        // The test profile has no speech engine, which switches Record off.
                        ((Button)window.FindName("RecordButton")).IsEnabled = true;
                        await Capture("DictationTab-draft");
                        draft.Clear(); original.Clear();
                    }
                    // A failed recognition offers its recording again, on Home and on the recording display.
                    typeof(MainWindow).GetMethod("KeepRecording", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [new byte[44]]);
                    window.OverlayForTests.UpdateRetryNotice("Dictation failed", "Click here to try again.");
                    ((TextBlock)window.FindName("Status")).Text = "Your draft was left untouched";
                    ((TextBlock)window.FindName("StatusDetail")).Text = "Local transcription failed. The recording is kept in memory; choose Try again.";
                    window.OverlayForTests.Left = window.OverlayForTests.Top = -20000; window.OverlayForTests.Show();
                    await Capture("DictationTab-try-again");
                    Save((FrameworkElement)window.OverlayForTests.Content, "Overlay-try-again");
                    window.OverlayForTests.Hide();
                    typeof(MainWindow).GetMethod("DiscardKeptRecording", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
                    ((TextBlock)window.FindName("Status")).Text = "Ready to dictate";
                    ((TextBlock)window.FindName("StatusDetail")).Text = "Hold Ctrl + Windows while you speak. Release to finish.";
                    foreach (var id in Pages)
                    {
                        var tab = pages.Items.OfType<TabItem>().Single(item => System.Windows.Automation.AutomationProperties.GetAutomationId(item) == id);
                        tab.IsSelected = true;
                        ((UIElement)window.FindName("RecentAppsPanel")).Visibility = Visibility.Collapsed; // It names the apps of this PC.
                        if (id == "HistoryTab") ((System.Windows.Controls.ListBox)window.FindName("History")).SelectedIndex = 0; // Shows the actions of a row.
                        if (id != "SettingsTab") { await Capture(id); if (id == "DictationTab") await CaptureDraft(); continue; }
                        foreach (var section in Sections)
                        {
                            ((RadioButton)window.FindName(section)).IsChecked = true;
                            await Capture(section);
                        }
                    }
                }
                catch (Exception ex) { failure = ex; }
                finally { window?.RequestQuit(); app.Shutdown(); Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Background); }
            }));
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(TimeSpan.FromSeconds(60))) throw new TimeoutException("The page gallery did not finish.");
        if (failure != null) throw new InvalidOperationException("The page gallery failed: " + failure.Message, failure);
        return new { theme, width, height, files };
    }
}
