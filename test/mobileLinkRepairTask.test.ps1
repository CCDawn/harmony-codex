$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$sourceRepo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$root=Join-Path ([IO.Path]::GetTempPath()) ('mobile-link-repair-task-test-'+[guid]::NewGuid().ToString('N'))
$checks=0
function Assert([bool]$Condition,[string]$Message){if(-not $Condition){throw $Message};$script:checks++}
function Import-Function([string]$Path,[string]$Name){
  $ast=[Management.Automation.Language.Parser]::ParseFile($Path,[ref]$null,[ref]$null)
  $fn=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $Name},$true)
  if(-not $fn){throw ('Missing function '+$Name)}
  & ([scriptblock]::Create($fn.Extent.Text.Replace("function $Name", "function script:$Name")))
}
try {
  New-Item -ItemType Directory -Force -Path (Join-Path $root 'tools\windows')|Out-Null
  Import-Function (Join-Path $sourceRepo 'tools\windows\mobile-link-repair-task.ps1') 'Start-MobileLinkRepairTask'
  $script:joined=$false;$script:nextRunId=('a'*32);$script:launches=@();$script:launchThrows=$false
  $script:phases=@();$script:writes=@()
  function Enter-MobileLinkOperationGate{param($Repo) $gate=[Threading.Mutex]::new($false);[void]$gate.WaitOne();$gate}
  function Get-MobileLinkOperationKey{param($Repo) 'mock-checkout'}
  function New-MobileLinkOperation{param($Repo,$Action,$TimeoutSeconds) [pscustomobject]@{joined=$script:joined;operation=[pscustomobject]@{operationId=$script:nextRunId;action=$Action}}}
  function Set-MobileLinkOperation{param($Repo,$OperationId,$Phase) $script:phases+=$Phase;$true}
  function Write-MobileLinkAtomicJson{param($Path,$Value,[int]$Depth=6) $script:writes+=$Path}
  function Start-MobileLinkDetached{
    param($HostPath,$ScriptPath,$Arguments,$LogPath,$WorkingDirectory)
    if($script:launchThrows){throw 'fixture launch failed'}
    $script:launches+=@([pscustomobject]@{hostPath=$HostPath;scriptPath=$ScriptPath;arguments=$Arguments;logPath=$LogPath;workingDirectory=$WorkingDirectory})
    [IO.MemoryStream]::new()
  }
  $receipt=Start-MobileLinkRepairTask -Repo $root -BridgePort 9123
  Assert (-not $receipt.joined -and $receipt.action -eq 'Repair' -and $script:launches.Count -eq 1) 'Manual repair must launch one detached worker and retain the operation contract'
  $launch=$script:launches[0];$argsText=$launch.arguments -join ' '
  Assert ((Split-Path $launch.scriptPath -Leaf) -eq 'run-mobile-link-repair.ps1') 'Detached repair must use the repair runner'
  Assert ($argsText -eq ('-BridgePort 9123 -RunId '+('a'*32))) 'Manual repair must pass the supported runner arguments'
  Assert ($launch.logPath -eq (Join-Path $root ('logs\startup\repair-worker-'+('a'*32)+'.log'))) 'Repair log must be scoped to the checkout and run id'
  Assert ($launch.workingDirectory -eq $root -and (Test-Path -LiteralPath (Join-Path $root 'logs\startup'))) 'Detached repair must use the checkout as its working directory'
  $script:nextRunId=('b'*32)
  $null=Start-MobileLinkRepairTask -Repo $root -BridgePort 9124 -ProbeOnly
  Assert (($script:launches[1].arguments -join ' ') -match ' -ProbeOnly$') 'ProbeOnly must reach the detached runner'
  $script:nextRunId=('c'*32)
  $null=Start-MobileLinkRepairTask -Repo $root -GuardianRepair -GuardianComponents 'desktop,public,desktop'
  $scopedArgs=$script:launches[2].arguments -join ' '
  Assert ($scopedArgs -match ' -GuardianRepair -GuardianComponents desktop$' -and $scopedArgs -notmatch 'public') 'Scoped repair must send only allowed desktop components'
  $before=$script:launches.Count;$script:joined=$true;$script:nextRunId=('d'*32)
  $joinedReceipt=Start-MobileLinkRepairTask -Repo $root
  Assert ($joinedReceipt.joined -and $script:launches.Count -eq $before) 'A live operation claim must suppress duplicate repair workers'
  $script:joined=$false;$script:nextRunId=('e'*32);$script:launchThrows=$true;$threw=$false
  try { $null=Start-MobileLinkRepairTask -Repo $root } catch { $threw=$true }
  Assert ($threw -and 'failed' -in $script:phases -and @($script:writes|Where-Object { $_ -like ('*desktop-repair-results\'+('e'*32)+'.json') }).Count -eq 1) 'Launch failure must retain the failed-operation and result contract'
  foreach($file in @('mobile-link-guardian.ps1','mobile-link-repair-task.ps1')){
    $source=Get-Content -Raw (Join-Path $sourceRepo ('tools\windows\'+$file))
    Assert ($source -match 'Start-MobileLinkDetached' -and $source -notmatch '(?i)\b(?:Get|New|Register|Start|Stop|Disable|Enable|Export)-ScheduledTask\b') ($file+' must use detached processes without scheduled-task APIs')
  }
  Write-Output ('PASS: '+$checks+' isolated repair task checks')
} finally {
  $resolved=[IO.Path]::GetFullPath($root)
  if($resolved.StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()),[StringComparison]::OrdinalIgnoreCase) -and (Split-Path -Leaf $resolved) -like 'mobile-link-repair-task-test-*'){Remove-Item -LiteralPath $resolved -Recurse -Force}
}
