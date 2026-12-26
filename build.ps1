# Builds HallowUninstall.exe with the C# compiler that ships with Windows (.NET Framework 4.8, C# 5) - nothing to install.
#   .\build.ps1          the app
#   .\build.ps1 -Tests   also tests\UninstallTests.exe: Uninstall-key parsing (64 / 32-bit / HKCU, MSI, odd entries), orphan detection
#                        (incl. a BlueStacks-like folder + kernel driver with no app), leftover matching precision (never shared folders,
#                        other apps or Windows), the anti-cheat rule, removal plan order (disable -> delete services, .reg export before
#                        delete, files to the bin), history + undo, the helper protocol (runs only its explicit list, in a test mode
#                        that never asks for admin), pipe / status (counts only). Everything runs on a FAKE world in a temp folder.
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$src = Join-Path $PSScriptRoot 'src'
$out = Join-Path $PSScriptRoot 'HallowUninstall.exe'
$refs = "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$wpf\UIAutomationProvider.dll", "$wpf\UIAutomationTypes.dll", "$fw\System.Xaml.dll",
    "$fw\System.Drawing.dll", "$fw\System.Runtime.Serialization.dll", "$fw\System.Core.dll", "$fw\Microsoft.CSharp.dll",
    "$fw\System.IO.Compression.dll", "$fw\System.IO.Compression.FileSystem.dll", "$fw\System.Web.Extensions.dll", "$fw\System.Security.dll"
# app.manifest: per-monitor DPI aware v2, runs as the user (asInvoker) - only the helper asks for admin, when you press Remove
$common = @('/nologo', '/optimize+', '/langversion:5', '/codepage:65001', "/win32icon:$src\hallow.ico", "/win32manifest:$src\app.manifest",
    "/resource:$src\Theme.xaml,HallowUninstall.Theme.xaml", "/resource:$src\hallow.ico,HallowUninstall.hallow.ico") + ($refs | ForEach-Object { "/reference:$_" })
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object FullName
& "$fw\csc.exe" @($common + @('/target:winexe', "/out:$out", '/main:HallowUninstall.Program') + $files)
if ($LASTEXITCODE -ne 0) { throw "Build failed" }
"Built $out ($([math]::Round((Get-Item $out).Length / 1KB)) KB)"
if ($Tests) {
    $t = Join-Path $PSScriptRoot 'tests\UninstallTests.exe'
    $testFiles = @(Get-ChildItem (Join-Path $PSScriptRoot 'tests') -Filter *.cs | ForEach-Object FullName)
    & "$fw\csc.exe" @($common + @('/target:exe', "/out:$t", '/main:HallowUninstall.Tests.Run') + $files + $testFiles)
    if ($LASTEXITCODE -ne 0) { throw "Test build failed" }
    "Built $t"
}
