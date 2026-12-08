# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Removes what install.ps1 made, for the current user:
#   1. asks a running desk to quit (it puts every folded window back first), and asks it to bring any windows back that it still holds
#   2. removes the Start Menu shortcut, the "Installed apps" entry, the program files, and the start-with-Windows entry if you had turned that on
#   3. keeps your settings, notes, calendar and log unless you ask for them to go (-RemoveUserData, or answer yes when asked)
# It never ends a program from outside: if the desk will not quit, it stops and tells you to use the tray icon.
#
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\uninstall.ps1 -WhatIf
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    # Also delete your settings, notes, calendar, drawer and log.
    [switch]$RemoveUserData,

    # Do not ask anything (the files that are yours are then kept unless -RemoveUserData is given).
    [switch]$Quiet,

    # Used by the script itself: it runs from a copy in the temporary folder so that it can delete the folder it was started from.
    [switch]$FromCopy
)

. (Join-Path $PSScriptRoot '_common.ps1')

$brand = Get-Branding -StartDirectory $PSScriptRoot
Assert-Windows
$exeName = $brand.ExeName + '.exe'
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $brand.ExeName

# ---- which install is this --------------------------------------------------------------------------------------------------------------------------------

$installDirectory = $null
if ((-not $FromCopy) -and (Test-Path -LiteralPath (Join-Path $PSScriptRoot $exeName))) {
    $installDirectory = $PSScriptRoot
} elseif (Test-Path -LiteralPath $uninstallKey) {
    $recorded = (Get-ItemProperty -Path $uninstallKey -Name 'InstallLocation' -ErrorAction SilentlyContinue)
    if ($null -ne $recorded) { $installDirectory = [string]$recorded.InstallLocation }
}
if ((-not $installDirectory) -or (-not (Test-Path -LiteralPath (Join-Path $installDirectory $exeName)))) {
    Write-Note 'No installed copy was found for this user, so there is nothing to remove.'
    exit 0
}
$installDirectory = [System.IO.Path]::GetFullPath($installDirectory).TrimEnd('\')
$installedExe = Join-Path $installDirectory $exeName

Write-Step ('Removing ' + $brand.ProductName + ' from ' + $installDirectory)

# ---- run from a copy, so that the folder can be deleted ---------------------------------------------------------------------------------------------------

if ((-not $FromCopy) -and (-not $WhatIfPreference) -and ([string]::Equals($PSScriptRoot.TrimEnd('\'), $installDirectory, [System.StringComparison]::OrdinalIgnoreCase))) {
    $temporary = Join-Path ([System.IO.Path]::GetTempPath()) ($brand.ExeName + '-uninstall-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temporary | Out-Null
    foreach ($file in @('uninstall.ps1', '_common.ps1', 'Branding.props')) {
        $from = Join-Path $PSScriptRoot $file
        if (Test-Path -LiteralPath $from) { Copy-Item -LiteralPath $from -Destination $temporary -Force }
    }
    $arguments = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', ('"' + (Join-Path $temporary 'uninstall.ps1') + '"'), '-FromCopy')
    if ($RemoveUserData) { $arguments += '-RemoveUserData' }
    if ($Quiet) { $arguments += '-Quiet' }
    $child = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Wait -PassThru -NoNewWindow
    exit $child.ExitCode
}

# ---- 1. the desk goes first -------------------------------------------------------------------------------------------------------------------------------

if ($PSCmdlet.ShouldProcess($installedExe, 'Ask a running desk to quit')) {
    if (-not (Request-DeskQuit -ExePath $installedExe)) {
        throw 'The desk is still running. Use its tray icon, then Quit, and run this again. (Nothing was removed.)'
    }
}
if ($PSCmdlet.ShouldProcess($installedExe, 'Ask the desk program to bring back any windows it still holds')) {
    # does nothing when no windows are waiting; never starts a desk
    Start-Process -FilePath $installedExe -ArgumentList '--restore-windows' -Wait | Out-Null
}

# ---- 2. what the install made -----------------------------------------------------------------------------------------------------------------------------

$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) ($brand.ShortName + '.lnk')
if (Test-Path -LiteralPath $shortcutPath) {
    if ($PSCmdlet.ShouldProcess($shortcutPath, 'Remove the Start Menu shortcut')) {
        Remove-Item -LiteralPath $shortcutPath -Force
        Write-Good 'Start Menu shortcut removed.'
    }
}

# the start-with-Windows entry, but only if it starts this program (never another program's entry that happens to share the name)
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$runValue = $null
if (Test-Path -LiteralPath $runKey) {
    $item = Get-ItemProperty -Path $runKey -Name $brand.StartupValueName -ErrorAction SilentlyContinue
    if ($null -ne $item) { $runValue = [string]$item.($brand.StartupValueName) }
}
if ($runValue -and $runValue.StartsWith('"' + $installedExe + '"', [System.StringComparison]::OrdinalIgnoreCase)) {
    if ($PSCmdlet.ShouldProcess($runKey, 'Remove the start-with-Windows entry')) {
        Remove-ItemProperty -Path $runKey -Name $brand.StartupValueName
        Write-Good 'The start-with-Windows entry removed.'
    }
}

if (Test-Path -LiteralPath $uninstallKey) {
    if ($PSCmdlet.ShouldProcess($uninstallKey, 'Remove the Installed apps entry')) {
        Remove-Item -LiteralPath $uninstallKey -Recurse -Force
        Write-Good 'Installed apps entry removed.'
    }
}

if ($PSCmdlet.ShouldProcess($installDirectory, 'Remove the program files')) {
    Remove-Item -LiteralPath $installDirectory -Recurse -Force
    Write-Good 'Program files removed.'
}

# ---- 3. what is yours -------------------------------------------------------------------------------------------------------------------------------------

$userData = Join-Path $env:LOCALAPPDATA $brand.DataFolder
if (Test-Path -LiteralPath $userData) {
    $delete = [bool]$RemoveUserData
    if ((-not $delete) -and (-not $Quiet)) {
        $answer = Read-Host ('Also delete your settings, notes, calendar, drawer and log in ' + $userData + '? (y/N)')
        $delete = ($answer -match '^(y|yes)$')
    }
    if ($delete) {
        if ($PSCmdlet.ShouldProcess($userData, 'Delete your settings, notes, calendar, drawer and log')) {
            Remove-Item -LiteralPath $userData -Recurse -Force
            Write-Good 'Your settings and notes were deleted.'
        }
    } else {
        Write-Note ('Your settings, notes and log were kept in ' + $userData + '. Delete that folder yourself if you want them gone.')
    }
}

Write-Step 'Done'
