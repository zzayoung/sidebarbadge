$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$assemblyRoot = Join-Path $env:WINDIR 'Microsoft.NET\assembly\GAC_MSIL'
$refs = foreach ($name in 'UIAutomationClient', 'UIAutomationTypes', 'WindowsBase') {
    $dll = Get-ChildItem -LiteralPath (Join-Path $assemblyRoot $name) -Filter "$name.dll" -Recurse |
        Select-Object -First 1
    if (!$dll) { throw "Cannot find the Windows .NET Framework assembly $name." }
    "/reference:$($dll.FullName)"
}
$compiler = Join-Path $framework 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw 'The 64-bit Windows .NET Framework compiler is required.' }
$sources = Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File
$manifest = Join-Path $PSScriptRoot 'src\WorkbuddyOverlay.manifest'
$icon = Join-Path $PSScriptRoot 'src\SidebarBadge.ico'
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$output = Join-Path $dist 'SidebarBadge.exe'
& $compiler /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ /warnaserror+ "/win32manifest:$manifest" "/win32icon:$icon" "/out:$output" /r:System.Windows.Forms.dll /r:System.Drawing.dll @refs $sources.FullName
if ($LASTEXITCODE -ne 0) { throw "The compiler exited with code $LASTEXITCODE." }
Get-Item -LiteralPath $output
