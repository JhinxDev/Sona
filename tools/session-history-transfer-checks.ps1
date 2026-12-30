# Runs the real History transfer against a pretend Sona. No app, no window, made-up entries.
# The owner can dictate, close the window or quit in the moment when saving is on.
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'session-history-transfer.ps1')
$checks=[Collections.Generic.List[string]]::new()
$root=Join-Path ([IO.Path]::GetTempPath()) ('sona-history-transfer-'+[guid]::NewGuid().ToString('N'))
function Check([bool]$Result,[string]$Name){if(!$Result){throw ('History transfer regression: '+$Name)};$checks.Add($Name)}

# The pretend Sona. A dictation lasts for a few status reads and then adds an entry.
function Get-Process($Id,$ErrorAction){if($sona.Gone){if($ErrorAction -eq 'Stop'){throw 'Cannot find the process.'};return};return [pscustomobject]@{Id=$Id;Path='pretend';StartTime=[datetime]'2026-01-01'}}
function Resolve-SonaPhysicalFile([string]$Path){return $Path}
function WriteSona{
    [IO.File]::WriteAllText($sona.Preferences,(@{KeepHistory=$sona.Saving}|ConvertTo-Json))
    if($sona.Saving){[IO.File]::WriteAllText($sona.History,(ConvertTo-Json -InputObject @($sona.Rows|ForEach-Object{@{Draft=$_;Saved=$false}})))}
}
function Get-SonaTransferStatus([int]$ProcessId,[switch]$WaitForAvailability){
    if($sona.Gone){throw 'Cannot find the process.'}
    if($sona.Dictating -gt 0){
        if(--$sona.Dictating -eq 0){$sona.Rows+='dictated in between';if($sona.Saving){WriteSona}}
        throw 'Sona is busy or owns voice changes; preserve the session.'
    }
    return [pscustomobject]@{state='idle';unsavedSettings=$false;historyPaused=$false;preferencesLoad='Loaded'}
}
function Get-SonaTransferWindow([int]$ProcessId){if($sona.Hidden){throw 'Exact Sona transfer window is unavailable.'};return 'window'}
function Get-SonaTransferCount($Window){return @{Recent=$sona.Rows.Count;Saved=0}}
function Open-SonaWindowQuietly([int]$ProcessId){$sona.Hidden=$false}
function Set-SonaTransferRetention([int]$ProcessId,[bool]$Enabled){
    $null=Get-SonaTransferStatus $ProcessId
    $null=Get-SonaTransferWindow $ProcessId
    $sona.Saving=$Enabled;WriteSona
    if($Enabled -and ++$sona.TimesOn -eq $sona.At){
        switch($sona.Then){
            'dictates'{$sona.Dictating=2;$null=Get-SonaTransferStatus $ProcessId}
            'closes the window'{$sona.Hidden=$true}
            'quits'{$sona.Gone=$true;$null=Get-SonaTransferStatus $ProcessId}
        }
    }
}
function NewSona([int]$At=0,[string]$Then=''){
    $folder=Join-Path $root ([guid]::NewGuid().ToString('N'));New-Item -ItemType Directory -Path $folder|Out-Null
    $script:sona=@{Folder=$folder;Preferences=(Join-Path $folder 'preferences.json');History=(Join-Path $folder 'history.json');Recovery=(Join-Path $folder ('session-history-'+[guid]::NewGuid().ToString('N')+'.dpapi'));Rows=@('one','two','three');Saving=$false;Dictating=0;Hidden=$false;Gone=$false;TimesOn=0;At=$At;Then=$Then}
    WriteSona;$sona.Before=(Get-FileHash -LiteralPath $sona.Preferences).Hash
}
function Save{return Save-SonaSessionHistory 1 $sona.Folder $sona.Recovery}
function Fails([scriptblock]$Action,[string]$Like){try{$null=& $Action;return $false}catch{return $_.Exception.Message -like ('*'+$Like+'*')}}
function Clean{return !(Get-SonaTransferLeftover $sona.Folder) -and !(Test-Path -LiteralPath $sona.Recovery) -and (Get-FileHash -LiteralPath $sona.Preferences).Hash -eq $sona.Before}
try{
    # The numbers come from the text on the History page. All wordings of released versions count.
    $read={param($text,$range,$search)$count=Read-SonaTransferCountText $text $range $search;return "$($count.Recent)/$($count.Saved)"}
    Check ((& $read '1 recent record in All recent history. 1 saved draft stays separate.' '' '') -ceq '1/1') 'The numbers of version 0.9 are read'
    Check ((& $read '12 recent, 1 saved' 'All recent' '') -ceq '12/1' -and (& $read '0 recent' 'All recent' '') -ceq '0/0') 'The numbers of version 0.10 are read, with and without saved drafts'
    foreach($case in @('2 recent records in Today. 0 saved drafts stay separate.','All recent',''),@('2 recent records in All recent history matching your search. 0 saved drafts stay separate.','All recent','x'),@('2 recent','Today',''),@('2 recent','All recent','x'),@('2 recent','',''),@('','All recent','')){
        Check (Fails {& $read $case[0] $case[1] $case[2]} 'unfiltered') ('A part of the History is refused: '+($case -join ' | '))
    }

    NewSona
    $stage=Save;Confirm-SonaSessionHistory $stage
    Check (!$sona.Saving -and (Test-Path -LiteralPath $sona.History) -and (Test-Path -LiteralPath $sona.Recovery)) 'An undisturbed transfer has both copies ready and saving is off'
    Check ((Complete-SonaSessionHistory $stage 1).RecentPreserved -eq 3 -and (Clean)) 'The new version takes over and both copies are gone'

    NewSona 1 'dictates'
    Check ((Fails {Save} 'busy') -and $sona.Rows.Count -eq 4) 'A dictation while the first copy is written stops the transfer'
    Check (Clean) 'After that dictation saving is off again and nothing readable is left'

    NewSona 2 'dictates'
    $stage=Save
    Check (Fails {Confirm-SonaSessionHistory $stage} 'busy') 'A dictation during the second look stops the transfer'
    $null=Undo-SonaSessionHistory $stage
    Check ((Clean) -and $sona.Rows.Count -eq 4) 'The changed copy is recognized and removed as well'

    foreach($time in 1,2){
        NewSona $time 'closes the window'
        $stage=Save;Confirm-SonaSessionHistory $stage
        Check (!$sona.Saving -and $stage.Recent -eq 3) "A window closed while saving is on is opened again to turn it off ($time)"
    }

    NewSona 1 'quits'
    Check (Fails {Save} '') 'Sona closing while saving is on stops the transfer'
    $left=Get-SonaTransferLeftover $sona.Folder
    Check ($left -like '*saving is still ON*history.json is still on disk*') 'What is left behind is named instead of called preserved'

    NewSona
    $stage=Save;$sona.Dictating=2
    Check ((Complete-SonaSessionHistory $stage 1).RecentPreserved -eq 3 -and (Clean) -and $sona.Rows.Count -eq 4) 'A dictation in the new version only delays the end of the transfer'

    NewSona
    $stage=Save;$sona.Rows=@('one','two')
    Check ((Fails {Complete-SonaSessionHistory $stage 1} 'every History entry') -and (Test-Path -LiteralPath $sona.History) -and (Test-Path -LiteralPath $sona.Recovery)) 'Both copies stay when the new version misses an entry'

    NewSona
    $sona.Saving=$true;$sona.Dictating=1000
    Check (Fails {Stop-SonaTransferRetention 1 1 100} 'could not be turned off again') 'Waiting for the owner has an end, and it is reported'
}finally{if(Test-Path -LiteralPath $root){Remove-Item -LiteralPath $root -Recurse}}
@{Passed=$checks.Count;Checks=$checks;SyntheticOnly=$true;OwnerInstanceTouched=$false;MicrophoneOpened=$false;GlobalInputSent=$false}|ConvertTo-Json -Depth 4
