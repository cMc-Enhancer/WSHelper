# Windows desktop OCR is provided by the local Windows language pack.
$fx = Split-Path -Parent $compiler
$options += '/r:System.Security.dll'
$options += @("/r:$fx\System.Runtime.dll", "/r:$fx\System.Runtime.WindowsRuntime.dll",
              "/r:$fx\System.Runtime.InteropServices.WindowsRuntime.dll", "/r:$fx\System.Threading.Tasks.dll")
foreach ($component in 'Foundation','Media','Graphics','Globalization','Storage') {
    $options += "/r:$env:WINDIR\System32\WinMetadata\Windows.$component.winmd"
}
foreach ($icon in (Get-ChildItem -LiteralPath '.\src\icons' -Filter '*.png' | Where-Object { $_.BaseName -match '^\d{3}$' })) {
    $options += "/resource:$($icon.FullName),WSHelper.$($icon.Name)"
}
$options += @('/resource:src\skills\catalog.tsv,WSHelper.Skills.tsv',
              '/resource:src\skills\jobs.png,WSHelper.Jobs.png',
              '/resource:src\skills\skills.png,WSHelper.Skills.png')
