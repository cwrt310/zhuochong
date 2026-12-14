$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$output = Join-Path $PSScriptRoot '../outputs/xiaoba/desktop'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$binary = Join-Path $output 'XiaobaDesktop.exe'
$compilerArgs = @('/nologo', '/target:winexe', '/optimize+', '/platform:anycpu',
    '/codepage:65001', "/out:$binary", "/win32icon:$PSScriptRoot/art/xiaoba.ico")
foreach ($name in 'WindowsBase','PresentationCore','PresentationFramework') {
    $compilerArgs += "/reference:$framework/WPF/$name.dll"
}
foreach ($name in 'System.Xaml','System.Windows.Forms','System.Drawing','System.Web.Extensions') {
    $compilerArgs += "/reference:$framework/$name.dll"
}
$art = Join-Path $PSScriptRoot 'art'
$catalog = Join-Path $art 'animations.txt'
$required = 'idle','waving','jumping','running-left','running-right','running','waiting','failed','review'
$rows = @(Get-Content -LiteralPath $catalog)
if ($rows.Count -ne $required.Count) { throw 'Incomplete animation catalog.' }
Add-Type -AssemblyName System.Drawing
foreach ($row in $rows) {
    $name, $count, $width, $height, $cols, $step, $seq = $row.Split(' ')
    if ($name -cnotin $required) { throw "Unexpected or duplicate action: $name" }
    $required = @($required | Where-Object { $_ -cne $name })
    $file = Get-Item -LiteralPath (Join-Path $art "$name.png")
    $bitmap = [Drawing.Bitmap]::FromFile($file.FullName)
    try {
        $ids = [int[]]$seq.Split(',')
        $cells = $bitmap.Height / [int]$height * [int]$cols
        if ($width -ne '88' -or $height -ne '95' -or $step -ne '15' -or
            $bitmap.Width -ne [int]$width * [int]$cols -or $bitmap.Height % [int]$height -ne 0 -or
            $ids.Count -ne [int]$count -or ($ids | Where-Object { $_ -lt 0 -or $_ -ge $cells })) {
            throw "Invalid animation sheet: $name"
        }
    } finally { $bitmap.Dispose() }
    $compilerArgs += "/resource:$($file.FullName),$name.png"
}
$compilerArgs += "/resource:$catalog,animations.txt"
$compilerArgs += (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs').FullName
$compilerArgs += "/resource:$PSScriptRoot/MessageCenter.xaml,MessageCenter.xaml"
& (Join-Path $framework 'csc.exe') @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'XiaobaDesktop build failed.' }
Write-Output (Get-Item -LiteralPath $binary).FullName
