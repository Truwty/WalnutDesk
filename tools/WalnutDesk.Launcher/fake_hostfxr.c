/*
 * A stand-in for hostfxr.dll, used only by selftest.sh. It has the one entry point the launcher calls and, instead of starting .NET, writes down what it
 * was given (to the file named in FAKE_HOSTFXR_LOG, as UTF-8 lines) and returns the number in FAKE_HOSTFXR_RC. It is test scaffolding: it is never put in a package.
 */
#ifndef UNICODE
#define UNICODE
#endif
#define WIN32_LEAN_AND_MEAN
#include <stdlib.h>
#include <windows.h>

static HINSTANCE self;

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH)
        self = instance;
    return TRUE;
}

static void Line(HANDLE file, const wchar_t *name, const wchar_t *value)
{
    char utf8[16384];
    wchar_t text[8192];
    DWORD written;
    int bytes;

    lstrcpynW(text, name, 64);
    lstrcatW(text, L"=");
    lstrcpynW(text + lstrlenW(text), value, (int)(8192 - (size_t)lstrlenW(text) - 2));
    lstrcatW(text, L"\n");
    bytes = WideCharToMultiByte(CP_UTF8, 0, text, -1, utf8, (int)sizeof utf8, NULL, NULL);
    if (bytes > 1)
        WriteFile(file, utf8, (DWORD)(bytes - 1), &written, NULL);
}

__declspec(dllexport) int __cdecl hostfxr_main_startupinfo(int argc, const wchar_t **argv, const wchar_t *hostPath, const wchar_t *dotnetRoot, const wchar_t *appPath)
{
    wchar_t logPath[MAX_PATH];
    wchar_t me[MAX_PATH];
    wchar_t number[32];
    wchar_t name[32];
    HANDLE file;
    int i;
    int rc = 0;

    if (GetEnvironmentVariableW(L"FAKE_HOSTFXR_RC", number, 32) > 0)
        rc = (int)wcstol(number, NULL, 10);
    if (GetEnvironmentVariableW(L"FAKE_HOSTFXR_LOG", logPath, MAX_PATH) == 0)
        return 99;
    file = CreateFileW(logPath, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (file == INVALID_HANDLE_VALUE)
        return 98;

    GetModuleFileNameW(self, me, MAX_PATH);
    Line(file, L"fxr", me);
    wsprintfW(number, L"%d", argc);
    Line(file, L"argc", number);
    for (i = 0; i < argc; i++)
    {
        wsprintfW(name, L"argv%d", i);
        Line(file, name, argv[i]);
    }
    Line(file, L"host", hostPath);
    Line(file, L"root", dotnetRoot);
    Line(file, L"app", appPath);
    CloseHandle(file);
    return rc;
}
