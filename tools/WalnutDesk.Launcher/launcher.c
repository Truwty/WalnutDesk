/*
 * WalnutDesk.exe, the launcher for Walnut Desk.
 *
 * STATUS: compiled with MinGW-w64 on Linux. It has never been run on Windows.
 *
 * What it is
 *   A very small native program that does what the .NET "apphost" does. It finds the .NET runtime that is installed on this computer, hands it
 *   WalnutDesk.dll (the real program, which sits beside it), and ends with the exit code the program gave. The calls it makes to the .NET host are
 *   the ones the official apphost makes: hostfxr_main_startupinfo in hostfxr.dll, with the same five arguments.
 *
 * Why it exists
 *   The official apphost comes in a package that only the .NET SDK for Windows (or NuGet) provides, and the machine this test build was made on had
 *   neither. scripts\publish.ps1 on Windows makes the official one. Prefer that one: this file is the stand-in.
 *
 * What it does not do
 *   It starts no other program. It opens no network connection. It writes no file, no registry value and no environment variable. It reads the
 *   environment variables and the registry value named in FindRuntime and nothing else, and it loads one library, hostfxr.dll, by its full path,
 *   from the .NET folder it found. (tests\WalnutDesk.Core.Tests\LauncherSourceTests.cs fails if this file ever gains one of those abilities.)
 *
 * If the runtime is not there it says so in a message box that tells the person what to install, and changes nothing.
 */

#ifndef UNICODE
#define UNICODE
#endif
#ifndef _UNICODE
#define _UNICODE
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif

#include <windows.h>
#include <shellapi.h>

/* The names come from Branding.props through build.sh. The defaults only make this file compile on its own. */
#ifndef WD_PRODUCT_NAME
#define WD_PRODUCT_NAME L"Walnut Desk for Windows"
#endif
#ifndef WD_APP_DLL
#define WD_APP_DLL L"WalnutDesk.dll"
#endif

/* The program's own exit code for "it could not start" (ExitCodes.CouldNotStart). */
#define WD_COULD_NOT_START 6

/* Room for long paths (the program's manifest says it is long-path aware). */
#define WD_PATH 4096

typedef int(__cdecl *HostfxrMainStartupInfo)(int argc, const wchar_t **argv, const wchar_t *hostPath, const wchar_t *dotnetRoot, const wchar_t *appPath);

typedef struct
{
    unsigned long major;
    unsigned long minor;
    unsigned long patch;
    BOOL release; /* FALSE for 10.0.0-rc.1 and the like: a release is newer than a pre-release of the same number */
    wchar_t suffix[64];
} Version;

static void Say(const wchar_t *text)
{
    MessageBoxW(NULL, text, WD_PRODUCT_NAME, MB_OK | MB_ICONERROR | MB_SETFOREGROUND);
}

static BOOL IsFile(const wchar_t *path)
{
    DWORD attributes = GetFileAttributesW(path);
    return attributes != INVALID_FILE_ATTRIBUTES && (attributes & FILE_ATTRIBUTE_DIRECTORY) == 0;
}

/* folder + "\" + name into out; FALSE (and out untouched) when it would not fit */
static BOOL Join(wchar_t *out, size_t capacity, const wchar_t *folder, const wchar_t *name)
{
    size_t folderLength = (size_t)lstrlenW(folder);
    size_t nameLength = (size_t)lstrlenW(name);
    BOOL needSlash = folderLength > 0 && folder[folderLength - 1] != L'\\' && folder[folderLength - 1] != L'/';
    size_t at = 0;

    if (folderLength + (needSlash ? 1 : 0) + nameLength + 1 > capacity)
        return FALSE;
    CopyMemory(out, folder, folderLength * sizeof(wchar_t));
    at = folderLength;
    if (needSlash)
        out[at++] = L'\\';
    CopyMemory(out + at, name, nameLength * sizeof(wchar_t));
    out[at + nameLength] = 0;
    return TRUE;
}

static void TrimTrailingSlashes(wchar_t *path)
{
    size_t length = (size_t)lstrlenW(path);
    while (length > 3 && (path[length - 1] == L'\\' || path[length - 1] == L'/'))
        path[--length] = 0;
}

static BOOL ReadNumber(const wchar_t **cursor, unsigned long *value)
{
    const wchar_t *p = *cursor;
    unsigned long result = 0;
    int digits = 0;

    while (*p >= L'0' && *p <= L'9')
    {
        if (++digits > 9)
            return FALSE;
        result = result * 10 + (unsigned long)(*p - L'0');
        p++;
    }
    if (digits == 0)
        return FALSE;
    *value = result;
    *cursor = p;
    return TRUE;
}

