$vswhere = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Microsoft Visual Studio\Installer\vswhere.exe'
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vc = Join-Path $vs 'VC\Tools\MSVC'
$tools = (Get-ChildItem $vc -Directory | Sort-Object Name -Descending | Select-Object -First 1).FullName
$sdk = (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows Kits\Installed Roots').KitsRoot10
if(Test-Path "$sdk\Include"){
    $version=(Get-ChildItem "$sdk\Include" -Directory | Sort-Object Name -Descending | Select-Object -First 1).Name
    $lib="$sdk\Lib\$version"
} else {
    $sdk="$PSScriptRoot\.replay\microsoft.windows.sdk.cpp\c"
    $lib="$PSScriptRoot\.replay\microsoft.windows.sdk.cpp.x86\c"
    $version='10.0.26100.0'
}
$headers="$sdk\Include\$version"
$env:INCLUDE="$tools\include;$headers\um;$headers\shared;$headers\ucrt;$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$env:LIB="$tools\lib\x86;$lib\um\x86;$lib\ucrt\x86"
$env:Path="$tools\bin\Hostx64\x86;$sdk\bin\$version\x64;$env:Path"
