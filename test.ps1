<#
    Builds AutoTyper.exe, then compiles tests\Tests.cs together with everything in src
    into dist\AutoTyper.Tests.exe and runs it. Same compiler as build.ps1, so there is
    still nothing to install.

    Usage:  powershell -ExecutionPolicy Bypass -File .\test.ps1
            powershell -ExecutionPolicy Bypass -File .\test.ps1 -Live
            powershell -ExecutionPolicy Bypass -File .\test.ps1 -Screenshot settings.png

    -Live also types into a real window, and drives a private copy of the built exe with
    injected hotkeys. It needs the desktop to itself for about half a minute: keep your
    hands off the keyboard and mouse until its window closes. It borrows the clipboard and
    puts plain text back afterwards; if the clipboard holds anything else, the clipboard
    tests are skipped so that nothing is lost.
#>
param(
    [switch]$Live,
    [string]$Screenshot,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

$root     = Split-Path -Parent $MyInvocation.MyCommand.Path
$srcDir   = Join-Path $root 'src'
$distDir  = Join-Path $root 'dist'
$appExe   = Join-Path $distDir 'AutoTyper.exe'
$testExe  = Join-Path $distDir 'AutoTyper.Tests.exe'

if (-not $NoBuild) {
    & (Join-Path $root 'build.ps1')
    Write-Host ''
}

$csc = Get-ChildItem 'C:\Windows\Microsoft.NET\Framework64\v4*\csc.exe' -ErrorAction SilentlyContinue |
       Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName

if (-not $csc) {
    $csc = Get-ChildItem 'C:\Windows\Microsoft.NET\Framework\v4*\csc.exe' -ErrorAction SilentlyContinue |
           Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
}

if (-not $csc) { throw 'Could not find the .NET Framework C# compiler (csc.exe).' }

$sources  = @(Get-ChildItem (Join-Path $srcDir '*.cs') | Sort-Object Name | Select-Object -ExpandProperty FullName)
$sources += Join-Path $root 'tests\Tests.cs'

# A console program, so the results print and the exit code comes back. /main picks the
# test entry point over Program.Main, which is compiled in alongside it.
$cscArgs = @(
    '/nologo'
    '/target:exe'
    '/platform:anycpu'
    '/warn:4'
    '/optimize+'
    '/main:AutoTyper.Tests.TestProgram'
    "/out:$testExe"
    '/reference:System.dll'
    '/reference:System.Drawing.dll'
    '/reference:System.Windows.Forms.dll'
)
$cscArgs += $sources

& $csc $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compiling the tests failed with exit code $LASTEXITCODE" }

$testArgs = @('--app', $appExe)
if ($Live)       { $testArgs += '--live' }
if ($Screenshot) {
    if (-not [System.IO.Path]::IsPathRooted($Screenshot)) { $Screenshot = Join-Path (Get-Location) $Screenshot }
    $testArgs += @('--screenshot', $Screenshot)
}

Write-Host 'Tests    :'
& $testExe $testArgs
$code = $LASTEXITCODE

if ($code -ne 0) {
    Write-Host ''
    Write-Host 'Tests failed.' -ForegroundColor Red
    exit $code
}

Write-Host 'All tests passed.' -ForegroundColor Green
