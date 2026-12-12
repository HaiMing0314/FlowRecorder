[CmdletBinding()]
param([Alias('GameExe')][string]$ProgramExe, [switch]$CompileOnly)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'dist\FlowRecorder.exe'
& "$PSScriptRoot\build.ps1" -IfNeeded
if ($CompileOnly) {
    [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
    return
}
if ($ProgramExe) { & $exe ([IO.Path]::GetFullPath($ProgramExe)) }
else { & $exe }
