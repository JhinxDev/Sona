using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Shapes;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sona.App;

internal sealed class ShellBorder : Border
{
    protected override AutomationPeer OnCreateAutomationPeer() => new ShellBorderPeer(this);

    private sealed class ShellBorderPeer(ShellBorder owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Custom;
        protected override string GetClassNameCore() => nameof(ShellBorder);
    }
}

public partial class Overlay : Window
{
    private static readonly DependencyPropertyKey ActiveAppIconPropertyKey = DependencyProperty.RegisterReadOnly(nameof(ActiveAppIcon), typeof(ImageSource), typeof(Overlay), new PropertyMetadata(Windows.ApplicationIconCache.DefaultIcon));
    public static readonly DependencyProperty ActiveAppIconProperty = ActiveAppIconPropertyKey.DependencyProperty;
    public ImageSource ActiveAppIcon => (ImageSource)GetValue(ActiveAppIconProperty);
    private ImageSource appIcon = Windows.ApplicationIconCache.DefaultIcon;
    private bool quietIdentity = true;
    public void UpdateAppIcon(ImageSource icon) { appIcon = icon; RefreshIconPresence(); }
    private void RefreshIconPresence()
    {
        var available = !quietIdentity && !ReferenceEquals(appIcon, Windows.ApplicationIconCache.DefaultIcon);
        SetValue(ActiveAppIconPropertyKey, available ? appIcon : Windows.ApplicationIconCache.DefaultIcon);
        PanelIconPlate.Visibility = CapsuleIconPlate.Visibility = IslandIconPlate.Visibility = WavebarIconPlate.Visibility = NoticeIcon.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        PanelIconColumn.Width = new GridLength(available ? 20 : 0);
        CapsuleIconColumn.Width = new GridLength(available ? 20 : 0);
        IslandIconColumn.Width = new GridLength(available ? 24 : 0);
        WavebarIconColumn.Width = new GridLength(available ? 22 : 0);
    }
    private const int SampleCount = 28;
    private const int CapsuleCount = 24;
    private const int IslandCount = 16;
    private const int WavebarCount = 14;
    private readonly double[] samples = new double[SampleCount];
    private readonly double[] displayed = new double[SampleCount];
    private readonly Rectangle[] panelBars = new Rectangle[SampleCount];
    private readonly Rectangle[] capsuleBars = new Rectangle[CapsuleCount];
    private readonly Rectangle[] islandBars = new Rectangle[IslandCount];
    private readonly Rectangle[] wavebarBars = new Rectangle[WavebarCount];
    private readonly DispatcherTimer animation;
    private readonly Stopwatch frameClock = new();
    private System.Windows.Forms.Screen? targetScreen;
    private HwndSource? source;
    private bool listening;
    private bool hasSamples;
    private double indicatorSeconds;
    internal bool SuppressNativeDisplayForTests { get; set; }
    private bool retainedNotice;
    private string display = "Panel";
    private string transcriptText = "";
    private string? lastLabel, lastHint;

    public event Action? StopRequested;
    public event Action? CancelRequested;
    public event Action? QuickCleanupRequested;
    private void QuickCleanup_Click(object sender, RoutedEventArgs e) => QuickCleanupRequested?.Invoke();
    public void SetQuickCleanup(string mode, bool enabled)
    {
        var symbol = mode == "Auto" ? "A" : mode == "Always" ? "✦" : "○";
        CapsuleCleanup.Content = IslandCleanup.Content = symbol;
        CapsuleCleanup.IsEnabled = IslandCleanup.IsEnabled = enabled;
        var next = mode == "Off" ? "Auto" : mode == "Auto" ? "Always" : "Off";
        var tip = enabled ? $"Text cleanup: {mode}. Click for {next}." : $"Text cleanup: {mode}. Available after this draft finishes.";
        var name = $"Text cleanup: {mode}. Click for {next}.";
        CapsuleCleanup.ToolTip = IslandCleanup.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(CapsuleCleanup, name);
        System.Windows.Automation.AutomationProperties.SetName(IslandCleanup, name);
    }

