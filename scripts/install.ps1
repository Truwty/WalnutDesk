# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Installs the desk for the current user only. Nothing here needs administrator rights, and nothing outside your own profile is changed:
#   * the program files go to  %LOCALAPPDATA%\Programs\<name>   (or the folder you give with -InstallDirectory)
#   * a Start Menu shortcut goes in your own Start Menu
#   * an entry goes under HKEY_CURRENT_USER so that Windows "Installed apps" can list and remove it
# It does not replace the Windows shell, does not touch the logon screen, does not turn on "start with Windows" (that is a choice in the desk's own Settings), and
# does not change security settings. Your settings and notes are kept separately (%LOCALAPPDATA%\<name>) and are never touched by an install.
#
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\install.ps1 -WhatIf       # shows what it would do
#
# (-ExecutionPolicy Bypass applies to this one run only; the setting on your computer is not changed.)
[CmdletBinding(SupportsShouldProcess = $true)]
param(
    # Where the program files are now. Default: the "app" folder beside this script, or the output of publish.ps1.
    [string]$SourceDirectory = '',

    # Where to put them. Default: %LOCALAPPDATA%\Programs\<name>
    [string]$InstallDirectory = '',

    [switch]$NoStartMenuShortcut,

    # Start the desk when the install has finished.
    [switch]$Launch
)

. (Join-Path $PSScriptRoot '_common.ps1')

$brand = Get-Branding -StartDirectory $PSScriptRoot
Assert-Windows
$exeName = $brand.ExeName + '.exe'

Write-Step ('Installing ' + $brand.ProductName + ' ' + $brand.Version + ' for ' + $env:USERNAME)

# ---- where from -------------------------------------------------------------------------------------------------------------------------------------------

if (-not $SourceDirectory) {
    $beside = Join-Path $PSScriptRoot 'app'
    $published = Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts\publish\win-x64'
    if (Test-Path -LiteralPath $beside) { $SourceDirectory = $beside }
    elseif (Test-Path -LiteralPath $published) { $SourceDirectory = $published }
    else { throw 'The program files were not found. Run publish.ps1 first, or run this script from the unpacked setup folder.' }
}
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (-not (Test-Path -LiteralPath (Join-Path $SourceDirectory $exeName))) {
    throw ($exeName + ' is not in ' + $SourceDirectory)
}

# ---- where to ---------------------------------------------------------------------------------------------------------------------------------------------

