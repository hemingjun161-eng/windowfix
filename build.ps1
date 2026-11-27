#requires -Version 5.1
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
if (-not (Test-Path $csc)) { throw "csc.exe not found at $csc" }

function Invoke-Csc([string[]]$cscArgs) {
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { throw "csc failed with exit code $LASTEXITCODE" }
}

# 1) icon -------------------------------------------------------------
$icon = Join-Path $root 'app.ico'
$iconGen = Join-Path $root 'tools\IconGen.exe'
Invoke-Csc @('/nologo', '/target:exe', '/platform:anycpu', '/optimize+', "/out:$iconGen",
             '/r:System.Drawing.dll', (Join-Path $root 'tools\IconGen.cs'))
& $iconGen $icon (Join-Path $root 'icon-preview.png')
if ($LASTEXITCODE -ne 0) { throw 'icon generation failed' }

# 2) main program -----------------------------------------------------
$srcs = Get-ChildItem (Join-Path $root 'src\*.cs') | Sort-Object Name | ForEach-Object { $_.FullName }
$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll') |
        ForEach-Object { Join-Path $fw $_ }
$out = Join-Path $root 'WindowFix.exe'
$manifest = Join-Path $root 'app.manifest'

$cscArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu',
    '/optimize+',
    '/debug-',
    '/codepage:65001',
    '/warn:4',
    "/win32icon:$icon",
    "/win32manifest:$manifest",
    "/out:$out"
)
foreach ($r in $refs) { $cscArgs += "/r:$r" }
$cscArgs += $srcs
Invoke-Csc $cscArgs

Copy-Item (Join-Path $root 'app.config') (Join-Path $root 'WindowFix.exe.config') -Force

$info = Get-Item $out
"BUILD OK: $($info.FullName)  $([math]::Round($info.Length / 1024, 1)) KB"
