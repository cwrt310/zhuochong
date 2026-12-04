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
foreach ($file in Get-ChildItem -Path "$PSScriptRoot/art/*" -Include '*.png','animations.txt') {
    $compilerArgs += "/resource:$($file.FullName),$($file.Name)"
}
$compilerArgs += (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs').FullName
$compilerArgs += "/resource:$PSScriptRoot/MessageCenter.xaml,MessageCenter.xaml"
& (Join-Path $framework 'csc.exe') @compilerArgs
if ($LASTEXITCODE -ne 0) { throw 'XiaobaDesktop build failed.' }
Write-Output (Get-Item -LiteralPath $binary).FullName
