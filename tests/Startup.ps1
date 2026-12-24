# Run with Windows PowerShell. Operates only on the test builds, never accepts installation.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName UIAutomationClient,UIAutomationTypes
Add-Type 'using System;using System.Runtime.InteropServices;public static class ButtonTest{[DllImport("user32.dll")]public static extern bool PostMessage(IntPtr h,int msg,int w,int l);}'
$folder=Join-Path (Split-Path $PSScriptRoot) ('.replay\启动 测试 '+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $folder | Out-Null
function Wait-Window($exe,$title){
    for($i=0;$i -lt 100;$i++){
        $p=Get-Process -Name ([IO.Path]::GetFileNameWithoutExtension($exe)) -ErrorAction SilentlyContinue |
            Where-Object {$_.Path -eq $exe -and $_.MainWindowTitle -like $title} | Select-Object -First 1
        if($p){return $p}
        Start-Sleep -Milliseconds 100
    }
    throw "Missing $title ($exe)"
}
function Find-Control($p,$label){
    $root=[Windows.Automation.AutomationElement]::FromHandle($p.MainWindowHandle)
    $all=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)
    $control=$all | Where-Object {$_.Current.Name -like $label} | Select-Object -First 1
    if(!$control){throw "Missing $label in $($all | ForEach-Object {$_.Current.Name})"}
    return $control
}
function Press-Button($p,$name){
    $b=Find-Control $p $name
    if(!$b.Current.NativeWindowHandle -or ![ButtonTest]::PostMessage([IntPtr]$b.Current.NativeWindowHandle,245,0,0)){throw "Button failed"}
}
function Close-Test($p){
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(5000)){throw 'Cannot close test'}
}
foreach($case in 'NoFramework','NoOcr','NoCapture'){
    $exe=Join-Path $folder "$case.exe"
    & "$PSScriptRoot\..\build.ps1" -Output $exe -Scenario $case
    $title='WSHelper '+(Get-Item $exe).VersionInfo.ProductVersion
    $version=(Get-FileHash "$PSScriptRoot\..\.replay\host-build\WSHelper.Managed.exe").Hash.Substring(0,16)
    $app=Join-Path $env:LOCALAPPDATA "WSHelper\Runtime\$version\WSHelper.exe"
    Start-Process -FilePath $exe -WindowStyle Normal
    if($case -eq 'NoFramework'){
        $p=Wait-Window $exe '*运行环境检测*'
        $null=Find-Control $p '*Framework 4.8*'
        Press-Button $p '否*'
        if(!$p.WaitForExit(3000)){throw 'Expected cancelled download'}
        Write-Output 'PASS missing Framework and decline'
        continue
    }
    $p=Wait-Window $app '*运行环境检测*'
    if($case -eq 'NoOcr'){
        $null=Find-Control $p '立即安装'
        $check=Find-Control $p '下次不再提醒'
        Press-Button $p '下次不再提醒'
        Press-Button $p '跳过并继续'
    } else {
        $null=Find-Control $p '*后台窗口捕获不可用*'
        Press-Button $p '确定*'
    }
    $p=Wait-Window $app $title
    Close-Test $p
    Write-Output "PASS $case continue to dashboard"
    if($case -eq 'NoOcr'){
        if(!(Test-Path "$folder\test-skip-ocr")){throw 'No preference saved'}
        Start-Process -FilePath $exe -WindowStyle Normal
        $p=Wait-Window $app $title
        Close-Test $p
        Write-Output 'PASS remember skip on restart'
    }
}
