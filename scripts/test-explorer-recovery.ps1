[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$DataDirectory,
    [switch]$RestartExplorer
)
$ErrorActionPreference='Stop'
if(!$RestartExplorer){throw 'Pass -RestartExplorer explicitly; this test restarts the current session Windows shell.'}
$data=[IO.Path]::GetFullPath($DataDirectory)
$log=Join-Path $data 'runtime.log'
if(!(Test-Path -LiteralPath $log)){throw 'Start an isolated DeskPilot instance before this test.'}
$before=@(Select-String -LiteralPath $log -Pattern 'Explorer taskbar recreated').Count
$session=[Diagnostics.Process]::GetCurrentProcess().SessionId
$shells=@(Get-Process explorer -ErrorAction SilentlyContinue|Where-Object {$_.SessionId -eq $session})
if(!$shells.Count){throw 'No Explorer process found in this session.'}
$priorIds=@($shells.Id)
[pscustomobject]@{Stage='BeforeRestart';Explorer=$priorIds;At=(Get-Date).ToString('o')}|ConvertTo-Json -Compress
$shells|Stop-Process
$deadline=(Get-Date).AddSeconds(10)
do {Start-Sleep -Milliseconds 500;$current=@(Get-Process explorer -ErrorAction SilentlyContinue|Where-Object {$_.SessionId -eq $session})}while(!$current.Count -and (Get-Date) -lt $deadline)
if(!$current.Count){Start-Process -FilePath (Join-Path $env:WINDIR 'explorer.exe') -WindowStyle Hidden}
[pscustomobject]@{Stage='ShellRelaunchRequested';At=(Get-Date).ToString('o')}|ConvertTo-Json -Compress
$deadline=(Get-Date).AddSeconds(90)
do {Start-Sleep -Milliseconds 250;$after=@(Select-String -LiteralPath $log -Pattern 'Explorer taskbar recreated').Count}while($after -le $before -and (Get-Date) -lt $deadline)
if($after -le $before){throw 'DeskPilot did not record actual TaskbarCreated recovery.'}
$current=@(Get-Process explorer|Where-Object {$_.SessionId -eq $session})
if(@($current|Where-Object {$_.Id -notin $priorIds}).Count -eq 0){throw 'Explorer process identity did not change.'}
[pscustomobject]@{ExplorerBefore=$priorIds;ExplorerAfter=@($current.Id);RecoveryEventsBefore=$before;RecoveryEventsAfter=$after;At=(Get-Date).ToString('o')}|ConvertTo-Json
