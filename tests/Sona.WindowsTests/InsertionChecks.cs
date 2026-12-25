using Sona.App.Windows;

internal static class InsertionChecks
{
    public static async Task<int> RunAsync()
    {
        var passed = 0;
        void Check(bool condition, string label) { if (!condition) throw new Exception(label); passed++; }
        var target = new DraftTarget((nint)1, 10, [1, 2], 0);
        var current = target; var sends = 0;
        using var insertion = new Insertion(() => current, () => false, text => { sends++; return (uint)text.Length * 2; });
        insertion.ObserveFocusEvent((nint)2, (nint)1);
        Check(insertion.FocusEpoch == 0, "Background accessibility focus must not invalidate the foreground composer");
        insertion.ObserveFocusEvent((nint)1, (nint)1);
        Check(insertion.FocusEpoch == 1, "Foreground field focus change invalidates captured destination");
        insertion.ObserveFocusEvent(0, 0);
        Check(insertion.FocusEpoch == 2, "Unknown foreground focus remains fail closed");
        Check((await insertion.InsertAsync(target, "Bonjour Discord")).Inserted && sends == 1, "Same focused composer accepts one Unicode batch");
        current = target with { FocusEpoch = 1 };
        Check(!(await insertion.InsertAsync(target, "test")).Inserted && sends == 1, "Focus leave and return refuses input");
        current = target with { RuntimeId = [3] };
        Check(!(await insertion.InsertAsync(target, "test")).Inserted, "Different field in same window refuses input");
        Check(!(await insertion.InsertAsync(null, "test")).Inserted, "Hover without focused field never sends");
        Check(!(await insertion.InsertAsync(target, "test\nsubmit")).Inserted && sends == 1, "No line break submission or clipboard transport");
        var clicked = false; insertion.ClickedForTests = () => { var was = clicked; clicked = false; return (was, false); }; current = target;
        long now = Environment.TickCount64 + 60_000, keyAt = 0; insertion.CommandPressedAt = () => keyAt; insertion.ClockForTests = () => now;
        insertion.PasteTransportForTests = new EnterDeliveryFixture.FakeDelivery { OnDelay = milliseconds => now += milliseconds };
        async Task<long> PauseAsync() { var start = now; await insertion.InsertAsync(target, "test", samePage: () => true); return now - start; }
        Check(await PauseAsync() == 0 && sends == 2, "On the right page the text goes in at once");
        clicked = true;
        Check(await PauseAsync() == 500 && sends == 3, "A click gets half a second to take effect, then the text goes in");
        Check(!(await insertion.InsertAsync(target, "test", samePage: () => false)).Inserted && sends == 3 && insertion.LastRefusedBeforeInput, "Another page in the same field refuses input");
        Check(!(await insertion.InsertAsync(target, "test", samePage: () => clicked = true)).Inserted && sends == 3 && insertion.LastRefusedBeforeInput, "A click at the last moment refuses input");
        Check(!(await insertion.InsertAsync(target, "test", samePage: () => { keyAt = now; return true; })).Inserted && sends == 3 && insertion.LastRefusedBeforeInput && !insertion.LastPageChanged, "A key at the last moment refuses input");
        keyAt = now; now += 5_000;
        Check(!(await insertion.InsertAsync(target, "test", samePage: () => true, copiedAt: keyAt - 1)).Inserted && sends == 3 && insertion.LastRefusedBeforeInput, "A key after the draft was copied may have pasted it, so it is not typed as well");
        Check((await insertion.InsertAsync(target, "test", samePage: () => true, copiedAt: keyAt)).Inserted && sends-- == 4, "A key from before the copy does not matter");
        clicked = true;
        Check((await insertion.InsertAsync(target, "test")).Inserted && sends == 4 && clicked && !insertion.LastRefusedBeforeInput, "Without a known page nothing changes and no mouse button is read");
        passed += TargetCaptureChecks.Run();
        return passed;
    }
}
