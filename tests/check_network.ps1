# Explicit loopback-only integration test. This script never elevates itself.
param([switch]$BuildOnly)
$ErrorActionPreference='Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $folder=Join-Path $PSScriptRoot 'net-output'
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $target=Join-Path $folder 'NetworkCheck.exe'
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    & $compiler /nologo /codepage:65001 /platform:x64 /optimize+ /unsafe+ /warnaserror+ /r:System.Windows.Forms.dll /define:LOCAL_DISCONNECT_CHECK /target:exe ("/out:"+$target) .\src\NetworkEndpoints.cs .\tests\NetworkLive.cs
    if($LASTEXITCODE) {throw 'NetworkCheck compilation failed'}
    if($BuildOnly) {return}
    & $target --loopback
    if($LASTEXITCODE -eq 5) {throw 'SetTcpEntry requires administrator rights.'}
    if($LASTEXITCODE) {throw 'Local network check failed'}
} finally {
    Pop-Location
}
