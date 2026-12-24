param([Parameter(Mandatory=$true)][string]$Video,
      [ValidateRange(1,60)][int]$Step=2, [int]$Phase=0, [switch]$NoVideo)
$ErrorActionPreference='Stop'
if($Phase -lt 0 -or $Phase -ge $Step){throw 'Phase must be between 0 and step-1'}
$clip=(Resolve-Path -LiteralPath $Video).Path
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    New-Item -ItemType Directory -Force -Path .replay | Out-Null
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/unsafe+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/warnaserror+')
    . .\dependencies.ps1
    $sources=(Get-ChildItem .\src\*.cs).FullName
    & $compiler @options /target:exe /main:WSHelper.PlayerReplay /out:.replay\PlayerReplay.exe @sources tests\PlayerReplay.cs
    if($LASTEXITCODE){throw 'replay build failed'}
    $folder=Join-Path .replay ('tracking-'+[guid]::NewGuid().ToString('N'))
    $mode=if($NoVideo){'scan'}else{'render'}
    python tests\replay_player.py $clip $folder $Step $Phase $mode
    if($LASTEXITCODE){throw 'replay failed'}
} finally {
    Pop-Location
}
