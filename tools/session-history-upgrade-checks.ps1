param([Parameter(Mandatory)][string]$PackageDirectory,[string]$NextPackageDirectory=$PackageDirectory,[Parameter(Mandatory)][string]$OutputRoot,[switch]$ClosedToTray,[switch]$WithoutTransfer,[ValidateSet('None','AfterStage','HistoryChanged','QuitInFlight','DictationWhileSaving','DictationInNewVersion')][string]$FailurePoint='None')
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName System.Security
. (Join-Path $PSScriptRoot 'session-history-transfer.ps1')
if(-not ('SonaTestForeground' -as [type])){Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
// Windows reports every change of the program in front. Looking only at the end would miss
// a short one.
public static class SonaTestForeground
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Message { public IntPtr Window; public uint Id; public IntPtr First, Second; public uint Time; public int X, Y; public uint Extra; }
    private delegate void Change(IntPtr hook, uint what, IntPtr window, int item, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, Change change, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern int GetMessage(out Message message, IntPtr window, uint first, uint last);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    private static readonly HashSet<uint> Seen = new HashSet<uint>();
    private static readonly Change Remember = (hook, what, window, item, child, thread, time) =>
    {
        uint process; GetWindowThreadProcessId(window, out process);
        lock (Seen) { Seen.Add(process); }
    };
    public static bool Watch()
    {
        var watching = false;
        using (var ready = new ManualResetEvent(false))
        {
            new Thread(() =>
            {
                watching = SetWinEventHook(3, 3, IntPtr.Zero, Remember, 0, 0, 0) != IntPtr.Zero;
                ready.Set();
                Message message; while (GetMessage(out message, IntPtr.Zero, 0, 0) > 0) { }
            }) { IsBackground = true }.Start();
            ready.WaitOne();
        }
        return watching;
    }
    public static bool WasInFront(int process) { lock (Seen) { return Seen.Contains((uint)process); } }
}
'@}
if(Test-Path -LiteralPath $OutputRoot){throw 'Use a fresh isolated rehearsal root.'}
$OutputRoot=[IO.Path]::GetFullPath($OutputRoot)
if((Split-Path $OutputRoot -Leaf) -notmatch '^sona-upgrade-rehearsal-[a-f0-9]{32}$'){throw 'Use a guarded rehearsal root.'}
New-Item -ItemType Directory -Path $OutputRoot|Out-Null
Set-Content -LiteralPath (Join-Path $OutputRoot '.sona-rehearsal') -Value 'synthetic only'
$taskPriorData=$env:SONA_DATA;$env:SONA_DATA=Join-Path $OutputRoot 'profile'
$taskProfile=$env:SONA_DATA;New-Item -ItemType Directory -Path $taskProfile|Out-Null
$taskProduction=@(Get-Process -Name Sona -ErrorAction SilentlyContinue|Where-Object{$_.Path -and !$_.Path.StartsWith($OutputRoot+'\',[StringComparison]::OrdinalIgnoreCase)}|ForEach-Object{@{Id=$_.Id;Started=$_.StartTime.ToUniversalTime().Ticks}})
$taskChecks=[Collections.Generic.List[string]]::new()
function Check([bool]$Result,[string]$Name){if(!$Result){throw $Name};$taskChecks.Add($Name)}
function Scoped{ return @(Get-Process -Name Sona -ErrorAction SilentlyContinue|Where-Object{$_.Path -and $_.Path.StartsWith($OutputRoot+'\',[StringComparison]::OrdinalIgnoreCase)}) }
# No test may use the microphone. This stand-in for sona-agent reports a dictation for three
# seconds, as soon as History saving is on or at the first question, and then asks the real one.
function AddDictatingAgent([string]$Folder,[ValidateSet('WhileSaving','AtStart')][string]$When){
    $source=Join-Path $OutputRoot 'dictating-agent.cs';$program=Join-Path $OutputRoot 'dictating-agent.exe'
    if(!(Test-Path -LiteralPath $program)){
        Set-Content -LiteralPath $source -Value @'
using System; using System.Diagnostics; using System.IO;
static class DictatingAgent
{
    static int Main(string[] words)
    {
        var folder = AppDomain.CurrentDomain.BaseDirectory;
        var began = Path.Combine(folder, "dictation-began.txt");
        if (words.Length == 1 && words[0] == "status")
        {
            var saving = File.Exists(Path.Combine(Environment.GetEnvironmentVariable("SONA_DATA"), "history.json"));
            if (!File.Exists(began) && (saving || File.ReadAllText(Path.Combine(folder, "dictation.txt")).Trim() == "AtStart")) File.WriteAllText(began, "");
            if (File.Exists(began) && DateTime.UtcNow - File.GetLastWriteTimeUtc(began) < TimeSpan.FromSeconds(3))
            {
                Console.WriteLine("{\"ok\":true,\"data\":{\"state\":\"recording\"}}");
                return 0;
            }
        }
        using (var real = Process.Start(new ProcessStartInfo(Path.Combine(folder, "sona-agent-real.exe"), string.Join(" ", words)) { UseShellExecute = false })) { real.WaitForExit(); return real.ExitCode; }
    }
}
'@
        # Only Windows PowerShell can compile a program.
        & (Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe') -NoProfile -NonInteractive -Command "Add-Type -Path '$source' -OutputAssembly '$program' -OutputType ConsoleApplication"
        if(!(Test-Path -LiteralPath $program)){throw 'The dictating agent did not compile.'}
    }
    Rename-Item -LiteralPath (Join-Path $Folder 'sona-agent.exe') -NewName 'sona-agent-real.exe'
    Copy-Item -LiteralPath $program -Destination (Join-Path $Folder 'sona-agent.exe')
    Set-Content -LiteralPath (Join-Path $Folder 'dictation.txt') -Value $When
}
function ReadDraft($Window,[string]$Id){
    Use-SonaControl $Window 'DictationTab' Select
    if($Id -eq 'Original' -and !(Get-SonaTransferField $Window $Id)){
        Use-SonaControl $Window 'Original transcript' Expand -ByName
    }
    return (Get-SonaTransferField $Window $Id).GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
}
try{
    Check ([SonaTestForeground]::Watch()) 'Every change of the program in front is recorded'
    [void][Reflection.Assembly]::LoadFrom((Join-Path $PackageDirectory 'Sona.Core.dll'))
    $taskPrefs=[Sona.Core.Preferences]::new();$taskPrefs.Save((Join-Path $taskProfile 'preferences.json'))
    $taskPreferencesHash=(Get-FileHash -LiteralPath (Join-Path $taskProfile 'preferences.json')).Hash
    $taskRows=@(1..4|ForEach-Object{@{Id=[Guid]::NewGuid();CreatedAt=[DateTimeOffset]::UtcNow.AddMinutes(-$_);Original=('Synthetic original '+$_);Draft=('Synthetic draft '+$_);Inserted=$false;Saved=$false;Generated=$null}})
    $taskHistory=Join-Path $taskProfile 'history.json'
    [IO.File]::WriteAllText($taskHistory,($taskRows|ConvertTo-Json -Depth 4 -Compress))
    $taskHistoryHash=(Get-FileHash -LiteralPath $taskHistory).Hash
    $taskReceipt=Get-Content -LiteralPath (Join-Path $PackageDirectory 'package.json') -Raw|ConvertFrom-Json
    foreach($taskLabel in @('a','b')){
        $taskPackage=Join-Path $OutputRoot ('package-'+$taskLabel);New-Item -ItemType Directory -Path $taskPackage|Out-Null
        $taskFrom=if($taskLabel -eq 'a'){$PackageDirectory}else{$NextPackageDirectory}
        $taskFromReceipt=Get-Content -LiteralPath (Join-Path $taskFrom 'package.json') -Raw|ConvertFrom-Json
        Copy-Item -Path (Join-Path $taskFrom '*') -Destination $taskPackage -Recurse
        $taskFiles=$taskFromReceipt.Files
        if($taskLabel -eq 'b' -and $FailurePoint -eq 'DictationInNewVersion'){
            AddDictatingAgent $taskPackage AtStart
            $taskFiles=@($taskFiles|Where-Object Path -ne 'sona-agent.exe')+@('sona-agent.exe','sona-agent-real.exe','dictation.txt'|ForEach-Object{@{Path=$_;SHA256=(Get-FileHash -LiteralPath (Join-Path $taskPackage $_)).Hash.ToLowerInvariant()}})
        }
        @{Version=$taskFromReceipt.Version;SourceHead=($taskLabel*40);Files=$taskFiles;SyntheticReceipt=$true}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $taskPackage 'package.json')
    }
    & (Join-Path $PSScriptRoot 'install.ps1') -PackageDirectory (Join-Path $OutputRoot 'package-a') -RehearsalRoot $OutputRoot|Out-Null
    $taskOldPath=Join-Path $OutputRoot ('Programs\Sona\'+$taskReceipt.Version+'-aaaaaaaa\Sona.exe')
    $taskInfo=[Diagnostics.ProcessStartInfo]::new($taskOldPath);$taskInfo.UseShellExecute=$false;$taskInfo.ArgumentList.Add('--test-ui');$taskInfo.ArgumentList.Add('--test-transfer');if($ClosedToTray){$taskInfo.ArgumentList.Add('--start-hidden')};$taskInfo.Environment['SONA_DATA']=$taskProfile;$taskInfo.Environment['MURMUR_DATA']=$taskProfile
    $taskInfo.Environment['SONA_DRAFT_TRANSFER']=(@{Draft='Synthetic working draft';Original='Synthetic working original'}|ConvertTo-Json -Compress)
    $taskOld=[Diagnostics.Process]::Start($taskInfo)
    for($taskAttempt=0;$taskAttempt -lt 100;$taskAttempt++){if([SonaWindowResolver]::FindMainWindow($taskOld.Id,[bool]$ClosedToTray) -ne [IntPtr]::Zero){break};Start-Sleep -Milliseconds 100}
    if($ClosedToTray){Start-Sleep -Milliseconds 1500;Check ((Get-SonaMainWindowHandle $taskOld.Id) -eq [IntPtr]::Zero) 'Synthetic app starts closed to the tray'}
    $taskQuiet=Open-SonaWindowQuietly $taskOld.Id
    $taskWindow=Get-SonaTransferWindow $taskOld.Id
    if(!$ClosedToTray){Check ($taskWindow.Current.BoundingRectangle.Right -lt 0) 'Isolated test window stays offscreen without activation'}
    Check ((Get-SonaTransferCount $taskWindow).Recent -eq 4) 'Synthetic session starts with four complete History records'
    Set-SonaTransferRetention $taskOld.Id $true
    Use-SonaControl $taskWindow 'SettingsTab' Select
    Use-SonaControl $taskWindow 'SettingsPrivacyNav' Select
    Use-SonaControl $taskWindow 'KeepHistory' Toggle
    for($taskAttempt=0;$taskAttempt -lt 40;$taskAttempt++){if((Get-SonaTransferStatus $taskOld.Id).unsavedSettings){break};Start-Sleep -Milliseconds 50}
    Check ((Get-SonaTransferStatus $taskOld.Id).unsavedSettings -and (Get-Content -LiteralPath (Join-Path $taskProfile 'preferences.json') -Raw|ConvertFrom-Json).KeepHistory) 'Fixture reproduces pending Off while History storage is still saved On'
    Set-SonaTransferRetention $taskOld.Id $false
    Check (!(Get-SonaTransferStatus $taskOld.Id).unsavedSettings -and !(Get-Content -LiteralPath (Join-Path $taskProfile 'preferences.json') -Raw|ConvertFrom-Json).KeepHistory) 'Transfer settles a matching pending checkbox instead of assuming it is saved'
    Use-SonaControl $taskWindow 'KeepHistory' Toggle
    for($taskAttempt=0;$taskAttempt -lt 40;$taskAttempt++){if((Get-SonaTransferStatus $taskOld.Id).unsavedSettings){break};Start-Sleep -Milliseconds 50}
    Check ((Get-SonaTransferStatus $taskOld.Id).unsavedSettings -and !(Get-Content -LiteralPath (Join-Path $taskProfile 'preferences.json') -Raw|ConvertFrom-Json).KeepHistory) 'Fixture reproduces pending On while History storage is still saved Off'
    Set-SonaTransferRetention $taskOld.Id $false
    Check (!(Get-SonaTransferStatus $taskOld.Id).unsavedSettings -and !(Get-Content -LiteralPath (Join-Path $taskProfile 'preferences.json') -Raw|ConvertFrom-Json).KeepHistory) 'Transfer accepts an inverse pending edit restored to its saved value without a save'
    Remove-Item -LiteralPath $taskHistory
    Check (!(Test-Path -LiteralPath $taskHistory)) 'All four records now exist only in the isolated app session'
    Use-SonaControl $taskWindow 'DictationTab' Select
    Check (!(Get-SonaTransferField $taskWindow 'RecordButton').Current.IsEnabled) 'Synthetic app has microphone capture disabled'
    Check (![SonaTestForeground]::WasInFront($taskOld.Id)) 'Reading and saving in the old version never brings it to the front'
    Restore-SonaWindow $taskQuiet
    Check ([SonaQuietWindow]::MayActivate($taskQuiet.Handle)) 'Afterwards the window can come to the front again'
    if($ClosedToTray){Check ((Get-SonaMainWindowHandle $taskOld.Id) -eq [IntPtr]::Zero) 'Synthetic app is back in the tray afterwards'}
    if($WithoutTransfer){
        $taskRejected=$false;try{& (Join-Path $PSScriptRoot 'upgrade.ps1') -PackageDirectory (Join-Path $OutputRoot 'package-b') -ProcessId $taskOld.Id -RehearsalRoot $OutputRoot|Out-Null}catch{$taskRejected=$true}
        $taskOld.Refresh()
        Check ($taskRejected -and !$taskOld.HasExited) 'Unqualified upgrade refuses to discard session-only History before Quit'
        if($ClosedToTray){Check ((Get-SonaMainWindowHandle $taskOld.Id) -eq [IntPtr]::Zero) 'Refused upgrade leaves the app closed to the tray'}
        Check ([SonaQuietWindow]::MayActivate($taskQuiet.Handle)) 'Refused upgrade leaves a window that can come to the front'
    }elseif($FailurePoint -eq 'DictationWhileSaving'){
        # Depending on the moment, the upgrade stops or waits and goes on. Both have to end clean.
        AddDictatingAgent (Split-Path $taskOldPath) WhileSaving;$taskMessage=''
        try{& (Join-Path $PSScriptRoot 'upgrade.ps1') -PackageDirectory (Join-Path $OutputRoot 'package-b') -ProcessId $taskOld.Id -RehearsalRoot $OutputRoot -PreserveSessionHistory|Out-Null}catch{$taskMessage=$_.Exception.Message}
        Check (Test-Path -LiteralPath (Join-Path (Split-Path $taskOldPath) 'dictation-began.txt')) 'The pretend dictation begins while History saving is on'
        Check (!$taskMessage -or $taskMessage -like '*retention choice are preserved*Cause: Sona is busy*') 'The upgrade goes on afterwards, or stops and names the cause'
        $taskRunning=@(Scoped);Check ($taskRunning.Count -eq 1) 'Exactly one version runs'
        Check (!(Test-Path -LiteralPath $taskHistory) -and (Get-FileHash -LiteralPath (Join-Path $taskProfile 'preferences.json')).Hash -eq $taskPreferencesHash) 'History saving is off again and nothing readable is left'
        Check (@(Get-ChildItem -LiteralPath (Join-Path $OutputRoot 'recovery') -Filter 'session-history-*.dpapi').Count -eq 0) 'The encrypted History copy is gone as well'
        Check (![SonaTestForeground]::WasInFront($taskRunning[0].Id)) 'The app never comes to the front'
        [void](Open-SonaWindowQuietly $taskRunning[0].Id)
        Check ((Get-SonaTransferCount (Get-SonaTransferWindow $taskRunning[0].Id)).Recent -eq 4) 'Every session entry is still there'
    }elseif($FailurePoint -notin 'None','DictationInNewVersion'){
        $taskTransferHelper=Join-Path $PSScriptRoot 'session-history-transfer.ps1'
        $taskHook={param($FixtureProcessId,$FixtureProfile)
            . $taskTransferHelper
            [IO.File]::WriteAllText((Join-Path $OutputRoot 'hook-ran.txt'),'Stage existed before injected failure.')
            if($FailurePoint -eq 'AfterStage'){throw 'Synthetic post-stage pre-Quit failure'}
            $fixturePath=Join-Path $FixtureProfile 'history.json'
            $fixtureBytes=[IO.File]::ReadAllBytes($fixturePath)
            $fixtureRows=@([Text.Encoding]::UTF8.GetString($fixtureBytes)|ConvertFrom-Json)
            $fixtureRows+=@{Id=[Guid]::NewGuid();CreatedAt=[DateTimeOffset]::UtcNow;Original='Synthetic later original';Draft='Synthetic later draft';Inserted=$false;Saved=$false;Generated=$null}
            [IO.File]::WriteAllText($fixturePath,($fixtureRows|ConvertTo-Json -Depth 4 -Compress))
            Set-SonaTransferRetention $FixtureProcessId $true
            Set-SonaTransferRetention $FixtureProcessId $false
            [IO.File]::WriteAllBytes($fixturePath,$fixtureBytes)
            [Array]::Clear($fixtureBytes,0,$fixtureBytes.Length)
        }.GetNewClosure()
        $taskRejected=$false
        $taskFaultArgs=@{BeforeSessionQuitForTests=$taskHook}
        if($FailurePoint -eq 'QuitInFlight'){
            $taskFaultArgs=@{QuitInvokeForTests={ [IO.File]::WriteAllText((Join-Path $OutputRoot 'hook-ran.txt'),'Quit delivery is uncertain.');throw 'Synthetic ambiguous Quit invocation' }.GetNewClosure()}
        }
        try{& (Join-Path $PSScriptRoot 'upgrade.ps1') -PackageDirectory (Join-Path $OutputRoot 'package-b') -ProcessId $taskOld.Id -RehearsalRoot $OutputRoot -PreserveSessionHistory @taskFaultArgs|Out-Null}catch{$taskRejected=$true;($_|Out-String)+$_.ScriptStackTrace|Set-Content -LiteralPath (Join-Path $OutputRoot 'injected-failure.txt')}
        $taskOld.Refresh()
        Check (Test-Path -LiteralPath (Join-Path $OutputRoot 'hook-ran.txt')) 'The intended fault occurs only after successful session staging'
        Check ($taskRejected -and !$taskOld.HasExited) 'Injected failure preserves the original synthetic session'
        if($ClosedToTray){Check (((Get-SonaMainWindowHandle $taskOld.Id) -eq [IntPtr]::Zero) -eq ($FailurePoint -ne 'QuitInFlight')) 'Failure before Quit leaves the app in the tray, an uncertain Quit leaves it in the taskbar'}
        Check (![SonaTestForeground]::WasInFront($taskOld.Id)) 'Aborted upgrade never brings the app to the front'
        Check ([SonaQuietWindow]::MayActivate($taskQuiet.Handle)) 'Aborted upgrade leaves a window that can come to the front'
        if($FailurePoint -eq 'QuitInFlight'){
            $guards=@(Get-ChildItem -LiteralPath (Join-Path $OutputRoot 'recovery') -Filter 'session-history-*.dpapi')
            Check ((Test-Path -LiteralPath $taskHistory) -and $guards.Count -eq 1) 'Uncertain Quit retains both session recovery copies even while old process remains alive'
            $taskStage=[pscustomobject]@{ProcessId=$taskOld.Id;ProcessPath=$taskOld.Path;ProcessStarted=$taskOld.StartTime.ToUniversalTime().Ticks;Profile=$taskProfile;HistoryPath=$taskHistory;HistorySHA256=(Get-FileHash -LiteralPath $taskHistory).Hash;RecoveryPath=$guards[0].FullName;RecoverySHA256=$guards[0].Hash}
            $taskStage.RecoverySHA256=(Get-FileHash -LiteralPath $guards[0].FullName).Hash
            # This fixture knows its substituted Invoke never requested Quit.
            Undo-SonaSessionHistory $taskStage|Out-Null
        }
        Check (!(Test-Path -LiteralPath $taskHistory)) 'Aborted transfer removes its owned plaintext staging file'
        Check ((Get-FileHash -LiteralPath (Join-Path $taskProfile 'preferences.json')).Hash -eq $taskPreferencesHash) 'Aborted transfer restores byte-identical preferences with History storage Off'
        $taskExpectedCount=if($FailurePoint -eq 'HistoryChanged'){5}else{4}
        [void](Open-SonaWindowQuietly $taskOld.Id)
        Check ((Get-SonaTransferCount (Get-SonaTransferWindow $taskOld.Id)).Recent -eq $taskExpectedCount) 'Every original or newly added session entry survives an aborted transfer'
        Check (@(Get-ChildItem -LiteralPath (Join-Path $OutputRoot 'recovery') -Filter 'session-history-*.dpapi').Count -eq 0) 'Aborted transfer removes only its finite completed session guard'
    }else{
        $taskMessage=''
        try{& (Join-Path $PSScriptRoot 'upgrade.ps1') -PackageDirectory (Join-Path $OutputRoot 'package-b') -ProcessId $taskOld.Id -RehearsalRoot $OutputRoot -PreserveSessionHistory|Out-Null}
        catch{if($FailurePoint -eq 'None'){throw};$taskMessage=$_.Exception.Message}
        $taskNew=@(Scoped);Check ($taskNew.Count -eq 1 -and $taskNew[0].Path -ne $taskOldPath) 'Canonical guarded upgrade launches the isolated new version'
        if($FailurePoint -eq 'None'){Check (((Get-SonaMainWindowHandle $taskNew[0].Id) -eq [IntPtr]::Zero) -eq [bool]$ClosedToTray) 'New version is in the tray if the old one was, otherwise in the taskbar'}
        else{Check ($taskMessage -like 'Update did not qualify*Cause: Sona is recording*' -and $taskMessage -notlike '*history.json*') 'A dictation in the new version stops the checks and leaves no readable History'}
        Check (![SonaTestForeground]::WasInFront($taskOld.Id) -and ![SonaTestForeground]::WasInFront($taskNew[0].Id)) 'Neither version ever comes to the front'
        Check ([SonaQuietWindow]::MayActivate([SonaWindowResolver]::FindMainWindow($taskNew[0].Id,$true))) 'The new window can come to the front'
        [void](Open-SonaWindowQuietly $taskNew[0].Id)
        $taskWindow=Get-SonaTransferWindow $taskNew[0].Id
        Check ($taskWindow.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Current.WindowVisualState -eq 'Minimized') 'Protected desktop launcher honors minimized nonactivating startup'
        Check ((ReadDraft $taskWindow 'Draft') -ceq 'Synthetic working draft' -and (ReadDraft $taskWindow 'Original') -ceq 'Synthetic working original') 'Working draft and original survive with session History'
        $taskCount=Get-SonaTransferCount $taskWindow
        Check ($taskCount.Recent -eq 4 -and $taskCount.Saved -eq 0) 'All four recent entries remain recent after restart and cleanup'
        Check (!(Test-Path -LiteralPath $taskHistory)) 'Temporary History storage is removed after live session verification'
        Check ((Get-FileHash -LiteralPath (Join-Path $taskProfile 'preferences.json')).Hash -eq $taskPreferencesHash) 'History storage stays Off with byte-identical original preferences'
        if($FailurePoint -eq 'None'){Check (@(Get-ChildItem -LiteralPath (Join-Path $OutputRoot 'recovery') -Filter '*.dpapi').Count -eq 0) 'Successful transfer removes only its completed encrypted recovery files'}
        else{Check ((@(Get-ChildItem -LiteralPath (Join-Path $OutputRoot 'recovery') -Filter '*.dpapi')|ForEach-Object{$_.Name -replace '-[a-f0-9]{32}.*'}) -join ',' -eq 'upgrade') 'Only the encrypted copy of the draft is kept'}
        $taskState=Get-SonaTransferStatus $taskNew[0].Id
        Check (!$taskState.unsavedSettings -and !$taskState.microphoneControl) 'Completed synthetic update has no pending preference or microphone operation'
        $taskGuard=Join-Path (Join-Path $OutputRoot 'recovery') ('session-history-'+[Guid]::NewGuid().ToString('N')+'.dpapi')
        [IO.File]::WriteAllText($taskHistory,'[]')
        $taskRejected=$false;try{Save-SonaSessionHistory $taskNew[0].Id $taskProfile $taskGuard|Out-Null}catch{$taskRejected=$true}
        Check ($taskRejected -and [IO.File]::ReadAllText($taskHistory) -ceq '[]') 'Transfer refuses to replace or delete preexisting retained History'
        Remove-Item -LiteralPath $taskHistory
    }
    foreach($taskProcess in $taskProduction){$taskStill=Get-Process -Id $taskProcess.Id -ErrorAction Stop;Check ($taskStill.StartTime.ToUniversalTime().Ticks -eq $taskProcess.Started) 'Production Sona process lifetime remains unchanged'}
    [pscustomobject]@{Passed=$taskChecks.Count;Checks=$taskChecks;ClosedToTray=[bool]$ClosedToTray;WithoutTransfer=[bool]$WithoutTransfer;FailurePoint=$FailurePoint;SyntheticOnly=$true;MicrophoneOpened=$false;GlobalInputSent=$false;DiscordTouched=$false;OwnerInstanceStopped=$false}|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $OutputRoot 'session-upgrade-proof.json')
}catch{($_|Out-String)+$_.ScriptStackTrace|Set-Content -LiteralPath (Join-Path $OutputRoot 'failure.txt');throw}finally{
    foreach($taskProcess in @(Scoped)){
        [void](Open-SonaWindowQuietly $taskProcess.Id)
        $taskWindow=Get-SonaTransferWindow $taskProcess.Id
        Use-SonaControl $taskWindow 'SettingsTab' Select
        Use-SonaControl $taskWindow 'SettingsAboutNav' Select
        $taskQuit=$taskWindow.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,'Quit Sona'),[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)))
        if($taskQuit.Count -eq 1){Use-SonaControl $taskWindow 'Quit Sona' Invoke -ByName;[void]$taskProcess.WaitForExit(10000)}
    }
    $env:SONA_DATA=$taskPriorData
}
