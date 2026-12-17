# Builds AltF4Meter.exe with the C# compiler that ships with Windows.
$ErrorActionPreference = 'Stop'
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$md = "$env:windir\System32\WinMetadata"

& "$fw\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ `
    "/out:$PSScriptRoot\AltF4Meter.exe" `
    /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    "/r:$fw\System.Runtime.dll" `
    "/r:$md\Windows.Foundation.winmd" "/r:$md\Windows.Graphics.winmd" `
    "/r:$md\Windows.Media.winmd" "/r:$md\Windows.Globalization.winmd" `
    "/r:$md\Windows.Storage.winmd" "/r:$md\Windows.Security.winmd" `
    "$PSScriptRoot\src\AltF4Meter.cs" "$PSScriptRoot\src\Shapes.cs" "$PSScriptRoot\src\Sound.cs"

if ($LASTEXITCODE -ne 0) { throw "Build failed" }
Write-Host "Built $PSScriptRoot\AltF4Meter.exe"
