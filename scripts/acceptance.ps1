# STATUS: written without access to Windows; not yet run. Read it before you trust it.
#
# The acceptance walk on a real Windows desktop. It starts the desk (with its own temporary data folder, so your settings are not touched), opens a disposable test
# program, and checks from outside what the desk does to a real program: that the program keeps running while its paper is folded, that unfolding gives it back,
# that "Discard" is only a polite request to close (a program that refuses is not ended from outside), and that when the desk ends the programs are as they were,
# the taskbar and Explorer are untouched, and no desk process is left.
#
# The steps that need a pointer (folding a sheet by its corner, pressing a card on the desk) are done by you, with the script telling you what to press and then
# checking the result. With -NonInteractive only the checks that need no one at the screen are made.
#
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\acceptance.ps1
#     powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\acceptance.ps1 -NonInteractive
#
# The only programs this script ever ends are the disposable test programs it started itself, and only if they do not close when asked.
[CmdletBinding()]
param(
    # The desk. Default: what publish.ps1 made, otherwise the newest build.
    [string]$ProgramPath = '',

    # The disposable test program. Default: tools\AcceptanceApp, built here if needed.
    [string]$TestProgramPath = '',

    # Only make the checks that need no one at the screen.
    [switch]$NonInteractive,

    # How long to wait for things to happen.
    [int]$WaitSeconds = 10
)

. (Join-Path $PSScriptRoot '_common.ps1')

$repositoryRoot = Split-Path -Parent $PSScriptRoot
$brand = Get-Branding -StartDirectory $repositoryRoot
Assert-Windows
$exeName = $brand.ExeName + '.exe'

if (-not ('AcceptanceWindows' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class AcceptanceWindows
{
    private delegate bool EnumProc(IntPtr window, IntPtr lParam);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc callback, IntPtr lParam);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr window, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string className, string title);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect rect);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left; public int Top; public int Right; public int Bottom; }

    // the first window of the process that a person could see: top-level, and shown or minimised
    public static IntPtr FirstWindowOf(uint processId)
    {
        IntPtr found = IntPtr.Zero;
        EnumProc callback = delegate(IntPtr window, IntPtr lParam)
        {
            uint owner;
            GetWindowThreadProcessId(window, out owner);
            if (owner == processId && (IsWindowVisible(window) || IsIconic(window))) { found = window; return false; }
            return true;
        };
        EnumWindows(callback, IntPtr.Zero);
        GC.KeepAlive(callback);
        return found;
    }

    public static string TitleOf(IntPtr window)
    {
        StringBuilder text = new StringBuilder(512);
        GetWindowTextW(window, text, text.Capacity);
        return text.ToString();
    }

    public static string BoundsOf(IntPtr window)
    {
        Rect r;
        if (!GetWindowRect(window, out r)) return "unknown";
        return r.Left + "," + r.Top + "," + (r.Right - r.Left) + "x" + (r.Bottom - r.Top);
    }
}
'@
}

# ---- bookkeeping ------------------------------------------------------------------------------------------------------------------------------------------

$results = New-Object System.Collections.ArrayList

function Add-Result {
    param([string]$Name, [bool]$Passed, [string]$Detail = '')
    $suffix = ''
    if ($Detail) { $suffix = ' - ' + $Detail }
    [void]$results.Add([pscustomobject]@{ Name = $Name; Passed = $Passed; Detail = $Detail })
    if ($Passed) { Write-Good ($Name + $suffix) } else { Write-Bad ($Name + $suffix) }
}

function Wait-Until {
    param([scriptblock]$Condition, [int]$Seconds)
    $until = (Get-Date).AddSeconds($Seconds)
    while ((Get-Date) -lt $until) {
        if (& $Condition) { return $true }
        Start-Sleep -Milliseconds 250
    }
    return [bool](& $Condition)
}

function Get-Tick {
    param([IntPtr]$Window)
    $title = [AcceptanceWindows]::TitleOf($Window)
    if ($title -match 'tick=(\d+)') { return [int]$Matches[1] }
    return -1
}

function Wait-ForPerson {
    param([string]$Text)
    Write-Host ''
    Write-Host ('   >>> ' + $Text) -ForegroundColor Yellow
    [void](Read-Host '       Press Enter when you have done it')
}

function Start-TestProgram {
    param([string[]]$Arguments)
    $started = Start-Process -FilePath $script:testExe -ArgumentList $Arguments -PassThru
    $window = [IntPtr]::Zero
    $found = Wait-Until -Seconds $WaitSeconds -Condition {
        $script:probe = [AcceptanceWindows]::FirstWindowOf([uint32]$started.Id)
        return ($script:probe -ne [IntPtr]::Zero)
    }
    if ($found) { $window = $script:probe }
    return [pscustomobject]@{ Process = $started; Window = $window }
}

# ---- what is needed ---------------------------------------------------------------------------------------------------------------------------------------