/* "10.0.15" or "10.0.0-rc.2.25502.107"; anything else (including "." and "..") is not a version */
static BOOL ParseVersion(const wchar_t *name, Version *version)
{
    const wchar_t *p = name;

    ZeroMemory(version, sizeof *version);
    if (!ReadNumber(&p, &version->major) || *p != L'.')
        return FALSE;
    p++;
    if (!ReadNumber(&p, &version->minor) || *p != L'.')
        return FALSE;
    p++;
    if (!ReadNumber(&p, &version->patch))
        return FALSE;
    if (*p == 0)
    {
        version->release = TRUE;
        return TRUE;
    }
    if (*p != L'-' && *p != L'+')
        return FALSE;
    version->release = (*p == L'+');
    lstrcpynW(version->suffix, p + 1, (int)(sizeof version->suffix / sizeof(wchar_t)));
    return TRUE;
}

static int CompareVersions(const Version *a, const Version *b)
{
    if (a->major != b->major)
        return a->major < b->major ? -1 : 1;
    if (a->minor != b->minor)
        return a->minor < b->minor ? -1 : 1;
    if (a->patch != b->patch)
        return a->patch < b->patch ? -1 : 1;
    if (a->release != b->release)
        return a->release ? 1 : -1;
    return lstrcmpW(a->suffix, b->suffix);
}

/* The newest hostfxr.dll under <root>\host\fxr\<version>\ (what the .NET apphost does), or FALSE when there is none. */
static BOOL FindHostfxr(const wchar_t *root, wchar_t *hostfxrPath, size_t capacity)
{
    wchar_t fxrFolder[WD_PATH];
    wchar_t pattern[WD_PATH];
    WIN32_FIND_DATAW found;
    HANDLE search;
    Version best;
    BOOL haveBest = FALSE;

    ZeroMemory(&best, sizeof best);
    if (root[0] == 0 || !Join(fxrFolder, WD_PATH, root, L"host\\fxr") || !Join(pattern, WD_PATH, fxrFolder, L"*"))
        return FALSE;
    search = FindFirstFileW(pattern, &found);
    if (search == INVALID_HANDLE_VALUE)
        return FALSE;
    do
    {
        Version current;
        wchar_t versionFolder[WD_PATH];
        wchar_t library[WD_PATH];

        if ((found.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) == 0)
            continue;
        if (!ParseVersion(found.cFileName, &current))
            continue;
        if (!Join(versionFolder, WD_PATH, fxrFolder, found.cFileName) || !Join(library, WD_PATH, versionFolder, L"hostfxr.dll"))
            continue;
        if (!IsFile(library) || (size_t)lstrlenW(library) + 1 > capacity)
            continue;
        if (!haveBest || CompareVersions(&current, &best) > 0)
        {
            best = current;
            lstrcpynW(hostfxrPath, library, (int)capacity);
            haveBest = TRUE;
        }
    } while (FindNextFileW(search, &found));
    FindClose(search);
    return haveBest;
}

/*
 * Where the 64-bit .NET runtime is, looked for in the order the .NET apphost looks:
 *   1. the environment variables DOTNET_ROOT_X64 and DOTNET_ROOT
 *   2. the install location the .NET installer records in HKLM\SOFTWARE\dotnet\Setup\InstalledVersions\x64 (read only)
 *   3. %ProgramFiles%\dotnet
 * A folder counts only if it holds host\fxr\<version>\hostfxr.dll.
 */
