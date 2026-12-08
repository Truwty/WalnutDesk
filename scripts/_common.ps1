# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# Shared helpers for the scripts in this folder. Each script dot-sources this file:
#     . (Join-Path $PSScriptRoot '_common.ps1')
# Nothing here changes anything on the computer by itself.

Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

function Write-Step {
    param([Parameter(Mandatory = $true)][string]$Text)
    Write-Host ''
    Write-Host ('== ' + $Text) -ForegroundColor Cyan
}

function Write-Note {
    param([Parameter(Mandatory = $true)][string]$Text)
    Write-Host ('   ' + $Text)
}

function Write-Good {
    param([Parameter(Mandatory = $true)][string]$Text)
    Write-Host ('   ok  ' + $Text) -ForegroundColor Green
}

function Write-Bad {
    param([Parameter(Mandatory = $true)][string]$Text)
    Write-Host ('   FAIL ' + $Text) -ForegroundColor Red
}

function Get-Branding {
    <#
        Reads Branding.props, the one place the product's names are kept. It is looked for in the folder given and in the folder above it (the repository root
        is above scripts\, and an installed copy keeps a copy of the file beside its scripts).
    #>
    param([Parameter(Mandatory = $true)][string]$StartDirectory)

    $candidates = @(
        (Join-Path $StartDirectory 'Branding.props'),
        (Join-Path (Split-Path -Parent $StartDirectory) 'Branding.props')
    )
    $path = $null
    foreach ($candidate in $candidates) {
        if (Test-Path -LiteralPath $candidate) { $path = $candidate; break }
    }
    if ($null -eq $path) {
        throw ('Branding.props was not found. Looked in: ' + ($candidates -join '; '))
    }

    $xml = New-Object System.Xml.XmlDocument
    $xml.Load($path)

    $read = {
        param([string]$Name)
        $node = $xml.SelectSingleNode('//' + $Name)
        if (($null -eq $node) -or [string]::IsNullOrWhiteSpace($node.InnerText)) {
            throw ('Branding.props has no value for ' + $Name)
        }
        return $node.InnerText.Trim()
    }

    $shortName = & $read 'BrandShortName'
    return [pscustomobject]@{
        ProductName      = (& $read 'BrandProductName')
        ShortName        = $shortName
        ExeName          = (& $read 'BrandExeName')
        DataFolder       = (& $read 'BrandDataFolder')
        Version          = (& $read 'BrandVersion')
        AppId            = (& $read 'BrandAppId')
        Company          = (& $read 'BrandCompany')
        # the same rule the program uses for the name of its start-up value (Branding.StartupValueName)
        StartupValueName = ($shortName -replace ' ', '')
    }
}

function Assert-Windows {
    if ($env:OS -ne 'Windows_NT') {
        throw 'This script is for Windows. On another system the code can be compiled, but the desk itself only runs on Windows.'
    }
    $build = [Environment]::OSVersion.Version.Build
    if ($build -lt 17763) {
        throw ('Windows 10 version 1809 (build 17763) or newer is needed. This is build ' + $build + '. Windows 11 is what the desk is made for.')
    }
}

function Assert-DotNetSdk {
    <# Checks that a .NET SDK at least as new as global.json asks for is on the path. Installs nothing. #>
    param([Parameter(Mandatory = $true)][string]$RepositoryRoot)

    $command = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($null -eq $command) {
        throw 'The .NET SDK was not found. Install the .NET 10 SDK (https://dotnet.microsoft.com/download) and open a new terminal.'
    }
    $wanted = $null
    $globalJson = Join-Path $RepositoryRoot 'global.json'
    if (Test-Path -LiteralPath $globalJson) {
        $json = Get-Content -LiteralPath $globalJson -Raw | ConvertFrom-Json
        $wanted = [string]$json.sdk.version
    }
    $found = (& dotnet --version | Select-Object -First 1).Trim()
    $pattern = '^(\d+)\.(\d+)\.(\d+)'
    if ($found -notmatch $pattern) { throw ('The SDK version could not be read: ' + $found) }
    $foundVersion = [version]($Matches[1] + '.' + $Matches[2] + '.' + $Matches[3])
    if ($wanted -and ($wanted -match $pattern)) {
        $wantedVersion = [version]($Matches[1] + '.' + $Matches[2] + '.' + $Matches[3])
        if ($foundVersion -lt $wantedVersion) {
            throw ('The .NET SDK is ' + $found + ' but global.json asks for ' + $wanted + ' or newer.')
        }
    }
    return $found
}

function Invoke-DotNet {
    <# Runs dotnet with the arguments and stops the script when it fails. #>
    param([Parameter(Mandatory = $true)][string[]]$Arguments)

    Write-Note ('dotnet ' + ($Arguments -join ' '))
    & dotnet @Arguments
    if ($LASTEXITCODE -ne 0) {
        throw ('dotnet ' + ($Arguments -join ' ') + ' failed with exit code ' + $LASTEXITCODE)
    }
}

function Get-DeskProcesses {
    <# The running copies of the desk whose program file is the one given (never any other program). #>
    param([Parameter(Mandatory = $true)][string]$ExePath)

    $full = [System.IO.Path]::GetFullPath($ExePath)
    $name = [System.IO.Path]::GetFileNameWithoutExtension($full)
    $found = @()
    foreach ($process in @(Get-Process -Name $name -ErrorAction SilentlyContinue)) {
        $path = $null
        try { $path = $process.Path } catch { $path = $null }
        if ($path -and ([string]::Equals([System.IO.Path]::GetFullPath($path), $full, [System.StringComparison]::OrdinalIgnoreCase))) {
            $found += $process
        }
    }
    return $found
}

function Request-DeskQuit {
    <#
        Asks a running desk to end the way the person would (the desk puts every folded window back first), and waits for it. It never ends a process from outside:
        when the desk does not end in time the answer is false, and the person is told to use the tray icon.
    #>
    param(
        [Parameter(Mandatory = $true)][string]$ExePath,
        [int]$WaitSeconds = 15
    )

    $running = @(Get-DeskProcesses -ExePath $ExePath)
    if ($running.Count -eq 0) { return $true }
    Write-Note 'Asking the running desk to quit (it puts folded windows back first).'
    Start-Process -FilePath $ExePath -ArgumentList '--quit' -Wait | Out-Null
    $until = (Get-Date).AddSeconds($WaitSeconds)
    while ((Get-Date) -lt $until) {
        if (@(Get-DeskProcesses -ExePath $ExePath).Count -eq 0) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return $false
}