Write-Step ('Acceptance walk for ' + $brand.ProductName + ' ' + $brand.Version)

if (-not $ProgramPath) {
    $published = Join-Path $repositoryRoot ('artifacts\publish\win-x64\' + $exeName)
    if (Test-Path -LiteralPath $published) {
        $ProgramPath = $published
    } else {
        $built = Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'src\WalnutDesk.App\bin') -Recurse -Filter $exeName -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($null -ne $built) { $ProgramPath = $built.FullName }
    }
}
if ((-not $ProgramPath) -or (-not (Test-Path -LiteralPath $ProgramPath))) { throw 'The desk was not found. Run build.ps1 or publish.ps1 first, or give -ProgramPath.' }
$ProgramPath = (Resolve-Path -LiteralPath $ProgramPath).Path

if (-not $TestProgramPath) {
    $project = Join-Path $repositoryRoot 'tools\AcceptanceApp\WalnutDesk.AcceptanceApp.csproj'
    Invoke-DotNet -Arguments @('build', $project, '--configuration', 'Release', '--nologo', '--verbosity', 'quiet')
    $testBuilt = Get-ChildItem -LiteralPath (Join-Path $repositoryRoot 'tools\AcceptanceApp\bin') -Recurse -Filter 'WalnutDesk.AcceptanceApp.exe' -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($null -ne $testBuilt) { $TestProgramPath = $testBuilt.FullName }
}
if ((-not $TestProgramPath) -or (-not (Test-Path -LiteralPath $TestProgramPath))) { throw 'The test program was not found. Build tools\AcceptanceApp, or give -TestProgramPath.' }
$script:testExe = (Resolve-Path -LiteralPath $TestProgramPath).Path

Write-Note ('Desk:         ' + $ProgramPath)
Write-Note ('Test program: ' + $script:testExe)

if (@(Get-DeskProcesses -ExePath $ProgramPath).Count -gt 0) {
    throw 'A desk of this build is already running. Quit it first (tray icon, then Quit); this walk starts its own and must not disturb yours.'
}

$dataFolder = Join-Path ([System.IO.Path]::GetTempPath()) ($brand.ExeName + '-acceptance-' + [guid]::NewGuid().ToString('N'))
$testPrograms = @()

