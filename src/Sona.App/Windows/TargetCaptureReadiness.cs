namespace Sona.App.Windows;

// Only the initial intentional recording gesture may wait for a direct UIA field.
// No descendant guessing, destination rebasing or output retries happen here.
internal static class TargetCaptureReadiness
{
    internal static async Task<TargetCaptureResult> CaptureAsync(
        Func<TargetCaptureResult> capture, Func<bool> mayContinue,
        Func<CancellationToken, Task>? wait, CancellationToken cancellation)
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
        if (!EligibleContainer(first) && !settling) return first;
        var scope = settling ? first with { FocusEpochBefore = first.FocusEpochAfter } : first;
        var current = first;
        for (var attempt = 2; attempt <= 4; attempt++)
        {
            CheckAdmission();
            if (wait == null) await Task.Delay(40, cancellation);
            else await wait(cancellation);
            CheckAdmission();
            current = capture();
            CheckAdmission();
            current = current with { InitialStatus = first.Status, CaptureAttempts = attempt };
            if (!SameScope(scope, current))
            {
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
            if (current.ProviderProcessId != first.ProviderProcessId || current.RuntimeIdentityHash != first.RuntimeIdentityHash)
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
