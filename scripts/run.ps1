# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Starts the program from the build folder. Handy while developing: with -DataDirectory the desk keeps its settings, notes and log in that folder, so a trial run
# never touches your own.
#
#     powershell -NoProfile -File .\scripts\run.ps1 -Build
#     powershell -NoProfile -File .\scripts\run.ps1 -DataDirectory C:\Temp\desk-trial --show
#
# Anything after the named options goes to the program (see the program's --help).
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    # Build first.
    [switch]$Build,

    # Keep everything in this folder (passed to the program as --data).
    [string]$DataDirectory = '',

    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ProgramArguments = @()
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$brand = Get-Branding -StartDirectory $repositoryRoot
Assert-Windows

if ($Build) {
    & (Join-Path $PSScriptRoot 'build.ps1') -Configuration $Configuration
    if ($LASTEXITCODE -ne 0) { throw 'The build failed.' }
}

$binFolder = Join-Path $repositoryRoot 'src\WalnutDesk.App\bin'
$exe = $null
if (Test-Path -LiteralPath $binFolder) {
    $exe = Get-ChildItem -LiteralPath $binFolder -Recurse -Filter ($brand.ExeName + '.exe') -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -like ('*\' + $Configuration + '\*') } |
        Sort-Object LastWriteTime -Descending |
        Select-Object -First 1
}
if ($null -eq $exe) { throw ('The ' + $Configuration + ' build of the program was not found. Run build.ps1 first, or add -Build.') }

$arguments = @()
if ($DataDirectory) {
    $arguments += '--data'
    $arguments += ('"' + [System.IO.Path]::GetFullPath($DataDirectory) + '"')
}
foreach ($argument in $ProgramArguments) { $arguments += $argument }

Write-Step ('Starting ' + $exe.FullName)
if ($arguments.Count -gt 0) { Write-Note ('with ' + ($arguments -join ' ')) }
if ($arguments.Count -gt 0) {
    Start-Process -FilePath $exe.FullName -ArgumentList $arguments
} else {
    Start-Process -FilePath $exe.FullName
}
Write-Note 'The desk runs on its own. To end it: its tray icon, then Quit (or run this program again with --quit).'
