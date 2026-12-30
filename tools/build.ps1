$ErrorActionPreference = 'Stop'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$taskRuntime = if ($env:SONA_RUNTIME) { $env:SONA_RUNTIME } else { 'E:\DevelopmentTools\local-dictation' }
$sdkDotnet = Join-Path $taskRuntime 'sdk\dotnet.exe'
if (Test-Path -LiteralPath $sdkDotnet) {
    if (-not $env:DOTNET_ROOT) { $env:DOTNET_ROOT = Join-Path $taskRuntime 'sdk' }
    if (-not $env:DOTNET_CLI_HOME) { $env:DOTNET_CLI_HOME = Join-Path $taskRuntime 'dotnet-home' }
    if (-not $env:NUGET_PACKAGES) { $env:NUGET_PACKAGES = Join-Path $taskRuntime 'nuget' }
    $dotnet = $sdkDotnet
} else {
    $dotnet = 'dotnet'
}
$taskRepo = Split-Path $PSScriptRoot -Parent
& $dotnet build "$taskRepo\src\Sona.SpeechWorker\Sona.SpeechWorker.csproj" -c Release --disable-build-servers -p:UseSharedCompilation=false -p:RestorePackagesWithLockFile=true
if ($LASTEXITCODE -ne 0) { throw 'Speech worker build failed' }
& $dotnet build "$taskRepo\src\Sona.App\Sona.App.csproj" -c Release --disable-build-servers -p:UseSharedCompilation=false -p:RestorePackagesWithLockFile=true
if ($LASTEXITCODE -ne 0) { throw 'App build failed' }
& $dotnet build "$taskRepo\src\Sona.Agent\Sona.Agent.csproj" -c Release --disable-build-servers -p:UseSharedCompilation=false -p:RestorePackagesWithLockFile=true
if ($LASTEXITCODE -ne 0) { throw 'Agent interface build failed' }
& $dotnet run --project "$taskRepo\tests\Sona.Tests" -c Release --disable-build-servers -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw 'Safety regressions failed' }
& $dotnet run --project "$taskRepo\tests\Sona.WindowsTests" -c Release --disable-build-servers -p:UseSharedCompilation=false
if ($LASTEXITCODE -ne 0) { throw 'Windows lifecycle regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --capture-policy-checks
if ($LASTEXITCODE -ne 0) { throw 'Capture policy regressions failed' }
$taskTempDirs = [System.Collections.Generic.List[string]]::new()
function New-TempEvidenceDir([string]$prefix) {
    $dir = Join-Path ([IO.Path]::GetTempPath()) ($prefix + [Guid]::NewGuid().ToString('N'))
    $taskTempDirs.Add($dir)
    return $dir
}
try {
$taskCaptureEvidence = New-TempEvidenceDir 'sona-capture-status-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --capture-status-fixture $taskCaptureEvidence
if ($LASTEXITCODE -ne 0) { throw 'Capture status regressions failed' }
foreach ($taskFixture in @('capture-readiness', 'retained-notice', 'overlay', 'layout-polish', 'history-filter', 'quit-preparation', 'discord-settings', 'shared-button', 'agent-settings-conflict', 'dictation-fix')) {
    $taskEvidence = New-TempEvidenceDir ('sona-' + $taskFixture + '-')
    $taskInfo = [Diagnostics.ProcessStartInfo]::new("$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe")
    $taskInfo.UseShellExecute = $false; $taskInfo.CreateNoWindow = $true
    $taskInfo.Arguments = '--' + $taskFixture + '-fixture "' + $taskEvidence + '"'
    $taskProcess = [Diagnostics.Process]::Start($taskInfo)
    if (!$taskProcess.WaitForExit(45000)) { $taskProcess.Kill(); throw ($taskFixture + ' fixture exceeded its bound') }
    if ($taskProcess.ExitCode -ne 0) { throw ($taskFixture + ' regressions failed') }
    $taskProcess.Dispose()
}
$taskHistoryEvidence = New-TempEvidenceDir 'sona-history-controls-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --history-controls-fixture $taskHistoryEvidence
if ($LASTEXITCODE -ne 0) { throw 'History control regressions failed' }
$taskHistoryOffEvidence = New-TempEvidenceDir 'sona-history-controls-off-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --history-controls-no-retention-fixture $taskHistoryOffEvidence
if ($LASTEXITCODE -ne 0) { throw 'History controls with retention off failed' }
$taskProtectionEvidence = New-TempEvidenceDir 'sona-protection-controls-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --protection-controls-fixture $taskProtectionEvidence
if ($LASTEXITCODE -ne 0) { throw 'Isolated protection switch regressions failed' }
$taskSpeedEvidence = New-TempEvidenceDir 'sona-responsiveness-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --responsiveness-fixture $taskSpeedEvidence
if ($LASTEXITCODE -ne 0) { throw 'Isolated responsiveness regressions failed' }
$taskEnterEvidence = New-TempEvidenceDir 'sona-enter-delivery-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --enter-delivery-fixture $taskEnterEvidence
if ($LASTEXITCODE -ne 0) { throw 'Isolated Enter delivery regressions failed' }
$taskReturnEvidence = New-TempEvidenceDir 'sona-insert-on-return-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --insert-on-return-fixture $taskReturnEvidence
if ($LASTEXITCODE -ne 0) { throw 'Waiting draft regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --return-reader-checks
if ($LASTEXITCODE -ne 0) { throw 'Waiting draft reader regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --completed-paste-fixture
if ($LASTEXITCODE -ne 0) { throw 'Completed-paste verification regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --insertion-fixture
if ($LASTEXITCODE -ne 0) { throw 'Direct typing regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --owned-clipboard-checks
if ($LASTEXITCODE -ne 0) { throw 'Clipboard ownership regressions failed' }
$taskPersonalEvidence = New-TempEvidenceDir 'sona-personalization-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --personalization-fixture $taskPersonalEvidence
if ($LASTEXITCODE -ne 0) { throw 'Per-app delivery regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --personalization-reopen $taskPersonalEvidence
if ($LASTEXITCODE -ne 0) { throw 'Saved draft reopen regressions failed' }
$taskPolishEvidence = New-TempEvidenceDir 'sona-professional-polish-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --professional-polish-fixture $taskPolishEvidence
if ($LASTEXITCODE -ne 0) { throw 'Professional polish fixture failed' }
$taskSetupEvidence = New-TempEvidenceDir 'sona-professional-setup-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --professional-polish-setup-fixture $taskSetupEvidence
if ($LASTEXITCODE -ne 0) { throw 'Setup guidance fixture failed' }
$taskLoadingEvidence = New-TempEvidenceDir 'sona-model-loading-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --model-loading-fixture $taskLoadingEvidence
if ($LASTEXITCODE -ne 0) { throw 'Model loading feedback regressions failed' }
$taskLiveEvidence = New-TempEvidenceDir 'sona-live-draft-'
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --live-draft-fixture $taskLiveEvidence
if ($LASTEXITCODE -ne 0) { throw 'Live preview completion regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --active-app-state-fixture
if ($LASTEXITCODE -ne 0) { throw 'Active app state regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --theme-material-fixture
if ($LASTEXITCODE -ne 0) { throw 'Theme material regressions failed' }
& "$taskRepo\tests\Sona.WindowsTests\bin\Release\net8.0-windows\Sona.WindowsTests.exe" --presentation-fixture
if ($LASTEXITCODE -ne 0) { throw 'Presentation regressions failed' }
$taskStagingEvidence = New-TempEvidenceDir 'sona-upgrade-rehearsal-'
& (Join-Path $taskRepo 'tools\install-staging-checks.ps1') -OutputRoot $taskStagingEvidence
if (!$?) { throw 'Installer staging regressions failed' }
} finally {
    foreach ($dir in $taskTempDirs) {
        if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force -ErrorAction SilentlyContinue }
    }
}
& (Join-Path $taskRepo 'tools\session-readiness-checks.ps1')
if (!$?) { throw 'Updater status regressions failed' }
& (Join-Path $taskRepo 'tools\session-history-transfer-checks.ps1')
if (!$?) { throw 'History transfer regressions failed' }
& (Join-Path $taskRepo 'tools\owned-startup-checks.ps1')
if (!$?) { throw 'Owned startup readiness regressions failed' }
& $dotnet list "$taskRepo\src\Sona.App\Sona.App.csproj" package --vulnerable --include-transitive
if ($LASTEXITCODE -ne 0) { throw 'Dependency audit command failed' }
