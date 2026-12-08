# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Builds the files you can hand to someone: publishes the program (publish.ps1), then makes
#   * <name>-<version>-<runtime>-portable.zip   unpack anywhere and run; keeps its settings beside itself (the file portable.flag turns that on)
#   * <name>-<version>-<runtime>-setup.zip      unpack, then run install.cmd (a per-user install, no administrator rights); uninstall.ps1 undoes it
#   * <name>-<version>-setup.exe                only when Inno Setup 6 is installed on this computer (installer\*.iss); skipped otherwise
#   * SHA256SUMS.txt                            checksums of the files above
#
#     powershell -NoProfile -File .\scripts\package.ps1
#     powershell -NoProfile -File .\scripts\package.ps1 -SkipPublish        # use the folder publish.ps1 made earlier
#
# What was and was not made is printed at the end. Nothing is signed: Windows will show its "unknown publisher" warning for these files.
[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string]$Runtime = 'win-x64',

    [switch]$FrameworkDependent,

    # Use the folder an earlier publish.ps1 made.
    [switch]$SkipPublish,

    # Do not look for Inno Setup.
    [switch]$SkipSetupExe,

    [string]$OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\package')
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$brand = Get-Branding -StartDirectory $repositoryRoot
Assert-Windows

$publishRoot = Join-Path $repositoryRoot 'artifacts\publish'
$published = Join-Path $publishRoot $Runtime

if (-not $SkipPublish) {
    $publishArguments = @{ Runtime = $Runtime; OutputDirectory = $publishRoot }
    if ($FrameworkDependent) { $publishArguments['FrameworkDependent'] = $true }
    & (Join-Path $PSScriptRoot 'publish.ps1') @publishArguments
}
if (-not (Test-Path -LiteralPath (Join-Path $published ($brand.ExeName + '.exe')))) {
    throw ('There is no published program in ' + $published + '. Run publish.ps1 first.')
}

Write-Step ('Packaging ' + $brand.ProductName + ' ' + $brand.Version + ' (' + $Runtime + ')')
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$stage = Join-Path $OutputDirectory 'stage'
if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
New-Item -ItemType Directory -Path $stage | Out-Null

# the text that goes with every package (only what exists): the licences (DEsk's own licence word for word is in LICENSES), the guides, and the README with the pictures and
# videos it shows. They are laid out as in the repository, so that the links between them lead somewhere.
$documents = @('LICENSE', 'NOTICE.md', 'LICENSES', 'README.md', 'docs\INSTALLATION.md', 'docs\TROUBLESHOOTING.md', 'docs\WINDOWS_LIMITATIONS.md', 'docs\media')

function Add-Documents {
    param([string]$Folder)
    foreach ($relative in $documents) {
        $from = Join-Path $repositoryRoot $relative
        if (-not (Test-Path -LiteralPath $from)) { continue }
        $to = Join-Path $Folder $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $to) | Out-Null
        Copy-Item -LiteralPath $from -Destination $to -Recurse -Force
    }
}

$base = $brand.ExeName + '-' + $brand.Version + '-' + $Runtime
$made = @()

# ---- the portable zip ----------------------------------------------------------------------------------------------------------------------------------

$portableFolder = Join-Path $stage ($base + '-portable')
New-Item -ItemType Directory -Path $portableFolder | Out-Null
Copy-Item -Path (Join-Path $published '*') -Destination $portableFolder -Recurse -Force
Add-Documents -Folder $portableFolder
New-Item -ItemType File -Path (Join-Path $portableFolder 'portable.flag') -Force | Out-Null
$portableZip = Join-Path $OutputDirectory ($base + '-portable.zip')
if (Test-Path -LiteralPath $portableZip) { Remove-Item -LiteralPath $portableZip -Force }
Compress-Archive -Path $portableFolder -DestinationPath $portableZip
Write-Good ('Portable zip: ' + $portableZip)
$made += $portableZip

# ---- the per-user setup zip ----------------------------------------------------------------------------------------------------------------------------

$setupFolder = Join-Path $stage ($base + '-setup')
New-Item -ItemType Directory -Path $setupFolder | Out-Null
Copy-Item -Path $published -Destination (Join-Path $setupFolder 'app') -Recurse -Force
foreach ($file in @('install.ps1', 'uninstall.ps1', 'install.cmd', '_common.ps1')) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $setupFolder -Force
}
Copy-Item -LiteralPath (Join-Path $repositoryRoot 'Branding.props') -Destination $setupFolder -Force
Add-Documents -Folder $setupFolder
$setupZip = Join-Path $OutputDirectory ($base + '-setup.zip')
if (Test-Path -LiteralPath $setupZip) { Remove-Item -LiteralPath $setupZip -Force }
Compress-Archive -Path $setupFolder -DestinationPath $setupZip
Write-Good ('Setup zip: ' + $setupZip)
$made += $setupZip

# ---- the setup program, when Inno Setup is installed ---------------------------------------------------------------------------------------------------

$notMade = @()
$definition = Join-Path $repositoryRoot 'installer\WalnutDesk.iss'
if ($SkipSetupExe) {
    $notMade += 'setup.exe (skipped on request)'
} else {
    $compiler = $null
    $command = Get-Command 'ISCC.exe' -ErrorAction SilentlyContinue
    if ($null -ne $command) { $compiler = $command.Source }
    foreach ($candidate in @((Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'), (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'), (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'))) {
        if ((-not $compiler) -and $candidate -and (Test-Path -LiteralPath $candidate)) { $compiler = $candidate }
    }
    if ((-not $compiler) -or (-not (Test-Path -LiteralPath $definition))) {
        $notMade += 'setup.exe (Inno Setup 6 was not found on this computer, so no setup program was built)'
    } else {
        Write-Note ('Compiling ' + $definition + ' with ' + $compiler)
        $iscc = @(
            ('/DProductName=' + $brand.ProductName),
            ('/DShortName=' + $brand.ShortName),
            ('/DExeName=' + $brand.ExeName),
            ('/DAppVersion=' + $brand.Version),
            ('/DAppId=' + $brand.AppId),
            ('/DCompany=' + $brand.Company),
            ('/DStartupValueName=' + $brand.StartupValueName),
            ('/DSourceDir=' + $published),
            ('/DRepositoryRoot=' + $repositoryRoot),
            ('/O' + $OutputDirectory),
            ('/F' + $brand.ExeName + '-' + $brand.Version + '-' + $Runtime + '-setup'),
            $definition
        )
        & $compiler @iscc
        if ($LASTEXITCODE -ne 0) { throw ('Inno Setup failed with exit code ' + $LASTEXITCODE) }
        $exe = Join-Path $OutputDirectory ($brand.ExeName + '-' + $brand.Version + '-' + $Runtime + '-setup.exe')
        if (Test-Path -LiteralPath $exe) { Write-Good ('Setup program: ' + $exe); $made += $exe }
    }
}

# ---- checksums and the report ----------------------------------------------------------------------------------------------------------------------

Remove-Item -LiteralPath $stage -Recurse -Force
$sums = Join-Path $OutputDirectory 'SHA256SUMS.txt'
$lines = @()
foreach ($file in $made) {
    $hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines += ($hash + '  ' + (Split-Path -Leaf $file))
}
Set-Content -LiteralPath $sums -Value $lines -Encoding ASCII

Write-Step 'Done'
foreach ($file in $made) { Write-Good $file }
Write-Good $sums
foreach ($text in $notMade) { Write-Note ('Not made: ' + $text) }
Write-Note 'None of these files is signed. Nothing here says the packages have been tried on another computer: do that before handing them on (docs\TESTING.md has the checklist).'
