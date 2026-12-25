param([string]$Output,[ValidateSet('Normal','NoFramework','NoOcr','NoCapture')][string]$Scenario='Normal',[string]$Notes='')
$ErrorActionPreference = 'Stop'
$oldPath=$env:Path
$oldLib=$env:LIB
$oldInclude=$env:INCLUDE
Push-Location $PSScriptRoot
try {
    $source=Get-Content -LiteralPath .\src\Version.cs -Raw
    if($source -notmatch 'const string Number\s*=\s*"(\d+\.\d+\.\d+)"'){throw 'Invalid release number'}
    $release=$Matches[1]
    $filename="WSHelper-v$release.exe"
    if(!$Output){$Output=$filename}
    $outputPath=$ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
    if((Split-Path -Parent $outputPath) -eq $PSScriptRoot -and ($Scenario -ne 'Normal' -or (Split-Path -Leaf $outputPath) -ne $filename)){throw 'Use the versioned release name or a separate test directory'}
    $build=New-Item -Type Directory -Force -Path '.replay\host-build'
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $options = @('/nologo', '/codepage:65001', '/platform:x64', '/optimize+', '/unsafe+',
                 '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll', '/warnaserror+')
    . .\dependencies.ps1
    $sources = (Get-ChildItem -LiteralPath '.\src' -Filter '*.cs').FullName
    if($Scenario -eq 'NoOcr'){$options+='/define:TEST_NO_OCR'}
    if($Scenario -eq 'NoCapture'){$options+='/define:TEST_NO_CAPTURE'}
    & $compiler @options /target:winexe /win32icon:src\WSHelper.ico "/out:$build\WSHelper.Managed.exe" @sources
    if ($LASTEXITCODE) { throw 'Managed build failed' }
    . .\native-env.ps1
    $flags=@('/nologo','/utf-8','/MT','/O2','/EHsc','/std:c++17','/I.')
    if($Scenario -eq 'NoFramework'){$flags+='/DTEST_NO_FRAMEWORK'}
    Set-Location $build
    $id=(Get-FileHash .\WSHelper.Managed.exe).Hash.Substring(0,16)
    Set-Content -Encoding Ascii Version.h ('#define BUILD_ID L"'+$id+'"')
    Set-Content -Encoding Ascii Release.h @(
        ('#define VERSION_PARTS '+$release.Replace('.',',')+',0')
        ('#define FILE_VERSION "'+$release+'.0"')
        ('#define PRODUCT_VERSION "v'+$release+'"')
        ('#define RELEASE_NAME "'+$filename+'"')
    )
    rc.exe /nologo /i "$PSScriptRoot\src" /fo Launcher.res "$PSScriptRoot\src\Launcher.rc"
    if($LASTEXITCODE){throw 'Resource build failed'}
    cl.exe @flags "$PSScriptRoot\src\Launcher.cpp" Launcher.res /link /subsystem:windows /out:WSHelper.exe user32.lib shell32.lib advapi32.lib
    if ($LASTEXITCODE) { throw 'Launcher build failed' }
    $info=(Get-Item .\WSHelper.exe).VersionInfo
    if($info.ProductVersion -ne "v$release" -or $info.OriginalFilename -ne $filename -or $info.FileVersion -ne "$release.0"){throw 'Release metadata mismatch'}
    Copy-Item -LiteralPath .\WSHelper.exe -Destination $outputPath -Force
    if($Scenario -eq 'Normal'){
        $built=Get-Item -LiteralPath $outputPath
        $hash=(Get-FileHash -Algorithm SHA256 -LiteralPath $outputPath).Hash.ToLowerInvariant()
        $manifest=[ordered]@{version=$release;file=$built.Name;sha256=$hash;size=$built.Length;notes=$Notes}
        $manifestPath=Join-Path $built.DirectoryName 'update.json'
        [IO.File]::WriteAllText($manifestPath,($manifest | ConvertTo-Json),(New-Object Text.UTF8Encoding($false)))
        Write-Host "Manifest $manifestPath"
    }
    Write-Host "Built $outputPath"
} finally {
    Pop-Location
    $env:Path=$oldPath
    $env:LIB=$oldLib
    $env:INCLUDE=$oldInclude
}
