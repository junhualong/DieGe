[CmdletBinding()]
param([switch]$IncludeUI)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
& (Join-Path $root 'build.ps1') -Test | Out-Host
$runner=Join-Path $root 'tests\DieGe.Tests.exe'
$suite=@('check-grid')
if ($IncludeUI) {$suite+=@('storage','session','upgrade','check-motion','check-switch','check-links','check-sync','check-input','daily','daily-ui','tray')}
$passed=0
foreach($name in $suite){
    Write-Host "Running $name"
    $lines=@(& $runner "--$name")
    $code=$LASTEXITCODE
    $lines | Out-Host
    if ($code -ne 0) {throw "$name failed ($code)"}
    $passed+=@($lines | Where-Object {$_ -match '^PASS '}).Count
}
Write-Host "Passed $passed checks"
