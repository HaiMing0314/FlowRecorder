[CmdletBinding()]
param([switch]$Package, [switch]$IfNeeded)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (!(Test-Path $compiler)) { $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
if (!(Test-Path $compiler)) { throw 'Install .NET Framework 4.8 and run Windows PowerShell 5.1.' }
$out = Join-Path $PSScriptRoot 'dist'
[void][IO.Directory]::CreateDirectory($out)
$exe = Join-Path $out 'FlowRecorder.exe'
$sources = @(Get-ChildItem "$PSScriptRoot\src\*.cs" -File | Sort-Object Name | ForEach-Object FullName)
$inputs = @($sources) + @("$PSScriptRoot\assets\FlowRecorder.ico", $PSCommandPath)
if ($IfNeeded -and (Test-Path -LiteralPath $exe) -and !$Package) {
    $previous = (Get-Item -LiteralPath $exe).LastWriteTimeUtc
    if (!(Get-Item -LiteralPath $inputs | Where-Object { $_.LastWriteTimeUtc -gt $previous })) { return }
}
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /warn:4 /warnaserror+ "/out:$exe" "/win32icon:$PSScriptRoot\assets\FlowRecorder.ico" /reference:System.dll,System.Core.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll $sources
if ($LASTEXITCODE) { throw "C# compiler exited with $LASTEXITCODE" }
if ($Package) {
    $archive = Join-Path $out 'FlowRecorder-Windows.zip'
    Add-Type -AssemblyName System.IO.Compression,System.IO.Compression.FileSystem
    $entries = @('README.md','README_EN.md','功能说明.md','分享指南.md','docs/PUBLISH.md','docs/tour.gif',
        'docs/panel.png','docs/task.png','docs/editor.png','docs/check.png','assets/banner.png')
    $stream = [IO.File]::Create($archive)
    try {
        $zip = [IO.Compression.ZipArchive]::new($stream, [IO.Compression.ZipArchiveMode]::Create)
        try {
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $exe, 'FlowRecorder.exe')
            foreach ($name in $entries) {
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $PSScriptRoot $name), $name)
            }
        } finally { $zip.Dispose() }
    } finally { $stream.Dispose() }
    $exe,$archive | ForEach-Object { (Get-FileHash -Algorithm SHA256 $_).Hash.ToLowerInvariant() + '  ' + [IO.Path]::GetFileName($_) } |
        Set-Content (Join-Path $out 'SHA256SUMS.txt') -Encoding ascii
}
