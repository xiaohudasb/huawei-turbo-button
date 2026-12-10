#requires -version 5.1
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$assets = Join-Path $root 'assets'
$dist = Join-Path $root 'dist'

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) {
    throw 'Cannot find the .NET Framework 4.x C# compiler (csc.exe). Enable .NET Framework 4.x in Windows Features.'
}

$frameworkDir = Split-Path -Parent $csc
$wpfDir = Join-Path $frameworkDir 'WPF'
foreach ($file in @(
    (Join-Path $src 'HuaweiTurboButton.cs'),
    (Join-Path $assets 'HuaweiTurbo.ico'),
    (Join-Path $wpfDir 'UIAutomationClient.dll'),
    (Join-Path $wpfDir 'UIAutomationTypes.dll'),
    (Join-Path $wpfDir 'WindowsBase.dll')
)) {
    if (-not (Test-Path -LiteralPath $file)) {
        throw "Missing build input: $file"
    }
}

New-Item -ItemType Directory -Force -Path $dist | Out-Null

$refs = @(
    'System.dll',
    'System.Core.dll',
    'System.Drawing.dll',
    'System.Windows.Forms.dll',
    'System.Management.dll',
    (Join-Path $wpfDir 'UIAutomationClient.dll'),
    (Join-Path $wpfDir 'UIAutomationTypes.dll'),
    (Join-Path $wpfDir 'WindowsBase.dll')
)

Write-Host "Compiler: $csc"
$mainArgs = @(
    '-nologo',
    '-target:winexe',
    '-platform:anycpu',
    '-optimize+',
    "-out:$dist\HuaweiTurboButton.exe",
    "-win32icon:$assets\HuaweiTurbo.ico"
)
foreach ($ref in $refs) {
    $mainArgs += "-r:$ref"
}
$mainArgs += (Join-Path $src 'HuaweiTurboButton.cs')

& $csc $mainArgs
if ($LASTEXITCODE -ne 0) {
    throw "Main program build failed with exit code $LASTEXITCODE."
}

Copy-Item -Force (Join-Path $assets 'HuaweiTurbo.ico') $dist

# The icon generator is only needed if the .ico has to be regenerated.
$iconArgs = @(
    '-nologo',
    '-target:exe',
    '-platform:anycpu',
    "-out:$dist\IconGen.exe",
    '-r:System.dll',
    '-r:System.Drawing.dll',
    (Join-Path $src 'IconGen.cs')
)
& $csc $iconArgs
if ($LASTEXITCODE -ne 0) {
    Write-Warning "IconGen build failed with exit code $LASTEXITCODE; HuaweiTurboButton.exe is still usable."
}

Write-Host ''
Write-Host "Built: $dist\HuaweiTurboButton.exe" -ForegroundColor Green