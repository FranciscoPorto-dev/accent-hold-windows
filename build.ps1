param([switch]$Test, [switch]$Integration)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = Join-Path $root 'bin'
[void][IO.Directory]::CreateDirectory($bin)

$common = @('/nologo','/codepage:65001','/optimize+','/warnaserror+','/platform:x64',
            '/r:System.Net.Http.dll','/r:System.Runtime.Serialization.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:Accessibility.dll',"/win32icon:$root\assets\icon.ico")
$sources = (Get-ChildItem -LiteralPath "$root\src" -Filter '*.cs').FullName
& $compiler @common /target:winexe "/out:$bin\AccentHold.exe" @sources
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Write-Host "Built $bin\AccentHold.exe"
if ($Test -or $Integration) {
    & $compiler @common /target:exe /main:AccentHold.Tests "/out:$bin\Tests.exe" @sources "$root\tests\Tests.cs"
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    if ($Integration) { & "$bin\Tests.exe" --integration } else { & "$bin\Tests.exe" }
    exit $LASTEXITCODE
}
