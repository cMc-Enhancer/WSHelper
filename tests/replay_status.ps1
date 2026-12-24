param([Parameter(Mandatory=$true)][string]$Video,
      [ValidateRange(1,600)][int]$Step=1, [switch]$Scenario)
$ErrorActionPreference='Stop'
$clip=(Resolve-Path -LiteralPath $Video).Path
Push-Location (Split-Path -Parent $PSScriptRoot)
$oldPythonPath=$env:PYTHONPATH
try {
    New-Item -ItemType Directory -Force -Path .replay | Out-Null
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options=@('/nologo','/codepage:65001','/platform:x64','/optimize+','/unsafe+','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/warnaserror+')
    . .\dependencies.ps1
    $sources=(Get-ChildItem .\src\*.cs).FullName
    & $compiler @options /target:exe /main:StatusReplay /out:.replay\StatusReplay.exe @sources tests\StatusReplay.cs tests\StatusSamples.cs
    if($LASTEXITCODE){throw 'Status replay build failed'}
    if(Test-Path -LiteralPath .replay\lib\cv2) {
        $env:PYTHONPATH=(Resolve-Path .replay\lib).Path+';'+$oldPythonPath
    }
    $kind=if($Scenario){'simulated-cooldowns'}else{'status'}
    $output=Join-Path .replay ($kind+'-'+[guid]::NewGuid().ToString('N')+'.csv')
    $arguments=@('.\tests\replay_status.py','.\.replay\StatusReplay.exe',$clip,$output,'--step',$Step)
    if($Scenario){$arguments+='--scenario'}
    & python @arguments
    if($LASTEXITCODE){throw 'Status replay failed'}
    Write-Output (Resolve-Path -LiteralPath $output).Path
} finally {
    $env:PYTHONPATH=$oldPythonPath
    Pop-Location
}
