$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ('link-worker-'+[guid]::NewGuid().ToString('N'))
$dir=New-Item -ItemType Directory -Path "$root\tools\windows" -Force
try {
  foreach($file in 'mobile-link-lifecycle.ps1','mobile-link-operation.ps1','mobile-link-repair-task.ps1','run-mobile-link-repair.ps1'){
    Copy-Item -LiteralPath "$PSScriptRoot\..\tools\windows\$file" -Destination $dir
  }
  @"
param([string]`$Action,[int]`$BridgePort,[switch]`$RestartDesktop,[switch]`$ScheduledRepairWorker,[string]`$OperationId,[switch]`$GuardianRepair,[string]`$GuardianStage,[string]`$GuardianComponents)
. (Join-Path `$PSScriptRoot 'mobile-link-operation.ps1')
if(-not (Set-MobileLinkOperation -Repo (Split-Path (Split-Path `$PSScriptRoot)) -OperationId `$OperationId -Phase ready)){exit 1}
`$PSBoundParameters | ConvertTo-Json -Compress
"@ | Set-Content "$dir\mobile-link-control.ps1"
  . "$dir\mobile-link-lifecycle.ps1"
  . "$dir\mobile-link-repair-task.ps1"
  $receipt=Start-MobileLinkRepairTask -Repo $root -GuardianRepair -GuardianComponents desktop
  $until=[datetime]::UtcNow.AddSeconds(30)
  while(!(Test-Path $receipt.resultPath) -and [datetime]::UtcNow -lt $until){Start-Sleep -Milliseconds 150}
  $result=Get-Content $receipt.resultPath -Raw|ConvertFrom-Json
  if($result.exitCode -ne 0 -or $result.result.OperationId -ne $receipt.runId -or $result.result.GuardianComponents -ne 'desktop' -or $result.result.GuardianStage -ne 'restart_desktop'){throw 'Worker receipt mismatch'}
  if((Get-MobileLinkOperation $root).phase -ne 'ready'){throw 'Operation was not completed'}
  'PASS detached worker delivery to isolated controller'
} finally {
  if((Split-Path $root -Leaf) -match '^link-worker-[0-9a-f]{32}$'){Remove-Item -LiteralPath $root -Recurse -Force}
}
