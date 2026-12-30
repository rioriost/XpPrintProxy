$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$stage = Join-Path $env:RUNNER_TEMP 'XpPrintProxy-stage'
$verify = Join-Path $env:RUNNER_TEMP 'XpPrintProxy-verify'
New-Item -ItemType Directory -Path "$stage/bin", 'dist' | Out-Null
Copy-Item bin/XpPrintProxy.exe, bin/test-page.ps "$stage/bin/"
Copy-Item LICENSE, README.md, README.ja.md, setup.cmd, print.cmd, receive-only.cmd, test-print.cmd, Firewall.ps1, Startup.ps1 $stage
Copy-Item bin/XpPrintProxy.exe dist/
foreach ($script in Get-ChildItem "$stage/*.ps1") {
    $parseErrors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($script.FullName, [ref]$null, [ref]$parseErrors)
    if ($parseErrors) { throw ($parseErrors | Out-String) }
}
$zip = 'dist/XpPrintProxy-1.0.0-win-x64.zip'
Compress-Archive -Path "$stage/*" -DestinationPath $zip
Expand-Archive $zip -DestinationPath $verify
$exe = Join-Path $verify 'bin/XpPrintProxy.exe'
if ((Get-FileHash $exe).Hash -ne (Get-FileHash 'dist/XpPrintProxy.exe').Hash) { throw 'Executable mismatch' }
if ((Get-ChildItem $verify -File -Recurse).Count -ne 11) { throw 'Unexpected package contents' }
$help = & $exe
if ($LASTEXITCODE -ne 0 -or "$help" -notmatch '--setup') { throw 'Startup smoke test failed' }
Write-Host $help
Get-ChildItem dist -File | Sort-Object Name | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.Name
} | Set-Content -Path SHA256SUMS.tmp -Encoding ascii
[IO.File]::WriteAllText((Join-Path $PWD 'dist/SHA256SUMS.txt'), ((Get-Content SHA256SUMS.tmp -Raw) -replace "`r`n", "`n"), [Text.Encoding]::ASCII)
Remove-Item SHA256SUMS.tmp
Get-Content dist/SHA256SUMS.txt
