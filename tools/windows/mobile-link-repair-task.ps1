. (Join-Path $PSScriptRoot 'mobile-link-operation.ps1')
function Start-MobileLinkRepairTask {
  param([string]$Repo,[int]$BridgePort=8787,[switch]$ProbeOnly,[switch]$GuardianRepair,[string]$GuardianComponents='')
  # The worker takes the separate lifecycle gate; never wait for that gate here.
  $gate=Enter-MobileLinkOperationGate $Repo
  $claim=$null
  try {
    $name='CodexHarmonyExplicitDesktopRepair-'+(Get-MobileLinkOperationKey $Repo)
    $claim=New-MobileLinkOperation -Repo $Repo -Action Repair
    $runId=$claim.operation.operationId
    $resultPath=Join-Path $Repo ('logs\state\desktop-repair-results\'+$runId+'.json')
    if ($claim.joined) {
      return [pscustomobject]@{runId=$runId;taskName=$name;resultPath=$resultPath;joined=$true;action=$claim.operation.action}
    }
    $runner=Join-Path $Repo 'tools\windows\run-mobile-link-repair.ps1'
    $arguments=@('-BridgePort',"$BridgePort",'-RunId',$runId)
    if ($ProbeOnly) { $arguments+='-ProbeOnly' }
    if ($GuardianRepair) {
      $components=@($GuardianComponents -split ',' | Where-Object { $_ -in @('desktop','sessions','companion') } | Sort-Object -Unique)
      if (-not $components.Count) { throw 'Missing scoped desktop recovery components' }
      $arguments+=@('-GuardianRepair','-GuardianComponents',($components -join ','))
    }
    $logs=Join-Path $Repo 'logs\startup'
    New-Item -ItemType Directory -Force -Path $logs | Out-Null
    $child=Start-MobileLinkDetached -HostPath (Get-Command pwsh.exe -ErrorAction Stop).Source -ScriptPath $runner -Arguments $arguments -LogPath (Join-Path $logs ('repair-worker-'+$runId+'.log')) -WorkingDirectory $Repo
    $child.Dispose()
    return [pscustomobject]@{runId=$runId;taskName=$name;resultPath=$resultPath;joined=$false;action='Repair'}
  } catch {
    if ($claim -and -not $claim.joined) {
      Set-MobileLinkOperation -Repo $Repo -OperationId $claim.operation.operationId -Phase failed | Out-Null
      $completion=@{runId=$claim.operation.operationId;exitCode=1;completedAt=[datetime]::UtcNow.ToString('o');result=@{error='独立修复任务未能启动，请查看日志。';action='Repair'}}
      Write-MobileLinkAtomicJson $resultPath $completion -Depth 10
      Write-MobileLinkAtomicJson (Join-Path $Repo 'logs\state\desktop-repair-result.json') $completion -Depth 10
    }
    throw
  } finally { $gate.ReleaseMutex(); $gate.Dispose() }
}
