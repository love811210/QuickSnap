# Builds QuickSnap with the C# compiler that ships with Windows. Nothing to install.
#   .\build.ps1           -> dist\QuickSnap.exe
#   .\build.ps1 -Tests    -> tests\bin\Tests.exe
param([switch]$Tests)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:WINDIR\System32\WinMetadata"
$refs = @('System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll','System.Xaml.dll','System.Net.Http.dll','System.Web.Extensions.dll',
  'System.Runtime.dll','System.Threading.Tasks.dll','System.IO.dll','System.ObjectModel.dll',
  'System.Runtime.WindowsRuntime.dll','System.Runtime.InteropServices.WindowsRuntime.dll',
  'WPF\PresentationCore.dll','WPF\PresentationFramework.dll','WPF\WindowsBase.dll') | ForEach-Object { "$fx\$_" }
$refs += 'Foundation','Graphics','Media','Globalization','Storage','Security' | ForEach-Object { "$md\Windows.$_.winmd" }

$src = @(Get-ChildItem "$root\src\*.cs" | ForEach-Object FullName)
$opt = @('/nologo','/codepage:65001','/optimize+','/unsafe','/platform:x64','/warn:3','/nowarn:1701,1702',"/win32manifest:$root\app.manifest")
if ($Tests) {
  $src += Get-ChildItem "$root\tests\*.cs" | ForEach-Object FullName
  $out = "$root\tests\bin\Tests.exe"; $opt += '/target:exe','/main:QuickSnap.Tests'
} else {
  $out = "$root\dist\QuickSnap.exe"; $opt += '/target:winexe','/main:QuickSnap.App'
  if (Test-Path "$root\app.ico") { $opt += "/win32icon:$root\app.ico" }
}
# Compile elsewhere first, so that a failed build leaves the working program alone.
$tmp = Join-Path ([IO.Path]::GetTempPath()) "QuickSnap-build-$PID"
New-Item -ItemType Directory -Force (Split-Path $out), $tmp | Out-Null
try {
  $new = Join-Path $tmp (Split-Path $out -Leaf)
  & "$fx\csc.exe" @opt "/out:$new" ($refs | ForEach-Object { "/r:$_" }) $src
  if ($LASTEXITCODE) { throw "編譯失敗" }
  try { Copy-Item $new $out -Force }
  catch {
    # A running exe can be renamed but not overwritten; the new version deletes the old one when it starts.
    Move-Item $out ($out -replace '\.exe$', '.old.exe') -Force
    Copy-Item $new $out
  }
} finally { Remove-Item $tmp -Recurse -Force }
"OK $out $([math]::Round((Get-Item $out).Length/1KB)) KB"
