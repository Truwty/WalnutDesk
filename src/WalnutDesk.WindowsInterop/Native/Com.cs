using System.Runtime.InteropServices;
using System.Text;

namespace WalnutDesk.WindowsInterop.Native;

// COM interfaces the program uses. The order of the methods is the order in the Windows SDK headers (mmdeviceapi.h, endpointvolume.h, shobjidl_core.h, shobjidl.h,
// objidl.h): a COM call goes by position, so a method left out, or put in the wrong place, calls a different one. Methods the program does not use are still
// declared (as plain pointers where their types are not needed) to keep the positions right.

internal static class ComIds
{
    public const string MmDeviceEnumerator = "A95664D2-9614-4F35-A746-DE8DB63617E6";
    public const string MmDeviceEnumeratorClass = "BCDE0395-E52F-467C-8E3D-C4579291692E";
    public const string MmDevice = "D666063F-1587-4E43-81F1-B948E807363F";
    public const string MmNotificationClient = "7991EEC9-7E89-4D85-8390-6C703CEC60C0";
    public const string AudioEndpointVolume = "5CDF2C82-841E-4546-9722-0CF74078229A";
    public const string AudioEndpointVolumeCallback = "657804FA-D6AD-4496-8A60-352752AF4F89";

    public const string ShellLinkClass = "00021401-0000-0000-C000-000000000046";
    public const string ShellLinkW = "000214F9-0000-0000-C000-000000000046";
    public const string PersistFile = "0000010B-0000-0000-C000-000000000046";
    public const string ShellItem = "43826D1E-E718-42EE-BC55-A1E261C37BFE";
    public const string EnumShellItems = "70629033-E363-4A28-A567-0DB78006E6D7";
    public const string ShellItemImageFactory = "BCC18B79-BA16-442F-80C4-8A59C30C463B";

    /// <summary>BHID_EnumItems: asks a folder item for the list of what it holds.</summary>
    public static readonly Guid BhidEnumItems = new("94F60519-2850-4924-AA5A-D15E84868039");

    public static readonly Guid IidShellItem = new(ShellItem);
    public static readonly Guid IidEnumShellItems = new(EnumShellItems);
    public static readonly Guid IidShellItemImageFactory = new(ShellItemImageFactory);
    public static readonly Guid IidAudioEndpointVolume = new(AudioEndpointVolume);

    public const int EDataFlowRender = 0;
    public const int ERoleMultimedia = 1;
    public const int ERoleConsole = 0;
    public const uint ClsctxAll = 23;
    public const uint DeviceStateActive = 1;

    /// <summary>SIGDN values for IShellItem.GetDisplayName.</summary>
    public const uint SigdnNormalDisplay = 0x00000000;
    public const uint SigdnParentRelativeParsing = 0x80018001;
    public const uint SigdnFileSysPath = 0x80058000;

    /// <summary>SIIGBF values for IShellItemImageFactory.GetImage.</summary>
    public const uint SiigbfBiggerSizeOk = 0x00000001;
    public const uint SiigbfIconOnly = 0x00000004;

    public const int SOk = 0;
    public const int SFalse = 1;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PROPERTYKEY
{
    public Guid FmtId;
    public uint Pid;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct WIN32_FIND_DATAW
{
    public uint FileAttributes;
    public FILETIME CreationTime;
    public FILETIME LastAccessTime;
    public FILETIME LastWriteTime;
    public uint FileSizeHigh;
    public uint FileSizeLow;
    public uint Reserved0;
    public uint Reserved1;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string FileName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string AlternateFileName;
}

// ---------------------------------------------------------------------------------------------------------------------------------- Core Audio

[ComImport, Guid(ComIds.MmDeviceEnumeratorClass)]
internal class MmDeviceEnumeratorCom { }

[ComImport, Guid(ComIds.MmDeviceEnumerator), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    [PreserveSig] int EnumAudioEndpoints(int dataFlow, uint stateMask, out nint devices);
    [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, [MarshalAs(UnmanagedType.Interface)] out IMMDevice endpoint);
    [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Interface)] out IMMDevice device);
    [PreserveSig] int RegisterEndpointNotificationCallback([MarshalAs(UnmanagedType.Interface)] IMMNotificationClient client);
    [PreserveSig] int UnregisterEndpointNotificationCallback([MarshalAs(UnmanagedType.Interface)] IMMNotificationClient client);
}

[ComImport, Guid(ComIds.MmDevice), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    [PreserveSig] int Activate(ref Guid iid, uint clsCtx, nint activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object value);
    [PreserveSig] int OpenPropertyStore(uint access, out nint properties);
    [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    [PreserveSig] int GetState(out uint state);
}

[ComImport, Guid(ComIds.MmNotificationClient), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMNotificationClient
{
    [PreserveSig] int OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, uint newState);
    [PreserveSig] int OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
    [PreserveSig] int OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
    [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string? defaultDeviceId);
    [PreserveSig] int OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PROPERTYKEY key);
}

