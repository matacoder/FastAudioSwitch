using System;
using System.Runtime.InteropServices;

namespace FastAudioSwitch
{
    internal enum EDataFlow { Render = 0, Capture = 1, All = 2 }

    internal enum ERole { Console = 0, Multimedia = 1, Communications = 2 }

    [Flags]
    internal enum DeviceState : uint
    {
        Active = 0x1,
        Disabled = 0x2,
        NotPresent = 0x4,
        Unplugged = 0x8,
        All = 0xF
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    internal struct PropertyKey
    {
        public Guid FormatId;
        public int PropertyId;

        public PropertyKey(Guid formatId, int propertyId)
        {
            FormatId = formatId;
            PropertyId = propertyId;
        }

        // Human readable endpoint name, e.g. "Speakers".
        public static readonly PropertyKey DeviceDescription =
            new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 2);

        // Full name, e.g. "Speakers (Realtek(R) Audio)".
        public static readonly PropertyKey FriendlyName =
            new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);

        // Adapter name, e.g. "Realtek(R) Audio".
        public static readonly PropertyKey InterfaceFriendlyName =
            new PropertyKey(new Guid("b3f8fa53-0004-438e-9003-51a46e139bfc"), 6);

        // Speaker/HDMI/headphones form factor reported by the driver.
        public static readonly PropertyKey FormFactor =
            new PropertyKey(new Guid("1da5d803-d492-4edd-8c23-e0c0ffee7f0e"), 0);
    }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(EDataFlow dataFlow, uint stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams, out IntPtr instance);
        [PreserveSig] int OpenPropertyStore(uint access, out IPropertyStore properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out uint state);
    }

    [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPropertyStore
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int GetAt(uint index, out PropertyKey key);
        [PreserveSig] int GetValue(ref PropertyKey key, IntPtr value);
        [PreserveSig] int SetValue(ref PropertyKey key, IntPtr value);
        [PreserveSig] int Commit();
    }

    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, uint newState);
        void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnDefaultDeviceChanged(EDataFlow flow, ERole role, [MarshalAs(UnmanagedType.LPWStr)] string deviceId);
        void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string deviceId, PropertyKey key);
    }

    // Undocumented but stable since Windows 7: the only way to set the default
    // endpoint programmatically. Only SetDefaultEndpoint is called; the other
    // slots exist purely to keep the vtable layout correct.
    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat(IntPtr name, IntPtr format);
        [PreserveSig] int GetDeviceFormat(IntPtr name, int isDefault, IntPtr format);
        [PreserveSig] int ResetDeviceFormat(IntPtr name);
        [PreserveSig] int SetDeviceFormat(IntPtr name, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(IntPtr name, int isDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod(IntPtr name, IntPtr period);
        [PreserveSig] int GetShareMode(IntPtr name, IntPtr mode);
        [PreserveSig] int SetShareMode(IntPtr name, IntPtr mode);
        [PreserveSig] int GetPropertyValue(IntPtr name, int isFxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue(IntPtr name, int isFxStore, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility(IntPtr name, int visible);
    }

    // Same idea, older vtable layout (no Reset/Get-SetDeviceFormat pair the same
    // way). Used as a fallback if the modern client refuses to activate.
    [ComImport, Guid("568b9108-44bf-40b4-9006-86afe5b5a620"),
     InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IPolicyConfigVista
    {
        [PreserveSig] int GetMixFormat(IntPtr name, IntPtr format);
        [PreserveSig] int GetDeviceFormat(IntPtr name, int isDefault, IntPtr format);
        [PreserveSig] int SetDeviceFormat(IntPtr name, IntPtr endpointFormat, IntPtr mixFormat);
        [PreserveSig] int GetProcessingPeriod(IntPtr name, int isDefault, IntPtr defaultPeriod, IntPtr minimumPeriod);
        [PreserveSig] int SetProcessingPeriod(IntPtr name, IntPtr period);
        [PreserveSig] int GetShareMode(IntPtr name, IntPtr mode);
        [PreserveSig] int SetShareMode(IntPtr name, IntPtr mode);
        [PreserveSig] int GetPropertyValue(IntPtr name, IntPtr key, IntPtr value);
        [PreserveSig] int SetPropertyValue(IntPtr name, IntPtr key, IntPtr value);
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);
        [PreserveSig] int SetEndpointVisibility(IntPtr name, int visible);
    }

    internal static class Ole32
    {
        [DllImport("ole32.dll")]
        public static extern int PropVariantClear(IntPtr pvar);
    }
}
