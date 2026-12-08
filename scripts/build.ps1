# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Checks the machine, restores the packages and builds the whole solution (the program, its libraries and the tests).
#
#     powershell -NoProfile -File .\scripts\build.ps1                 # a Release build
#     powershell -NoProfile -File .\scripts\build.ps1 -Configuration Debug -Clean
#
# Warnings in the program's own code are errors (see Directory.Build.props), so a build that finishes is a build without them.
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # Build again from nothing.
    [switch]$Clean,

    # Skip the package restore (when it has been done and the machine is offline).
    [switch]$NoRestore
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$brand = Get-Branding -StartDirectory $repositoryRoot

Write-Step ('Checking the machine for ' + $brand.ProductName + ' ' + $brand.Version)
Assert-Windows
$sdk = Assert-DotNetSdk -RepositoryRoot $repositoryRoot
Write-Good ('Windows build ' + [Environment]::OSVersion.Version.Build + ', .NET SDK ' + $sdk)

$solution = Join-Path $repositoryRoot 'WalnutDesk.sln'
if (-not (Test-Path -LiteralPath $solution)) { throw ('The solution was not found: ' + $solution) }

if ($Clean) {
    Write-Step 'Cleaning'
    Invoke-DotNet -Arguments @('clean', $solution, '--configuration', $Configuration, '--nologo', '--verbosity', 'minimal')
}

if (-not $NoRestore) {
    Write-Step 'Restoring packages'
    Invoke-DotNet -Arguments @('restore', $solution, '--nologo')
}

Write-Step ('Building (' + $Configuration + ')')
Invoke-DotNet -Arguments @('build', $solution, '--configuration', $Configuration, '--no-restore', '--nologo', '--verbosity', 'minimal')

$app = Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'src\WalnutDesk.App\bin') -Recurse -Filter ($brand.ExeName + '.exe') -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -like ('*\' + $Configuration + '\*') } |
    Sort-Object LastWriteTime -Descending |
    Select-Object -First 1
Write-Step 'Done'
if ($null -ne $app) { Write-Good ('The program is ' + $app.FullName) } else { Write-Note 'The build finished, but the program file was not found where it was expected.' }
