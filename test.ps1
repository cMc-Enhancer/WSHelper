param([switch]$UI,[switch]$Capture)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options = @('/nologo', '/codepage:65001', '/platform:x64', '/optimize+', '/unsafe+',
                 '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/warnaserror+')
    . .\dependencies.ps1
    $sources = (Get-ChildItem -LiteralPath '.\src' -Filter '*.cs').FullName
    & $compiler @options /target:exe /main:Tests /out:tests\Tests.exe @sources tests\Tests.cs tests\LoginTests.cs tests\NetworkTests.cs tests\PlayerTests.cs tests\SkillTests.cs tests\StatusSamples.cs tests\UpdateTests.cs
    if ($LASTEXITCODE) { throw 'Test build failed' }
    & .\tests\Tests.exe
    if ($LASTEXITCODE) { throw 'Test failed' }
    if ($UI -or $Capture) {
        New-Item -ItemType Directory -Path '.\tests\ui-output' -Force | Out-Null
        & $compiler @options /define:UI_TESTS /target:exe /main:WSHelper.Dashboard /win32icon:src\WSHelper.ico /out:tests\ui-output\UITest.exe @sources tests\UITest.cs tests\NetworkUITest.cs tests\WindowTests.cs tests\StatusSamples.cs tests\CaptureTest.cs
        if ($LASTEXITCODE) { throw 'UI test build failed' }
        if ($UI) {
            & .\tests\ui-output\UITest.exe
            if ($LASTEXITCODE) { throw 'UI test failed' }
        }
        if ($Capture) {
            & .\tests\ui-output\UITest.exe --capture
            if ($LASTEXITCODE) { throw 'Synthetic background capture test failed' }
        }
    }
} finally {
    Pop-Location
}
