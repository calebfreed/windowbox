# Builds TaskbarHook.dll (C++) and TaskbarStyler.exe (C#) into .\out
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
if (-not (Test-Path $vswhere)) { throw 'Visual Studio Build Tools not found.' }
$vs = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'The C++ build tools (VC.Tools.x86.x64) are not installed.' }

$arch = if ($env:PROCESSOR_ARCHITECTURE -eq 'ARM64') { 'arm64' } else { 'x64' }
$vcvars = Join-Path $vs 'VC\Auxiliary\Build\vcvarsall.bat'

# --- C++ hook -------------------------------------------------------------
$hookOut = Join-Path $root 'hook\bin'
New-Item -ItemType Directory -Force $hookOut | Out-Null
$cl = "cl /nologo /std:c++20 /EHsc /O2 /MT /W3 /permissive- /DUNICODE /D_UNICODE /LD " +
      "`"$root\hook\TaskbarHook.cpp`" /Fo`"$hookOut\\`" /Fe:`"$hookOut\TaskbarHook.dll`" " +
      "/link /DEF:`"$root\hook\TaskbarHook.def`" windowsapp.lib ole32.lib oleaut32.lib advapi32.lib user32.lib"
cmd /c "call `"$vcvars`" $arch >nul 2>nul && $cl"
if ($LASTEXITCODE -ne 0) { throw 'TaskbarHook.dll failed to build.' }

# --- C# app (WinUI 3) -------------------------------------------------------
# Start from an empty .\out so files from older builds don't linger.
if (Test-Path "$root\out") { Remove-Item "$root\out" -Recurse -Force }
$platform = if ($arch -eq 'arm64') { 'ARM64' } else { 'x64' }
dotnet publish "$root\app\TaskbarStyler.csproj" -c Release -r "win-$arch" -p:Platform=$platform `
    --self-contained false -o "$root\out" --nologo
if ($LASTEXITCODE -ne 0) { throw 'TaskbarStyler.exe failed to build.' }

Write-Host "`nBuilt: $root\out\TaskbarStyler.exe" -ForegroundColor Green
