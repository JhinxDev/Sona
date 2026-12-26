namespace Sona.App.Windows;

// Only the initial intentional recording gesture may wait for a direct UIA field.
// No descendant guessing, destination rebasing or output retries happen here.
internal static class TargetCaptureReadiness
{
    /// <param name="untouched">Whether nothing was clicked or pressed since the start. Then a change of focus comes from the app itself.</param>
    internal static async Task<TargetCaptureResult> CaptureAsync(
        Func<TargetCaptureResult> capture, Func<bool> mayContinue,
        Func<CancellationToken, Task>? wait, CancellationToken cancellation, Func<bool>? untouched = null)
    {
        void CheckAdmission()
        {
            cancellation.ThrowIfCancellationRequested();
            if (!mayContinue()) throw new OperationCanceledException(cancellation);
        }
        CheckAdmission();
        var first = capture();
        CheckAdmission();
        // Chromium/Electron can expose its containing pane or read-only RootWebArea
        // while the editor wakes UIA or gains focus. Only this initial container
        // may settle inside the same proven window. Never rebase an existing editor.
        var rootDocWake = IsReadOnlyRootDocument(first);
        var settling = InitialContainerRace(first);
        // Chromium can report its focus while Sona looks for the first time. An editor
        // that was seen during that report counts once the same one is there again.
        var seen = untouched != null && InitialEditorRace(first) ? first : null;
        if (!EligibleContainer(first) && !settling && seen == null) return first;
        var scope = settling || seen != null ? first with { FocusEpochBefore = first.FocusEpochAfter } : first;
        var current = first; var container = first;
        for (var attempt = 2; attempt <= 4; attempt++)
        {
            CheckAdmission();
            if (wait == null) await Task.Delay(40, cancellation);
            else await wait(cancellation);
            CheckAdmission();
            var boxSeen = current.BoxSeen || seen != null;
            current = capture();
            CheckAdmission();
            // This also counts when the box is not accepted, for example after a click.
            current = current with { InitialStatus = first.Status, CaptureAttempts = attempt, BoxSeen = boxSeen || current.Target != null || InitialEditorRace(current) };
            // A click or key can open another chat in the same box, also without any change of focus.
            // So after one, no box that shows up now is the one where the dictation started.
            if ((seen != null || current.Target != null) && untouched?.Invoke() == false) return RejectChanged(current);
            if (seen != null && !SameEditor(seen, current)) return RejectChanged(current);
            if (!SameScope(scope, current))
            {
                // Nobody clicked or pressed a key, so the app itself moved its focus on the way to the editor.
                if (untouched?.Invoke() == true && SameWindowMetadata(scope, current))
                {
                    if (current.Target != null && current.Status == TargetCaptureStatus.Ready && current.Stable)
                        return CoherentTarget(current) ? current : RejectChanged(current);
                    if (InitialEditorRace(current)) seen = current;
                    if (seen != null || EligibleContainer(current) || InitialContainerRace(current))
                    {
                        container = current;
                        scope = current with { FocusEpochBefore = current.FocusEpochAfter };
                        continue;
                    }
                }
                if (rootDocWake && current.Target != null && current.Status == TargetCaptureStatus.Ready && SameWindowScope(scope, current))
                    return CoherentTarget(current) ? current : RejectChanged(current);
                if (SameSettlingContainer(scope, current, allowReadOnlyDocument: rootDocWake))
                {
                    scope = current with { FocusEpochBefore = current.FocusEpochAfter };
                    continue;
                }
                return RejectChanged(current);
            }
            if (current.Target != null && current.Status == TargetCaptureStatus.Ready)
                return CoherentTarget(current) ? current : RejectChanged(current);
            if (!EligibleContainer(current)) return current;
            if (current.ProviderProcessId != container.ProviderProcessId || current.RuntimeIdentityHash != container.RuntimeIdentityHash)
                return RejectChanged(current);
        }
        return current;
    }

    private static bool HasWindowAndProviderMetadata(TargetCaptureResult result) =>
        result.ForegroundWindow != 0 && result.WindowProcessId is > 0 && result.ProviderProcessId is > 0 &&
        result.FocusEpochBefore >= 0 && result.FieldInForegroundWindow == true && !string.IsNullOrEmpty(result.RuntimeIdentityHash);