static BOOL FindRuntime(wchar_t *root, wchar_t *hostfxrPath, size_t capacity)
{
    static const wchar_t *const variables[] = {L"DOTNET_ROOT_X64", L"DOTNET_ROOT"};
    wchar_t value[WD_PATH];
    wchar_t folder[WD_PATH];
    DWORD length;
    DWORD bytes;
    size_t i;

    for (i = 0; i < ARRAYSIZE(variables); i++)
    {
        length = GetEnvironmentVariableW(variables[i], value, WD_PATH);
        if (length > 0 && length < WD_PATH)
        {
            TrimTrailingSlashes(value);
            if (FindHostfxr(value, hostfxrPath, capacity))
            {
                lstrcpynW(root, value, (int)capacity);
                return TRUE;
            }
        }
    }

    bytes = (DWORD)sizeof value;
    if (RegGetValueW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\dotnet\\Setup\\InstalledVersions\\x64", L"InstallLocation", RRF_RT_REG_SZ, NULL, value, &bytes) == ERROR_SUCCESS)
    {
        TrimTrailingSlashes(value);
        if (FindHostfxr(value, hostfxrPath, capacity))
        {
            lstrcpynW(root, value, (int)capacity);
            return TRUE;
        }
    }

    length = GetEnvironmentVariableW(L"ProgramFiles", value, WD_PATH - 32);
    if (length > 0 && length < WD_PATH - 32 && Join(folder, WD_PATH, value, L"dotnet") && FindHostfxr(folder, hostfxrPath, capacity))
    {
        TrimTrailingSlashes(folder);
        lstrcpynW(root, folder, (int)capacity);
        return TRUE;
    }
    return FALSE;
}

static int NotFound(const wchar_t *message)
{
    Say(message);
    return WD_COULD_NOT_START;
}

int WINAPI wWinMain(HINSTANCE instance, HINSTANCE previous, LPWSTR commandLine, int show)
{
    wchar_t hostPath[WD_PATH];
    wchar_t appFolder[WD_PATH];
    wchar_t appPath[WD_PATH];
    wchar_t dotnetRoot[WD_PATH];
    wchar_t hostfxrPath[WD_PATH];
    wchar_t message[WD_PATH + 512];
    DWORD length;
    wchar_t *lastSlash;
    wchar_t *scan;
    int parsedCount = 0;
    int argc;
    int i;
    LPWSTR *parsed;
    const wchar_t **argv;
    HMODULE hostfxr;
    FARPROC symbol;
    HostfxrMainStartupInfo entry;
    int code;

    (void)instance;
    (void)previous;
    (void)commandLine;
    (void)show;

    length = GetModuleFileNameW(NULL, hostPath, WD_PATH);
    if (length == 0 || length >= WD_PATH)
        return NotFound(L"Windows could not say where this program is, so it cannot find the files it needs.");

    lstrcpynW(appFolder, hostPath, WD_PATH);
    lastSlash = NULL;
    for (scan = appFolder; *scan != 0; scan++)
        if (*scan == L'\\' || *scan == L'/')
            lastSlash = scan;
    if (lastSlash == NULL)
        return NotFound(L"Windows gave this program a name without a folder, so it cannot find the files it needs.");
    *lastSlash = 0;

    if (!Join(appPath, WD_PATH, appFolder, WD_APP_DLL) || !IsFile(appPath))
    {
        wsprintfW(message,
                  L"%ls is missing from the folder this program is in:\n\n%ls\n\n"
                  L"The zip file was probably not unpacked completely. Unpack all of it, into a folder of its own, and start the program from there.",
                  WD_APP_DLL, appFolder);
        return NotFound(message);
    }

    if (!FindRuntime(dotnetRoot, hostfxrPath, WD_PATH))
        return NotFound(
            WD_PRODUCT_NAME L" needs the .NET 10 Runtime (64-bit), and it was not found on this computer.\n\n"
            L"Install it from\n    https://dotnet.microsoft.com/download/dotnet/10.0\n"
            L"(choose \".NET Runtime\" for Windows, x64), or open a Terminal and type\n    winget install Microsoft.DotNet.Runtime.10\n\n"
            L"Then start the program again. Nothing on this computer has been changed.\n"
            L"(Press Ctrl+C in this box to copy this text.)");

    hostfxr = LoadLibraryExW(hostfxrPath, NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
    if (hostfxr == NULL)
    {
        wsprintfW(message,
                  L"The .NET runtime was found but could not be loaded (Windows error %lu):\n\n%ls\n\n"
                  L"It may be damaged, or it may be for a different kind of processor. Install the 64-bit .NET 10 Runtime again.",
                  (unsigned long)GetLastError(), hostfxrPath);
        return NotFound(message);
    }
    symbol = GetProcAddress(hostfxr, "hostfxr_main_startupinfo");
    if (symbol == NULL)
    {
        wsprintfW(message, L"The .NET runtime in\n\n%ls\n\ndoes not have the entry point this program needs. Install the .NET 10 Runtime again.", hostfxrPath);
        return NotFound(message);
    }
    CopyMemory(&entry, &symbol, sizeof entry); /* a copy of the bytes, because C does not allow a cast between these two kinds of pointer */

    /* the command line the person gave, with the full path of this program as the first word, as the .NET apphost does */
    parsed = CommandLineToArgvW(GetCommandLineW(), &parsedCount);
    if (parsed == NULL || parsedCount < 1)
        parsedCount = 1;
    argc = parsedCount;
    argv = (const wchar_t **)LocalAlloc(LPTR, sizeof(wchar_t *) * ((size_t)argc + 1));
    if (argv == NULL)
        return NotFound(L"Windows did not have enough memory to start the program.");
    argv[0] = hostPath;
    for (i = 1; i < argc; i++)
        argv[i] = parsed[i];

    code = entry(argc, argv, hostPath, dotnetRoot, appPath);

    /* Whatever went wrong inside the host or the program has been said by them already; this program only passes the code on. */
    return code;
}
