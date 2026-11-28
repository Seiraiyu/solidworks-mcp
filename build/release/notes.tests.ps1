# What notes.ps1 writes, run by the release workflow before it writes the real notes. Plain PowerShell: no Pester here.
$ErrorActionPreference = 'Stop'
$dir = Join-Path ([System.IO.Path]::GetTempPath()) "notes-tests-$PID"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$changelog = Join-Path $dir 'CHANGELOG.md'
"# Changelog`n`n## 9.9.9`n`n- A change.`n`n## 9.9.8`n`n- Older." | Set-Content -LiteralPath $changelog -Encoding utf8
$out = Join-Path $dir 'notes.md'
& (Join-Path $PSScriptRoot 'notes.ps1') -Version '9.9.9' -Commit ('0' * 40) -Repository 'invalid/none' -Output $out -Changelog $changelog -AllowMissingReport | Out-Null
$notes = Get-Content -LiteralPath $out -Raw
$failures = 0
function Check([string]$name, [bool]$ok) {
    if ($ok) { Write-Output "ok   $name" } else { $script:failures++; Write-Output "FAIL $name" }
}
Check 'names SOLIDWORKS 2027, any service pack' ($notes -match 'for SOLIDWORKS 2027 \(any service pack\) on Windows')
Check 'sends 2026 SP4 users to 0.4.0' ($notes -match 'SOLIDWORKS 2026 SP4 is supported by solidworks-mcp 0\.4\.0')
Check 'no longer says SOLIDWORKS 2026 on Windows' ($notes -notmatch 'for SOLIDWORKS 2026 on Windows')
Check 'speaks of every live suite' ($notes -match "live suites' reports")
Check 'carries the version''s changes' ($notes -cmatch 'A change\.' -and $notes -cnotmatch 'Older\.')
Remove-Item -Recurse -Force -LiteralPath $dir
if ($failures -gt 0) { throw "$failures notes check(s) failed" }