    private static bool IsReadOnlyRootDocument(TargetCaptureResult result) =>
        result.Target == null && result.Status == TargetCaptureStatus.ReadOnlyField &&
        result.ControlTypeId == 50030 && result.ReadOnly == true && result.Stable &&
        result.FocusEpochBefore == result.FocusEpochAfter && HasWindowAndProviderMetadata(result);

    private static bool EligibleContainer(TargetCaptureResult result) =>
        IsReadOnlyRootDocument(result) ||
        result.Target == null && result.Status == TargetCaptureStatus.UnsupportedControl &&
        result.ControlTypeId is (50033 or 50032) && result.ReadOnly != true && result.Stable &&
        result.FocusEpochBefore == result.FocusEpochAfter && HasWindowAndProviderMetadata(result);

    private static bool InitialContainerRace(TargetCaptureResult result) =>
        result.Target == null && result.Status == TargetCaptureStatus.FocusChanged &&
        result.WindowStable && (result.ControlTypeId is (50033 or 50032) && result.ReadOnly != true || result.ControlTypeId == 50030) &&
        result.Password == false && result.Enabled == true &&
        result.FocusEpochAfter >= result.FocusEpochBefore && HasWindowAndProviderMetadata(result);

    private static bool InitialEditorRace(TargetCaptureResult result) =>
        result.Target == null && result.Status == TargetCaptureStatus.FocusChanged && result.WindowStable &&
        (result.ControlTypeId == 50004 && result.ReadOnly != true || result.ControlTypeId is (50003 or 50025 or 50026 or 50030) && result.ReadOnly == false) &&
        result.Password == false && result.Enabled == true &&
        result.FocusEpochAfter > result.FocusEpochBefore && HasWindowAndProviderMetadata(result);

    private static bool SameEditor(TargetCaptureResult seen, TargetCaptureResult current) =>
        current.ControlTypeId == seen.ControlTypeId && current.ProviderProcessId == seen.ProviderProcessId &&
        current.RuntimeIdentityHash == seen.RuntimeIdentityHash;

    private static bool SameScope(TargetCaptureResult first, TargetCaptureResult current) =>
        current.Stable && current.FieldInForegroundWindow == true &&
        current.ForegroundWindow == first.ForegroundWindow && current.WindowProcessId == first.WindowProcessId &&
        current.FocusEpochBefore == first.FocusEpochBefore && current.FocusEpochAfter == first.FocusEpochBefore;

    private static bool SameWindowMetadata(TargetCaptureResult scope, TargetCaptureResult current) =>
        current.WindowStable && current.FieldInForegroundWindow == true &&
        current.ForegroundWindow == scope.ForegroundWindow && current.WindowProcessId == scope.WindowProcessId &&
        current.FocusEpochBefore >= scope.FocusEpochBefore && current.FocusEpochAfter >= current.FocusEpochBefore;

    private static bool SameWindowScope(TargetCaptureResult scope, TargetCaptureResult current) =>
        current.Stable && SameWindowMetadata(scope, current);

    private static bool SameSettlingContainer(TargetCaptureResult scope, TargetCaptureResult current, bool allowReadOnlyDocument) =>
        SameWindowMetadata(scope, current) &&
        ((current.ControlTypeId is (50033 or 50032) && current.ReadOnly != true || current.ControlTypeId == 50030) &&
         current.Password == false && current.Enabled == true && current.Status == TargetCaptureStatus.FocusChanged ||
         allowReadOnlyDocument && IsReadOnlyRootDocument(current)) &&
        !string.IsNullOrEmpty(current.RuntimeIdentityHash);

    private static bool CoherentTarget(TargetCaptureResult result) => result.Target is { } target &&
        target.Window.ToInt64() == result.ForegroundWindow && target.OwnerProcessId == result.WindowProcessId &&
        target.ProcessId == result.ProviderProcessId && target.FocusEpoch == result.FocusEpochAfter &&
        result.RuntimeIdentityHash == TargetCaptureResult.HashRuntimeId(target.RuntimeId) && result.ReadOnly != true;

    private static TargetCaptureResult RejectChanged(TargetCaptureResult result) =>
        result with { Target = null, Status = TargetCaptureStatus.FocusChanged, Stable = false };
}