if (-not $InstallDirectory) {
    $InstallDirectory = Join-Path $env:LOCALAPPDATA ('Programs\' + $brand.DataFolder)
}
$InstallDirectory = [System.IO.Path]::GetFullPath($InstallDirectory).TrimEnd('\')
$sourceFull = [System.IO.Path]::GetFullPath($SourceDirectory).TrimEnd('\')

# The old contents of the install folder are replaced, so the folder must be one that is safe to replace: not a place that holds other things.
$unsafe = @(
    [System.IO.Path]::GetPathRoot($InstallDirectory).TrimEnd('\'),
    $env:USERPROFILE,
    $env:LOCALAPPDATA,
    $env:APPDATA,
    [Environment]::GetFolderPath('Desktop'),
    [Environment]::GetFolderPath('MyDocuments'),
    $env:SystemRoot,
    $env:ProgramFiles
)
foreach ($place in $unsafe) {
    if ($place -and [string]::Equals($InstallDirectory, $place.TrimEnd('\'), [System.StringComparison]::OrdinalIgnoreCase)) {
        throw ('Refusing to install into ' + $InstallDirectory + ': it holds other things. Choose a folder of its own.')
    }
}
if ($InstallDirectory.StartsWith($sourceFull + '\', [System.StringComparison]::OrdinalIgnoreCase) -or $sourceFull.StartsWith($InstallDirectory + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    throw 'The install folder and the folder the files come from must not lie inside one another.'
}
if (Test-Path -LiteralPath $InstallDirectory) {
    $existing = @(Get-ChildItem -LiteralPath $InstallDirectory -Force -ErrorAction SilentlyContinue)
    $isEarlierInstall = Test-Path -LiteralPath (Join-Path $InstallDirectory $exeName)
    if (($existing.Count -gt 0) -and (-not $isEarlierInstall)) {
        throw ($InstallDirectory + ' already holds files that are not an earlier install of this program. Choose another folder, or an empty one.')
    }
}

Write-Note ('From ' + $sourceFull)
Write-Note ('To   ' + $InstallDirectory)

# ---- an earlier copy that is running must end first (never ended from outside) --------------------------------------------------------------------------------

$installedExe = Join-Path $InstallDirectory $exeName
if (Test-Path -LiteralPath $installedExe) {
    if ($PSCmdlet.ShouldProcess($installedExe, 'Ask a running desk to quit')) {
        if (-not (Request-DeskQuit -ExePath $installedExe)) {
            throw 'The desk is still running. Use its tray icon, then Quit, and run this again. (Nothing was changed.)'
        }
    }
}

# ---- the files --------------------------------------------------------------------------------------------------------------------------------------------

$staging = $InstallDirectory + '.new'
$previous = $InstallDirectory + '.old'

if ($PSCmdlet.ShouldProcess($InstallDirectory, 'Copy the program files')) {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
    if (Test-Path -LiteralPath $previous) { Remove-Item -LiteralPath $previous -Recurse -Force }
    New-Item -ItemType Directory -Path $staging | Out-Null
    Copy-Item -Path (Join-Path $sourceFull '*') -Destination $staging -Recurse -Force

    # the files the uninstaller needs, so that it still works when the setup folder has been deleted
    foreach ($helper in @('uninstall.ps1', '_common.ps1')) {
        $from = Join-Path $PSScriptRoot $helper
        if (Test-Path -LiteralPath $from) { Copy-Item -LiteralPath $from -Destination $staging -Force }
    }
    $propsFrom = @((Join-Path $PSScriptRoot 'Branding.props'), (Join-Path (Split-Path -Parent $PSScriptRoot) 'Branding.props')) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if ($propsFrom) { Copy-Item -LiteralPath $propsFrom -Destination (Join-Path $staging 'Branding.props') -Force }

    $movedAway = $false
    try {
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $InstallDirectory) | Out-Null
        if (Test-Path -LiteralPath $InstallDirectory) {
            Move-Item -LiteralPath $InstallDirectory -Destination $previous
            $movedAway = $true
        }
        Move-Item -LiteralPath $staging -Destination $InstallDirectory
    } catch {
        if ($movedAway -and (-not (Test-Path -LiteralPath $InstallDirectory)) -and (Test-Path -LiteralPath $previous)) {
            Move-Item -LiteralPath $previous -Destination $InstallDirectory
        }
        throw
    }
    if (Test-Path -LiteralPath $previous) { Remove-Item -LiteralPath $previous -Recurse -Force }
    Write-Good ('Program files are in ' + $InstallDirectory)
}

# ---- the Start Menu shortcut ----------------------------------------------------------------------------------------------------------------------------

$shortcutPath = Join-Path ([Environment]::GetFolderPath('Programs')) ($brand.ShortName + '.lnk')
if (-not $NoStartMenuShortcut) {
    if ($PSCmdlet.ShouldProcess($shortcutPath, 'Create the Start Menu shortcut')) {
        $shell = New-Object -ComObject WScript.Shell
        $link = $shell.CreateShortcut($shortcutPath)
        $link.TargetPath = $installedExe
        $link.WorkingDirectory = $InstallDirectory
        $link.IconLocation = $installedExe + ',0'
        $link.Description = $brand.ProductName
        $link.Save()
        Write-Good ('Start Menu shortcut: ' + $shortcutPath)
    }
}

# ---- the entry in "Installed apps" (this user only) -------------------------------------------------------------------------------------------------

$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\' + $brand.ExeName
if ($PSCmdlet.ShouldProcess($uninstallKey, 'Add the entry to Installed apps')) {
    $sizeBytes = (Get-ChildItem -LiteralPath $InstallDirectory -Recurse -File | Measure-Object -Property Length -Sum).Sum
    $uninstallCommand = 'powershell.exe -NoProfile -ExecutionPolicy Bypass -File "' + (Join-Path $InstallDirectory 'uninstall.ps1') + '"'
    New-Item -Path $uninstallKey -Force | Out-Null
    Set-ItemProperty -Path $uninstallKey -Name 'DisplayName' -Value $brand.ProductName
    Set-ItemProperty -Path $uninstallKey -Name 'DisplayVersion' -Value $brand.Version
    Set-ItemProperty -Path $uninstallKey -Name 'Publisher' -Value $brand.Company
    Set-ItemProperty -Path $uninstallKey -Name 'InstallLocation' -Value $InstallDirectory
    Set-ItemProperty -Path $uninstallKey -Name 'DisplayIcon' -Value $installedExe
    Set-ItemProperty -Path $uninstallKey -Name 'UninstallString' -Value $uninstallCommand
    Set-ItemProperty -Path $uninstallKey -Name 'InstallDate' -Value (Get-Date -Format 'yyyyMMdd')
    Set-ItemProperty -Path $uninstallKey -Name 'EstimatedSize' -Value ([int]($sizeBytes / 1KB)) -Type DWord
    Set-ItemProperty -Path $uninstallKey -Name 'NoModify' -Value 1 -Type DWord
    Set-ItemProperty -Path $uninstallKey -Name 'NoRepair' -Value 1 -Type DWord
    Write-Good 'Listed under Settings, Apps, Installed apps.'
}

# ---- done -------------------------------------------------------------------------------------------------------------------------------------------------

Write-Step 'Done'
Write-Note ('Your settings, notes and log are kept in ' + (Join-Path $env:LOCALAPPDATA $brand.DataFolder) + ' and are not touched by installing or updating.')
Write-Note 'The desk does not start with Windows unless you turn that on yourself: Settings, then Startup.'
Write-Note 'To go back to the ordinary desktop at any time: the tray icon, then Quit.'
if ($Launch -and (-not $WhatIfPreference)) {
    Start-Process -FilePath $installedExe
}
