[CmdletBinding(SupportsShouldProcess=$true,ConfirmImpact='High')]
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$link = Join-Path ([Environment]::GetFolderPath('Startup')) 'XpPrintProxy.lnk'
if ($Remove) {
    if ((Test-Path -LiteralPath $link) -and $PSCmdlet.ShouldProcess($link,'Remove startup shortcut')) {
        Remove-Item -LiteralPath $link -Confirm:$false
    }
    return
}
$app = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\XpPrintProxy.exe')).FullName
if (Test-Path -LiteralPath $link) { throw 'Shortcut already exists. Use -Remove to remove it first.' }
& $app --check
if ($LASTEXITCODE -ne 0) { throw 'Printer check failed.' }
if ($PSCmdlet.ShouldProcess("$app --run",'Start live printing at each logon')) {
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut($link)
    $shortcut.TargetPath = $app
    $shortcut.Arguments = '--run'
    $shortcut.WorkingDirectory = Split-Path -Parent $app
    $shortcut.WindowStyle = 7
    $shortcut.Save()
}
