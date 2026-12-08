# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Runs the automated tests: the three test projects, with xUnit. They need no display and change nothing outside their own temporary folders.
#
#     powershell -NoProfile -File .\scripts\test.ps1
#     powershell -NoProfile -File .\scripts\test.ps1 -Filter "FullyQualifiedName~Quality"
#
# (The real-desktop acceptance walk is a separate script, acceptance.ps1, because it needs a person at the screen.)
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # A dotnet test filter expression, for running part of the tests.
    [string]$Filter = '',

    # Test what is already built.
    [switch]$NoBuild,

    [string]$ResultsDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\test-results')
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
Write-Step 'Checking the machine'
Assert-Windows
$sdk = Assert-DotNetSdk -RepositoryRoot $repositoryRoot
Write-Good ('.NET SDK ' + $sdk)

$projects = @(
    'tests\WalnutDesk.Core.Tests',
    'tests\WalnutDesk.Integration.Tests',
    'tests\WalnutDesk.WindowsInterop.Tests'
)

New-Item -ItemType Directory -Force -Path $ResultsDirectory | Out-Null
$failed = @()
foreach ($project in $projects) {
    $folder = Join-Path $repositoryRoot $project
    $name = Split-Path -Leaf $folder
    Write-Step ('Testing ' + $name)
    $arguments = @('test', $folder, '--configuration', $Configuration, '--nologo', '--logger', ('trx;LogFileName=' + $name + '.trx'), '--results-directory', $ResultsDirectory)
    if ($NoBuild) { $arguments += '--no-build' }
    if ($Filter) { $arguments += @('--filter', $Filter) }
    Write-Note ('dotnet ' + ($arguments -join ' '))
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) {
        $failed += $name
        Write-Bad ($name + ' has failing tests (exit code ' + $LASTEXITCODE + ')')
    } else {
        Write-Good ($name + ' passed')
    }
}

Write-Step 'Summary'
Write-Note ('Results are in ' + $ResultsDirectory)
if ($failed.Count -gt 0) {
    Write-Bad ('Failed: ' + ($failed -join ', '))
    exit 1
}
Write-Good 'All test projects passed.'
