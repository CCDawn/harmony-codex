$ErrorActionPreference='Stop'
$repo=(Get-Item "$PSScriptRoot\..\..").FullName
. "$PSScriptRoot\mobile-link-lifecycle.ps1"
$tray=Join-Path $repo 'bin\CodexMobileRemoteTray-unified-v1.exe'
while(-not (Test-MobileLinkPaused $repo) -and (Test-MobileLinkGuardianEnabled $repo)){
  if(Get-Process -Name CodexMobileRemoteTray-unified-v1 -ErrorAction SilentlyContinue | Where-Object Path -eq $tray){return}
  if(Get-Process -Name ChatGPT,Codex -ErrorAction SilentlyContinue | Where-Object { $_.Path -match '\\OpenAI\.Codex_[^\\]+\\app\\(ChatGPT|Codex)\.exe$' }){
    if(-not (Test-MobileLinkPaused $repo) -and (Test-MobileLinkGuardianEnabled $repo)){
      # The GUI manages its own visibility. Hiding its first window can suppress later Show requests.
      Start-Process -FilePath $tray -WorkingDirectory $repo
    }
    return
  }
  Start-Sleep -Seconds 5
}
