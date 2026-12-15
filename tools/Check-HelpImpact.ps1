<#
 Flags documentation that may be out of date after a code change.
 Usage (repo root):  ./tools/Check-HelpImpact.ps1 [-Base origin/main]
 Reads docs/Help/module-map.json, lists changed Controllers / Views / Services in `git diff`, and prints which Help modules were touched.
 It only REPORTS. Register each real change in the app (Help > Manage Documentation > Module Changes) so linked guides are flagged "Needs review".
#>
param([string]$Base = 'HEAD~1')
$ErrorActionPreference = 'Stop'
$map = Get-Content (Join-Path $PSScriptRoot '..\docs\Help\module-map.json') -Raw | ConvertFrom-Json
$files = git diff --name-only $Base
if (-not $files) { Write-Host 'No changed files.'; exit 0 }

$hit = @{}
foreach ($f in $files) {
    # APP/Controllers/LeaveApplicationController.cs, APP/Views/LeaveApplication/Index.cshtml, API/Controllers/XController.cs
    $name = $null
    if ($f -match '(?:Controllers/)([A-Za-z0-9_]+?)(?:Controller)?\.cs$') { $name = $Matches[1] }
    elseif ($f -match 'Views/([A-Za-z0-9_]+)/') { $name = $Matches[1] }
    if (-not $name) { continue }
    foreach ($m in $map) {
        if ($m.controllers -contains $name) { if (-not $hit.ContainsKey($m.key)) { $hit[$m.key] = @() }; $hit[$m.key] += $f }
    }
}
if ($hit.Count -eq 0) { Write-Host 'No documented module affected.'; exit 0 }
Write-Host 'Modules whose guides may need review:' -ForegroundColor Yellow
foreach ($k in $hit.Keys) {
    $name = ($map | Where-Object key -eq $k).name
    Write-Host ("  {0} ({1})" -f $name, $k) -ForegroundColor Cyan
    $hit[$k] | Sort-Object -Unique | ForEach-Object { Write-Host "     $_" }
}
Write-Host "`nNext: register each real UI/logic change under Manage Documentation > Module Changes." 
