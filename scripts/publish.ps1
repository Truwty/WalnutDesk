# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Publishes the program into a folder that can be copied to another computer: the program, its libraries and (by default) the .NET runtime, so the other computer
# needs nothing installed.
#
#     powershell -NoProfile -File .\scripts\publish.ps1                      # self-contained, Windows on x64
#     powershell -NoProfile -File .\scripts\publish.ps1 -Runtime win-arm64 -FrameworkDependent
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    # Leave the .NET runtime out (much smaller; the other computer needs the .NET 10 runtime, and the Desktop Runtime includes it).
    [switch]$FrameworkDependent,

    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\publish')
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$brand = Get-Branding -StartDirectory $repositoryRoot

Write-Step ('Publishing ' + $brand.ProductName + ' ' + $brand.Version + ' for ' + $Runtime)
Assert-Windows
$sdk = Assert-DotNetSdk -RepositoryRoot $repositoryRoot
Write-Good ('.NET SDK ' + $sdk)

$project = Join-Path $repositoryRoot 'src\WalnutDesk.App\WalnutDesk.App.csproj'
if (-not (Test-Path -LiteralPath $project)) { throw ('The program project was not found: ' + $project) }

$target = Join-Path $OutputDirectory $Runtime
if (Test-Path -LiteralPath $target) {
    Write-Note ('Replacing the earlier publish in ' + $target)
    Remove-Item -LiteralPath $target -Recurse -Force
}

$selfContained = 'true'
if ($FrameworkDependent) { $selfContained = 'false' }

Invoke-DotNet -Arguments @(
    'publish', $project,
    '--configuration', 'Release',
    '--runtime', $Runtime,
    '--self-contained', $selfContained,
    '--output', $target,
    '--nologo',
    '-p:PublishSingleFile=false',
    '-p:DebugType=None',
    '-p:DebugSymbols=false'
)

$exe = Join-Path $target ($brand.ExeName + '.exe')
if (-not (Test-Path -LiteralPath $exe)) { throw ('The publish finished but ' + $exe + ' is not there.') }

# what the installer scripts read their names from
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'Branding.props') -Destination (Join-Path $target 'Branding.props') -Force

$size = (Get-ChildItem -LiteralPath $target -Recurse -File | Measure-Object -Property Length -Sum).Sum
Write-Step 'Done'
Write-Good ('Published to ' + $target + ' (' + [math]::Round($size / 1MB, 1) + ' MB)')
if ($FrameworkDependent) { Write-Note 'Framework-dependent: the other computer needs the .NET 10 runtime (the Desktop Runtime includes it).' }