try {
    # ---- 1. the desk starts ------------------------------------------------------------------------------------------------------------------------------

    Write-Step '1. The desk starts'
    $desk = Start-Process -FilePath $ProgramPath -ArgumentList @('--data', ('"' + $dataFolder + '"')) -PassThru
    $alive = Wait-Until -Seconds $WaitSeconds -Condition { return (-not $desk.HasExited) }
    Add-Result 'the desk process is running' $alive ('process ' + $desk.Id)

    $answered = $false
    for ($attempt = 0; $attempt -lt 20; $attempt++) {
        $ask = Start-Process -FilePath $ProgramPath -ArgumentList @('--show') -Wait -PassThru
        if ($ask.ExitCode -eq 0) { $answered = $true; break }
        Start-Sleep -Milliseconds 500
    }
    Add-Result 'a second start hands "--show" to the running desk' $answered
    Add-Result 'the data went to the temporary folder, not to your own' (Test-Path -LiteralPath (Join-Path $dataFolder 'data\settings.json'))

    # ---- 2. an ordinary program beside the desk ------------------------------------------------------------------------------------------------------------

    Write-Step '2. An ordinary program is opened'
    $one = Start-TestProgram -Arguments @('--label', 'one')
    $testPrograms += $one.Process
    $hasWindow = ($one.Window -ne [IntPtr]::Zero)
    Add-Result 'the test program has a window' $hasWindow
    if (-not $hasWindow) { throw 'The test program showed no window; the rest of the walk cannot be made.' }

    $boundsAtStart = [AcceptanceWindows]::BoundsOf($one.Window)
    Start-Sleep -Seconds 2
    Add-Result 'the desk does not move or resize the program on its own' ([AcceptanceWindows]::BoundsOf($one.Window) -eq $boundsAtStart) ($boundsAtStart + ' then ' + [AcceptanceWindows]::BoundsOf($one.Window))
    $tickA = Get-Tick -Window $one.Window
    Start-Sleep -Milliseconds 1500
    $tickB = Get-Tick -Window $one.Window
    Add-Result 'the program is live (its counter goes up)' ($tickB -gt $tickA) ('tick ' + $tickA + ' then ' + $tickB)

    # ---- 3. fold, unfold, discard (a person at the screen) ---------------------------------------------------------------------------------------------

    if ($NonInteractive) {
        Write-Note 'Skipping the fold, unfold and discard steps (-NonInteractive).'
    } else {
        Write-Step '3. Fold, unfold and discard'
        Wait-ForPerson ('FOLD: rest the pointer on the turned-up corner of the paper round the test window (its title says pid=' + $one.Process.Id + ') until the corner lifts, then choose Fold.')
        $folded = Wait-Until -Seconds 3 -Condition { return [AcceptanceWindows]::IsIconic($one.Window) }
        Add-Result 'Fold minimises the program' $folded
        if ($folded) {
            Add-Result 'the program is still running while folded' (-not $one.Process.HasExited)
            $tickC = Get-Tick -Window $one.Window
            Start-Sleep -Milliseconds 1500
            $tickD = Get-Tick -Window $one.Window
            Add-Result 'its content stays live while folded (counter goes up)' ($tickD -gt $tickC) ('tick ' + $tickC + ' then ' + $tickD)
        }

        Wait-ForPerson 'UNFOLD: bring the desk forward (run the desk again, or use its tray icon, then Show the desk) and press the folded sheet that lies on the desk.'
        $opened = Wait-Until -Seconds 3 -Condition { return (-not [AcceptanceWindows]::IsIconic($one.Window)) }
        Add-Result 'pressing the folded sheet brings the program back' $opened

        Wait-ForPerson 'DISCARD: choose Discard from the corner menu of the test window.'
        $closed = Wait-Until -Seconds $WaitSeconds -Condition { return $one.Process.HasExited }
        Add-Result 'Discard asks the program to close, and it closes' $closed

        $two = Start-TestProgram -Arguments @('--label', 'refuses', '--refuse-close-once')
        $testPrograms += $two.Process
        Wait-ForPerson 'DISCARD AGAIN on the second test window. It refuses the first request on purpose (like a program with unsaved work).'
        Start-Sleep -Seconds 2
        Add-Result 'a program that refuses to close is left running, not ended from outside' (-not $two.Process.HasExited)
        Add-Result 'its window is still there' ([AcceptanceWindows]::IsWindow($two.Window))
    }

    # ---- 4. the desk ends and the computer is as it was --------------------------------------------------------------------------------------------------

    Write-Step '4. The desk ends'
    $three = Start-TestProgram -Arguments @('--label', 'left-open')
    $testPrograms += $three.Process
    $beforeQuit = [AcceptanceWindows]::BoundsOf($three.Window)

    $quit = Start-Process -FilePath $ProgramPath -ArgumentList @('--quit') -Wait -PassThru
    Add-Result '"--quit" is accepted by the running desk' ($quit.ExitCode -eq 0)
    $ended = Wait-Until -Seconds 15 -Condition { return $desk.HasExited }
    Add-Result 'the desk process ends' $ended
    Add-Result 'no desk process of this build is left' (@(Get-DeskProcesses -ExePath $ProgramPath).Count -eq 0)

    Add-Result 'the open test program is still running' (-not $three.Process.HasExited)
    Add-Result 'its window is shown, not minimised' ([AcceptanceWindows]::IsWindow($three.Window) -and (-not [AcceptanceWindows]::IsIconic($three.Window)))
    Add-Result 'its window is where it was' ([AcceptanceWindows]::BoundsOf($three.Window) -eq $beforeQuit) ($beforeQuit + ' then ' + [AcceptanceWindows]::BoundsOf($three.Window))
    Add-Result 'the taskbar is there' ([AcceptanceWindows]::FindWindowW('Shell_TrayWnd', $null) -ne [IntPtr]::Zero)
    Add-Result 'Explorer is running' (@(Get-Process -Name 'explorer' -ErrorAction SilentlyContinue).Count -gt 0)

    $restore = Start-Process -FilePath $ProgramPath -ArgumentList @('--restore-windows', '--data', ('"' + $dataFolder + '"')) -Wait -PassThru
    Add-Result '"--restore-windows" with no desk running finishes and starts no desk' (($restore.ExitCode -eq 0) -and (@(Get-DeskProcesses -ExePath $ProgramPath).Count -eq 0))
}
finally {
    # only the disposable test programs this script started: asked to close first, and ended only if they will not
    foreach ($testProgram in $testPrograms) {
        if ($null -eq $testProgram) { continue }
        try {
            if (-not $testProgram.HasExited) {
                [void]$testProgram.CloseMainWindow()
                if (-not $testProgram.WaitForExit(4000)) { $testProgram.Kill() }
            }
        } catch {
            Write-Note ('Could not clean up test program ' + $testProgram.Id + ': ' + $_.Exception.Message)
        }
    }
    if (Test-Path -LiteralPath $dataFolder) { Remove-Item -LiteralPath $dataFolder -Recurse -Force -ErrorAction SilentlyContinue }
}

# ---- the result -------------------------------------------------------------------------------------------------------------------------------------------

Write-Step 'Result'
$failed = @($results | Where-Object { -not $_.Passed })
Write-Note ('' + $results.Count + ' checks, ' + $failed.Count + ' failed.')
if ($NonInteractive) { Write-Note 'The fold, unfold and discard checks were not made (-NonInteractive).' }
if ($failed.Count -gt 0) {
    foreach ($item in $failed) { Write-Bad $item.Name }
    exit 1
}
Write-Good 'Every check that was made passed.'
