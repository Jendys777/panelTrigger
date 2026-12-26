$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$csc = Join-Path $fw "csc.exe"
$outExe = Join-Path $root "panelTrigger.exe"
$manifest = Join-Path $root "src\app.manifest"
$appIcon = Join-Path $root "src\app.ico"
$sources = Get-ChildItem (Join-Path $root "src") -Filter "*.cs" | ForEach-Object { $_.FullName }

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:anycpu",
    "/optimize+",
    "/out:$outExe",
    "/win32manifest:$manifest",
    "/win32icon:$appIcon",
    "/r:$fw\WPF\PresentationFramework.dll",
    "/r:$fw\WPF\PresentationCore.dll",
    "/r:$fw\WPF\WindowsBase.dll",
    "/r:$fw\System.Xaml.dll",
    "/r:$fw\System.Windows.Forms.dll",
    "/r:$fw\System.Drawing.dll",
    "/r:$fw\System.Web.Extensions.dll",
    "/r:$fw\System.Net.Http.dll",
    "/r:$fw\System.Management.dll"
) + $sources

Write-Host "Building panelTrigger.exe..."
if (Test-Path $outExe) {
    Remove-Item $outExe -Force
}
& $csc @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Write-Host "Build succeeded: $outExe"
