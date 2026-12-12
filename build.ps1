# SP2 Cockpit FX build script
# Usage:
#   powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir "D:\Steam\steamapps\common\SimplePlanes 2"
# Optional: -CscPath "C:\path\to\csc.exe" -NetStandardRefDir "C:\path\to\netstandard2.1"
param(
    [string]$GameDir = "",
    [string]$CscPath = "",
    [string]$NetStandardRefDir = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

if (-not $GameDir) {
    $candidates = @()
    foreach ($k in @("HKEY_CURRENT_USER\Software\Valve\Steam","HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam")) {
        try { $v = [Microsoft.Win32.Registry]::GetValue($k,"SteamPath",$null); if ($v) { $candidates += $v.ToString().Replace('/','\') } } catch {}
    }
    $candidates += "C:\Program Files (x86)\Steam","C:\Program Files\Steam","D:\Steam","D:\steam","E:\Steam","E:\steam"
    foreach ($c in $candidates) {
        $p = Join-Path $c "steamapps\common\SimplePlanes 2"
        if (Test-Path (Join-Path $p "SimplePlanes 2.exe")) { $GameDir = $p; break }
    }
}
if (-not $GameDir -or -not (Test-Path (Join-Path $GameDir "SimplePlanes 2.exe"))) { throw "SimplePlanes 2 not found. Pass -GameDir." }

if (-not $CscPath) {
    $cmd = Get-Command csc.exe -ErrorAction SilentlyContinue
    if ($cmd) { $CscPath = $cmd.Source }
}
if (-not $CscPath -or -not (Test-Path $CscPath)) { throw "csc.exe not found. Pass -CscPath (Roslyn compiler)." }
if (-not $NetStandardRefDir) {
    # A local netstandard2.1 ref folder is expected next to the compiler or specify it manually.
    $NetStandardRefDir = Join-Path (Split-Path -Parent $CscPath) "netstandard2.1"
}
if (-not (Test-Path $NetStandardRefDir)) { throw "netstandard2.1 reference assemblies not found. Pass -NetStandardRefDir." }

$core = Join-Path $GameDir "BepInEx\core"
$mgr  = Join-Path $GameDir "SimplePlanes 2_Data\Managed"
$refs = @()
Get-ChildItem $NetStandardRefDir -Filter *.dll | ForEach-Object { $refs += "/r:" + $_.FullName }
$refs += "/r:" + (Join-Path $core "BepInEx.dll")
$refs += "/r:" + (Join-Path $core "0Harmony.dll")
foreach ($dll in @("Game.dll","UnityEngine.dll","UnityEngine.CoreModule.dll","UnityEngine.PhysicsModule.dll","UnityEngine.IMGUIModule.dll","UnityEngine.TextRenderingModule.dll","UnityEngine.AssetBundleModule.dll","UnityEngine.InputLegacyModule.dll","FishNet.Runtime.dll")) {
    $refs += "/r:" + (Join-Path $mgr $dll)
}
$out = Join-Path $root "SP2CockpitFX.dll"
$sources = @(Get-ChildItem (Join-Path $root "src") -Filter *.cs | ForEach-Object { $_.FullName })
& $CscPath /nologo /noconfig /nostdlib+ /target:library "/out:$out" @refs $sources
if ($LASTEXITCODE -ne 0) { throw "compile failed" }
$dst = Join-Path $GameDir "BepInEx\plugins\SP2CockpitFX"
New-Item -ItemType Directory -Force -Path $dst | Out-Null
Copy-Item $out $dst -Force
Write-Host "OK -> $dst\SP2CockpitFX.dll"