[ComImport, Guid(ComIds.AudioEndpointVolume), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    [PreserveSig] int RegisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback notify);
    [PreserveSig] int UnregisterControlChangeNotify([MarshalAs(UnmanagedType.Interface)] IAudioEndpointVolumeCallback notify);
    [PreserveSig] int GetChannelCount(out uint count);
    [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
    [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
    [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
    [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
    [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid eventContext);
    [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
    [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
    [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
    [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
    [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    [PreserveSig] int GetVolumeStepInfo(out uint step, out uint stepCount);
    [PreserveSig] int VolumeStepUp(ref Guid eventContext);
    [PreserveSig] int VolumeStepDown(ref Guid eventContext);
    [PreserveSig] int QueryHardwareSupport(out uint mask);
    [PreserveSig] int GetVolumeRange(out float minDb, out float maxDb, out float incrementDb);
}

/// <summary>Called by Windows (on one of its own threads) when the volume or mute of the endpoint changes, whoever changed it.</summary>
[ComImport, Guid(ComIds.AudioEndpointVolumeCallback), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolumeCallback
{
    /// <summary>The data is an AUDIO_VOLUME_NOTIFICATION_DATA: a pointer to the event context, then BOOL muted, float master volume, UINT channel count.</summary>
    [PreserveSig] int OnNotify(nint notifyData);
}

// ---------------------------------------------------------------------------------------------------------------------------------- shortcuts

[ComImport, Guid(ComIds.ShellLinkClass)]
internal class ShellLinkCom { }

[ComImport, Guid(ComIds.ShellLinkW), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellLinkW
{
    [PreserveSig] int GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder file, int capacity, out WIN32_FIND_DATAW data, uint flags);
    [PreserveSig] int GetIDList(out nint idList);
    [PreserveSig] int SetIDList(nint idList);
    [PreserveSig] int GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder name, int capacity);
    [PreserveSig] int SetDescription([MarshalAs(UnmanagedType.LPWStr)] string name);
    [PreserveSig] int GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder dir, int capacity);
    [PreserveSig] int SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string dir);
    [PreserveSig] int GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder args, int capacity);
    [PreserveSig] int SetArguments([MarshalAs(UnmanagedType.LPWStr)] string args);
    [PreserveSig] int GetHotkey(out ushort hotkey);
    [PreserveSig] int SetHotkey(ushort hotkey);
    [PreserveSig] int GetShowCmd(out int showCmd);
    [PreserveSig] int SetShowCmd(int showCmd);
    [PreserveSig] int GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder iconPath, int capacity, out int iconIndex);
    [PreserveSig] int SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string iconPath, int iconIndex);
    [PreserveSig] int SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pathRel, uint reserved);
    [PreserveSig] int Resolve(nint hwnd, uint flags);
    [PreserveSig] int SetPath([MarshalAs(UnmanagedType.LPWStr)] string file);
}

[ComImport, Guid(ComIds.PersistFile), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPersistFile
{
    // IPersist
    [PreserveSig] int GetClassID(out Guid classId);
    // IPersistFile
    [PreserveSig] int IsDirty();
    [PreserveSig] int Load([MarshalAs(UnmanagedType.LPWStr)] string fileName, uint mode);
    [PreserveSig] int Save([MarshalAs(UnmanagedType.LPWStr)] string fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);
    [PreserveSig] int SaveCompleted([MarshalAs(UnmanagedType.LPWStr)] string fileName);
    [PreserveSig] int GetCurFile([MarshalAs(UnmanagedType.LPWStr)] out string fileName);
}

// ---------------------------------------------------------------------------------------------------------------------------------- shell items

[ComImport, Guid(ComIds.ShellItem), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItem
{
    [PreserveSig] int BindToHandler(nint bindContext, ref Guid handler, ref Guid riid, [MarshalAs(UnmanagedType.Interface)] out object result);
    [PreserveSig] int GetParent([MarshalAs(UnmanagedType.Interface)] out IShellItem parent);
    [PreserveSig] int GetDisplayName(uint sigdn, out nint name);
    [PreserveSig] int GetAttributes(uint mask, out uint attributes);
    [PreserveSig] int Compare([MarshalAs(UnmanagedType.Interface)] IShellItem other, uint hint, out int order);
}

[ComImport, Guid(ComIds.EnumShellItems), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IEnumShellItems
{
    [PreserveSig] int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out IShellItem item, out uint fetched);
    [PreserveSig] int Skip(uint count);
    [PreserveSig] int Reset();
    [PreserveSig] int Clone([MarshalAs(UnmanagedType.Interface)] out IEnumShellItems clone);
}

[ComImport, Guid(ComIds.ShellItemImageFactory), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IShellItemImageFactory
{
    [PreserveSig] int GetImage(SIZE size, uint flags, out nint bitmap);
}

/// <summary>Small helpers around the COM calls above.</summary>
internal static class ComHelpers
{
    /// <summary>The text IShellItem.GetDisplayName returns (the string is made by the shell, and must be freed with CoTaskMemFree).</summary>
    public static string? DisplayName(IShellItem item, uint sigdn)
    {
        if (item.GetDisplayName(sigdn, out var p) != ComIds.SOk || p == 0) return null;
        try { return Marshal.PtrToStringUni(p); }
        finally { Ole32.CoTaskMemFree(p); }
    }

    public static bool TryCreateShellItem(string parsingName, out IShellItem? item)
    {
        item = null;
        var iid = ComIds.IidShellItem;
        var hr = Shell32.SHCreateItemFromParsingName(parsingName, 0, ref iid, out var o);
        if (hr < 0 || o is null) return false;
        item = (IShellItem)o;
        return true;
    }
}
