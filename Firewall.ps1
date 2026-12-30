#Requires -RunAsAdministrator
[CmdletBinding(SupportsShouldProcess=$true,ConfirmImpact='High')]
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$name = 'XpPrintProxy-VMware-RAW'
$old = Get-NetFirewallRule -Name $name -ErrorAction SilentlyContinue
if ($Remove) {
    if ($old -and $PSCmdlet.ShouldProcess($name, 'Remove inbound rule')) {
        Remove-NetFirewallRule -Name $name -Confirm:$false
    }
    return
}
if ($old) { throw 'An existing rule was found. Review it and run .\Firewall.ps1 -Remove before changing it.' }
$config = Get-Content -LiteralPath (Join-Path $env:LOCALAPPDATA 'XpPrintProxy\settings.json') -Raw -Encoding UTF8 | ConvertFrom-Json
$app = (Get-Item -LiteralPath (Join-Path $PSScriptRoot 'bin\XpPrintProxy.exe')).FullName
$localIP = [ipaddress]::Parse($config.ListenAddress)
$remoteIP = [ipaddress]::Parse($config.GuestAddress)
$port = [int]$config.Port
foreach ($ip in @($localIP, $remoteIP)) {
    if ($ip.IPAddressToString -notmatch '^(10\.|192\.168\.|172\.(1[6-9]|2[0-9]|3[01])\.)') {
        throw 'Only private IPv4 addresses are supported.'
    }
}
if ($port -lt 1024 -or $port -gt 65535 -or $localIP.Equals($remoteIP)) { throw 'Invalid endpoint.' }
$nic = @(Get-NetIPAddress -AddressFamily IPv4 -IPAddress $localIP.IPAddressToString)
if ($nic.Count -ne 1) { throw 'Cannot identify the listening adapter.' }
$adapter = Get-NetAdapter -InterfaceIndex $nic[0].InterfaceIndex
if ($adapter.InterfaceDescription -notmatch 'VMware' -and $adapter.Name -notmatch 'VMnet') {
    throw 'Expected a VMware adapter. Review the configuration.'
}
$target = "$app on $($adapter.Name), $remoteIP -> $localIP TCP $port"
if ($PSCmdlet.ShouldProcess($target, 'Allow inbound RAW printing from this guest')) {
    New-NetFirewallRule -Name $name -DisplayName 'XP Print Proxy (VMware RAW)' -Action Allow -Direction Inbound -Enabled True -Profile Any -Program $app -Protocol TCP -LocalPort $port -LocalAddress $localIP.IPAddressToString -RemoteAddress $remoteIP.IPAddressToString -InterfaceAlias $adapter.Name -Confirm:$false
}