    public Overlay()
    {
        InitializeComponent();
        for (var i = 0; i < SampleCount; i++) { panelBars[i] = MakeBar(3.5, 2); PanelWave.Children.Add(panelBars[i]); }
        for (var i = 0; i < CapsuleCount; i++) { capsuleBars[i] = MakeBar(3, 1.5); CapsuleWave.Children.Add(capsuleBars[i]); }
        for (var i = 0; i < IslandCount; i++) { islandBars[i] = MakeBar(3, 1.25); IslandWave.Children.Add(islandBars[i]); }
        for (var i = 0; i < WavebarCount; i++) { wavebarBars[i] = MakeBar(2.5, 1.25); WavebarWave.Children.Add(wavebarBars[i]); }
        animation = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        animation.Tick += Animate;
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(hwnd, -20, GetWindowLongPtr(hwnd, -20) | 0x08000080);
            source = HwndSource.FromHwnd(hwnd);
            source?.AddHook(PreventActivation);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) { frameClock.Restart(); animation.Start(); }
            else { animation.Stop(); frameClock.Reset(); ResetWaveform(); }
        };
        SizeChanged += (_, _) => { RefreshTranscriptTail(); Position(); };
        Closed += (_, _) => { animation.Stop(); animation.Tick -= Animate; source?.RemoveHook(PreventActivation); };
    }

    private static Rectangle MakeBar(double width, double margin)
    {
        var bar = new Rectangle { Width = width, Height = 3, RadiusX = width / 2, RadiusY = width / 2, Margin = new Thickness(margin, 0, margin, 0), VerticalAlignment = VerticalAlignment.Center };
        bar.SetResourceReference(Shape.FillProperty, "Accent");
        return bar;
    }

    private static string NormalizeDisplayId(string? id)
    {
        if (string.Equals(id, "Island", StringComparison.OrdinalIgnoreCase)) return "Island";
        if (string.Equals(id, "Wavebar", StringComparison.OrdinalIgnoreCase)) return "Wavebar";
        if (string.Equals(id, "Capsule", StringComparison.OrdinalIgnoreCase)) return "Capsule";
        return "Panel";
    }

    public void SetDisplay(string id)
    {
        display = NormalizeDisplayId(id);
        if (retainedNotice)
        {
            NoticeDisplay.Visibility = Visibility.Visible;
            PanelDisplay.Visibility = CapsuleDisplay.Visibility = IslandDisplay.Visibility = WavebarDisplay.Visibility = TranscriptArea.Visibility = Visibility.Collapsed;
            Width = 240; MinHeight = 62;
            Shell.Padding = new Thickness(8); Shell.CornerRadius = new CornerRadius(20);
            if (IsVisible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Position);
            return;
        }
        NoticeDisplay.Visibility = Visibility.Collapsed;
        PanelDisplay.Visibility = display == "Panel" ? Visibility.Visible : Visibility.Collapsed;
        CapsuleDisplay.Visibility = display == "Capsule" ? Visibility.Visible : Visibility.Collapsed;
        IslandDisplay.Visibility = display == "Island" ? Visibility.Visible : Visibility.Collapsed;
        WavebarDisplay.Visibility = display == "Wavebar" ? Visibility.Visible : Visibility.Collapsed;
        var panel = display == "Panel";
        ReviewDraft.Visibility = panel ? Visibility.Visible : Visibility.Collapsed;
        TranscriptStage.Visibility = panel && !string.IsNullOrEmpty(TranscriptStage.Text) ? Visibility.Visible : Visibility.Collapsed;
        LiveTranscript.Margin = new Thickness(0, panel ? 5 : 0, 0, 0);
        UpdateShellGeometry();
        RefreshTranscriptTail();
        if (IsVisible) Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Position);
    }

    private void UpdateShellGeometry()
    {
        var hasTranscript = !retainedNotice && TranscriptArea.Visibility == Visibility.Visible;
        switch (display)
        {
            case "Island":
                Width = hasTranscript ? 320 : 256;
                MinHeight = 42;
                Shell.Padding = new Thickness(8, 6, 8, 6);
                Shell.CornerRadius = new CornerRadius(hasTranscript ? 18 : 21);
                break;
            case "Wavebar":
                Width = hasTranscript ? 320 : 188;
                MinHeight = 36;
                Shell.Padding = new Thickness(7, 5, 7, 5);
                Shell.CornerRadius = new CornerRadius(18);
                break;
            case "Capsule":
                Width = hasTranscript ? 320 : 252;
                MinHeight = 60;
                Shell.Padding = new Thickness(9, 7, 9, 7);
                Shell.CornerRadius = new CornerRadius(18);
                break;
            default:
                Width = 320;
                MinHeight = 136;
                Shell.Padding = new Thickness(10);
                Shell.CornerRadius = new CornerRadius(18);
                break;
        }
    }

    public void UpdateTarget(string name)
    {
        var label = name.StartsWith("Active app: ", StringComparison.Ordinal) ? name["Active app: ".Length..] : name;
        quietIdentity = string.IsNullOrWhiteSpace(label) || label is "No focused text field" or "No active app" or "Unknown app" or "Captured app";
        PanelTarget.Text = quietIdentity ? "" : label;
        CapsuleTarget.Text = quietIdentity ? "" : label.StartsWith("Draft stays in Sona · ", StringComparison.Ordinal) ? "Draft stays in Sona" : label;
        PanelTarget.Visibility = CapsuleTarget.Visibility = quietIdentity ? Visibility.Collapsed : Visibility.Visible;
        PanelTarget.ToolTip = CapsuleTarget.ToolTip = PanelAppImage.ToolTip = CapsuleAppImage.ToolTip = IslandAppImage.ToolTip = WavebarAppImage.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(PanelAppImage, name);
        System.Windows.Automation.AutomationProperties.SetName(CapsuleAppImage, name);
        System.Windows.Automation.AutomationProperties.SetName(IslandAppImage, name);
        System.Windows.Automation.AutomationProperties.SetName(WavebarAppImage, name);
        RefreshIconPresence();
    }

    public void UpdateModel(string name)
    {
        ModelName.Text = string.IsNullOrWhiteSpace(name) ? "On-device dictation" : name;
        ModelName.ToolTip = ModelName.Text;
    }

    private nint PreventActivation(nint hwnd, int message, nint wparam, nint lparam, ref bool handled)
    {
        if (message == 0x21) { handled = true; return 3; }
        return 0;
    }

    public void ShowFor(nint target)
    {
        if (SuppressNativeDisplayForTests) return;
        targetScreen = System.Windows.Forms.Screen.FromHandle(target == 0 ? GetForegroundWindow() : target);
        Show();
        Position();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Position);
    }

    private void Position()
    {
        if (!IsVisible || targetScreen is null) return;
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0 || !GetWindowRect(hwnd, out var rect)) return;
        var area = targetScreen.WorkingArea;
        var x = area.Left + Math.Max(0, (area.Width - (rect.Right - rect.Left)) / 2);
        var y = Math.Max(area.Top, area.Bottom - (rect.Bottom - rect.Top) - 24);
        SetWindowPos(hwnd, (nint)(-1), x, y, 0, 0, 0x0011);
    }

    public void Update(string label, string hint, double seconds = 0, double level = 0, bool showRecordingHint = false)
    {
        if (retainedNotice) { retainedNotice = false; SetDisplay(display); }
        var wasListening = listening;
        listening = label == "Listening";
        var elapsed = TimeSpan.FromSeconds(double.IsFinite(seconds) ? Math.Clamp(seconds, 0, Sona.Core.RecordingLimits.MaximumSeconds) : 0).ToString(@"m\:ss");
        var changed = label != lastLabel || hint != lastHint;
        if (changed)
        {
            lastLabel = label; lastHint = hint;
            var displayLabel = listening ? "Recording" : label;
            PanelLabel.Text = CapsuleLabel.Text = IslandLabel.Text = WavebarLabel.Text = displayLabel;
            PanelRecordingDot.Visibility = CapsuleRecordingDot.Visibility = IslandRecordingDot.Visibility = WavebarRecordingDot.Visibility = listening ? Visibility.Visible : Visibility.Collapsed;
            if (!wasListening || !listening) { indicatorSeconds = 0; PanelRecordingDot.Opacity = CapsuleRecordingDot.Opacity = IslandRecordingDot.Opacity = WavebarRecordingDot.Opacity = 1; }
            var busy = label is "Preparing your draft" or "Transcribing" or "Polishing" or "Preparing" or "Checking model" or "Loading model";
            PanelBusy.Visibility = CapsuleBusy.Visibility = IslandBusy.Visibility = WavebarBusy.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            PanelBusy.IsIndeterminate = CapsuleBusy.IsIndeterminate = IslandBusy.IsIndeterminate = WavebarBusy.IsIndeterminate = busy && SystemParameters.ClientAreaAnimation;
            PanelBusy.Value = CapsuleBusy.Value = IslandBusy.Value = WavebarBusy.Value = 0;
            var busyBackground = busy && !SystemParameters.ClientAreaAnimation ? "Accent" : "Inset";
            PanelBusy.SetResourceReference(System.Windows.Controls.ProgressBar.BackgroundProperty, busyBackground);
            CapsuleBusy.SetResourceReference(System.Windows.Controls.ProgressBar.BackgroundProperty, busyBackground);
            IslandBusy.SetResourceReference(System.Windows.Controls.ProgressBar.BackgroundProperty, busyBackground);
            WavebarBusy.SetResourceReference(System.Windows.Controls.ProgressBar.BackgroundProperty, busyBackground);
            PanelWave.Visibility = CapsuleWave.Visibility = listening || !busy ? Visibility.Visible : Visibility.Hidden;
            IslandWave.Visibility = WavebarWave.Visibility = !listening && (busy || !string.IsNullOrEmpty(displayLabel)) ? Visibility.Collapsed : Visibility.Visible;
            IslandBusyPanel.Visibility = WavebarBusyPanel.Visibility = IslandWave.Visibility == Visibility.Collapsed ? Visibility.Visible : Visibility.Collapsed;
            PanelHint.Text = CapsuleHint.Text = IslandHint.Text = WavebarHint.Text = hint;
            var showCompactHint = !listening || showRecordingHint;
            var showNoticeHint = !listening && !busy || showRecordingHint;
            CapsuleHint.Visibility = !showCompactHint || string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;
            IslandHint.Visibility = !showNoticeHint || string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;
            WavebarHint.Visibility = !showNoticeHint || string.IsNullOrWhiteSpace(hint) ? Visibility.Collapsed : Visibility.Visible;
            Shell.ToolTip = string.IsNullOrWhiteSpace(hint) ? label : $"{label}. {hint}";
            PanelStop.Visibility = CapsuleStop.Visibility = IslandStop.Visibility = listening ? Visibility.Visible : Visibility.Hidden;
        }
        var time = listening ? elapsed : "";
        if (PanelTime.Text != time)
        {
            PanelTime.Text = CapsuleTime.Text = IslandTime.Text = time;
            System.Windows.Automation.AutomationProperties.SetName(Shell, listening ? $"Sona recording, {elapsed}. {hint}" : $"Sona {label}. {hint}");
        }
        else if (!listening || changed) System.Windows.Automation.AutomationProperties.SetName(Shell, listening ? $"Sona recording, {elapsed}. {hint}" : $"Sona {label}. {hint}");
        if (listening)
        {
            if (!wasListening) ResetWaveform();
            Array.Copy(samples, 1, samples, 0, SampleCount - 1);
            samples[^1] = MapLevel(level); hasSamples = true;
        }
        else ResetWaveform();
    }

    private bool offersRetry;
    public event Action? RetryRequested;
    public void UpdateRetryNotice(string title, string hint)
    {
        UpdateRetainedNotice(title, hint);
        DescribeReview("Try again", "Try to recognize the kept recording again");
        offersRetry = true;
    }
    private void DescribeReview(string tip, string name)
    {
        NoticeReview.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(NoticeReview, name);
    }

    public void UpdateRetainedNotice(string title, string hint)
    {
        offersRetry = false; DescribeReview("Open draft", "Open draft to review or copy");
        UpdateTranscript("", "");
        Update(title, hint);
        NoticeTitle.Text = title; NoticeHint.Text = hint;
        DescribeDismiss("Dismiss notice", "Dismiss draft notice");
        retainedNotice = true; SetDisplay(display);
    }

    public void UpdateWaitingNotice(string title, string hint)
    {
        UpdateRetainedNotice(title, hint);
        DescribeDismiss("Stop waiting", "Stop waiting and keep the draft in Sona");
    }
    private void DescribeDismiss(string tip, string name)
    {
        NoticeDismiss.ToolTip = tip;
        System.Windows.Automation.AutomationProperties.SetName(NoticeDismiss, name);
    }

    public event Action? NoticeDismissed;
    private void DismissNotice_Click(object sender, RoutedEventArgs e) { Hide(); NoticeDismissed?.Invoke(); }

    private void Animate(object? sender, EventArgs e)
    {
        var dt = Math.Clamp(frameClock.Elapsed.TotalSeconds, .001, .1);
        frameClock.Restart();
        AdvanceVisuals(dt);
    }

    // A decibel scale retains variation in ordinary speech instead of clipping
    // every RMS sample above .052. The recorder silence threshold stays flat.
    internal static double MapLevel(double rms) => !double.IsFinite(rms) || rms <= .002
        ? 0 : Math.Pow(Math.Clamp((20 * Math.Log10(rms) + 54) / 42, 0, 1), 1.15);

    internal void AdvanceVisuals(double seconds)
    {
        var dt = double.IsFinite(seconds) ? Math.Clamp(seconds, 0, .1) : 0;
        if (!listening || !hasSamples) return;
        indicatorSeconds += dt;
        var opacity = SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast
            ? .82 + .18 * Math.Cos(indicatorSeconds * Math.PI * 2 / 1.8) : 1;
        PanelRecordingDot.Opacity = CapsuleRecordingDot.Opacity = IslandRecordingDot.Opacity = WavebarRecordingDot.Opacity = opacity;
        for (var i = 0; i < SampleCount; i++)
        {
            var target = samples[i];
            var duration = target > displayed[i] ? .035 : .095;
            displayed[i] += (target - displayed[i]) * (1 - Math.Exp(-dt / duration));
            if (displayed[i] < .001) displayed[i] = 0;
            panelBars[i].Height = 3 + displayed[i] * 24;
        }
        UpdateBarRow(capsuleBars, 15, 3);
        UpdateBarRow(islandBars, 18, 3);
        UpdateBarRow(wavebarBars, 16, 3);
    }

    private void UpdateBarRow(Rectangle[] row, double amplitude, double floorHeight)
    {
        for (var i = 0; i < row.Length; i++)
        {
            var src = Math.Clamp(i * SampleCount / row.Length, 0, SampleCount - 1);
            row[i].Height = floorHeight + displayed[src] * amplitude;
        }
    }

    private void ResetWaveform()
    {
        Array.Clear(samples);
        Array.Clear(displayed);
        hasSamples = false;
        foreach (var bar in panelBars) bar.Height = 3;
        foreach (var bar in capsuleBars) bar.Height = 3;
        foreach (var bar in islandBars) bar.Height = 3;
        foreach (var bar in wavebarBars) bar.Height = 3;
    }

    public event Action? ReviewRequested;
    public void UpdateTranscript(string text, string stage)
    {
        transcriptText = text; TranscriptStage.Text = stage; TranscriptStage.ToolTip = stage;
        TranscriptStage.Visibility = display == "Panel" && !string.IsNullOrEmpty(stage) ? Visibility.Visible : Visibility.Collapsed;
        LiveTranscript.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        TranscriptArea.Visibility = !retainedNotice && !string.IsNullOrEmpty(stage) && (display == "Panel" || !string.IsNullOrEmpty(text)) ? Visibility.Visible : Visibility.Collapsed;
        UpdateCapsuleWidth(); RefreshTranscriptTail();
    }
    private void RefreshTranscriptTail()
    {
        var width = Math.Max(1, Width - Shell.Padding.Left - Shell.Padding.Right - Shell.Margin.Left - Shell.Margin.Right - TranscriptArea.Padding.Left - TranscriptArea.Padding.Right - 4);
        var typeface = new Typeface(LiveTranscript.FontFamily, LiveTranscript.FontStyle, LiveTranscript.FontWeight, LiveTranscript.FontStretch);
        LiveTranscript.Text = RecentTranscriptTail.Fit(transcriptText, width, typeface, LiveTranscript.FontSize, LiveTranscript.Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
    private bool UpdateCapsuleWidth()
    {
        var previous = Width;
        UpdateShellGeometry();
        return Width != previous;
    }
    public void SetReviewAction(bool visible)
    { TranscriptArea.Visibility = !retainedNotice && visible && (display == "Panel" || !string.IsNullOrEmpty(transcriptText)) ? Visibility.Visible : Visibility.Collapsed; UpdateCapsuleWidth(); }
    private void Review_Click(object sender, RoutedEventArgs e) { if (offersRetry && ReferenceEquals(sender, NoticeReview)) RetryRequested?.Invoke(); else ReviewRequested?.Invoke(); }
    private void Stop_Click(object sender, RoutedEventArgs e) => StopRequested?.Invoke();
    private void Cancel_Click(object sender, RoutedEventArgs e) => CancelRequested?.Invoke();
    [StructLayout(LayoutKind.Sequential)] private struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Rect rect);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
