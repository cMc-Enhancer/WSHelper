param([Parameter(Mandatory=$true)][string]$Video,
      [ValidateSet('all','120','121','122','123','124','125','126','128','132','133','134','135','136')][string]$DebuffId='all')
# Python dependencies: numpy, opencv-python-headless, imageio-ffmpeg
$clip=(Resolve-Path -LiteralPath $Video).Path
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    New-Item -ItemType Directory -Force -Path .replay | Out-Null
    $ErrorActionPreference='Stop'
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/unsafe+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/warnaserror+')
    . .\dependencies.ps1
    $sources=(Get-ChildItem .\src\*.cs).FullName
    & $compiler @options /target:exe /main:WSHelper.ChatReplay /out:.replay\ChatReplay.exe @sources tests\ChatReplay.cs
    if($LASTEXITCODE){throw 'replay build failed'}
    $folder=Join-Path .replay ('run-'+[guid]::NewGuid().ToString('N'))
    python tests\replay_bandicam.py $clip $folder $DebuffId
    if($LASTEXITCODE){throw 'replay failed'}
    Write-Host "Output $folder"
} finally {
    Pop-Location
}
