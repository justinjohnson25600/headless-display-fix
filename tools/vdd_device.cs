// vdd_device.cs -- devcon-equivalent root device creation/removal, zero dependencies.
//
// Replaces `devcon install <inf> Root\MttVDD` using raw SetupAPI (the same API
// devcon wraps), because devcon is not freely redistributable and pnputil has
// no /add-device switch on many Windows builds. Build with the in-box compiler:
//
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /out:vdd_device.exe vdd_device.cs
//
// Usage (elevated):
//   vdd_device create Root\MttVDD
//   vdd_device remove ROOT\DISPLAY\0001
//
// create: registers a root-enumerated device node and installs the matching
//         driver already staged in the driver store (run `pnputil /add-driver
//         MttVDD.inf /install` first). The node lands as ROOT\<class>\000N.
// remove: removes a present device node (like `pnputil /remove-device`).

using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

static class VddDevice
{
    // --- SetupAPI interop ---------------------------------------------------

    [StructLayout(LayoutKind.Sequential)]
    class SP_DEVINFO_DATA
    {
        public int    cbSize;
        public Guid   ClassGuid;
        public uint   DevInst;
        public IntPtr Reserved;
    }

    const int DICD_GENERATE_ID  = 0x00000001;
    const int SPDRP_HARDWAREID  = 0x00000001;   // REG_MULTI_SZ
    const int DIGCF_PRESENT     = 0x00000002;
    const int DIGCF_ALLCLASSES  = 0x00000100;
    const int DIF_INSTALLDEVICE = 0x00000002;
    const int DIF_REMOVE        = 0x00000005;

    static readonly IntPtr INVALID = new IntPtr(-1);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid classGuid, IntPtr hwndParent);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiCreateDeviceInfo(IntPtr set, string deviceName,
        ref Guid classGuid, string deviceDescription, IntPtr hwndParent,
        int creationFlags, [In, Out] SP_DEVINFO_DATA data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiSetDeviceRegistryProperty(IntPtr set,
        [In, Out] SP_DEVINFO_DATA data, int property, byte[] buffer, int size);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiRegisterDeviceInfo(IntPtr set, [In, Out] SP_DEVINFO_DATA data,
        int flags, IntPtr callback, IntPtr context, IntPtr dupDeviceInfo);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiOpenDeviceInfo(IntPtr set, string deviceInstanceId,
        IntPtr hwndParent, int openFlags, [In, Out] SP_DEVINFO_DATA data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevs(ref Guid classGuid, string enumerator,
        IntPtr hwndParent, int flags);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInstanceId(IntPtr set, [In, Out] SP_DEVINFO_DATA data,
        System.Text.StringBuilder instanceId, int instanceIdSize, out int requiredSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiCallClassInstaller(int installFunction, IntPtr set,
        [In, Out] SP_DEVINFO_DATA data);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    // --- helpers ------------------------------------------------------------

    static void Fail(string what)
    {
        throw new Win32Exception(Marshal.GetLastWin32Error(), what);
    }

    static byte[] MultiSz(string value)
    {
        // REG_MULTI_SZ: string + two NUL terminators, UTF-16
        var s = value + "\0\0";
        byte[] b = new byte[s.Length * 2];
        Buffer.BlockCopy(s.ToCharArray(), 0, b, 0, b.Length);
        return b;
    }

    // Display device setup class {4d36e968-e325-11ce-bfc1-08002be10318}.
    // Every IddCx indirect display driver INF (including MttVDD.inf) declares
    // Class=Display, so this is the correct class for the created node.
    static Guid DisplayClass()
    {
        return new Guid(0x4d36e968, 0xe325, 0x11ce, 0xbf, 0xc1, 0x08, 0x00, 0x2b, 0xe1, 0x03, 0x18);
    }

    // --- commands -----------------------------------------------------------

    static int Create(string hwid)
    {
        if (!hwid.StartsWith("Root\\", StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine("hardware ID must be root-enumerated, e.g. Root\\MttVDD");
            return 2;
        }

        Guid cls = DisplayClass();
        IntPtr set = SetupDiCreateDeviceInfoList(ref cls, IntPtr.Zero);
        if (set == INVALID) Fail("SetupDiCreateDeviceInfoList");

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
            if (!SetupDiCreateDeviceInfo(set, hwid, ref cls, "Virtual Display Driver", IntPtr.Zero,
                    DICD_GENERATE_ID, data)) Fail("SetupDiCreateDeviceInfo");

            byte[] ids = MultiSz(hwid);
            if (!SetupDiSetDeviceRegistryProperty(set, data, SPDRP_HARDWAREID, ids, ids.Length))
                Fail("SetupDiSetDeviceRegistryProperty(HARDWAREID)");

            if (!SetupDiRegisterDeviceInfo(set, data, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero))
                Fail("SetupDiRegisterDeviceInfo");

            var sb = new System.Text.StringBuilder(256);
            int needed;
            if (SetupDiGetDeviceInstanceId(set, data, sb, sb.Capacity, out needed))
                Console.WriteLine("Device node created: " + sb.ToString());

            Console.WriteLine("Installing drivers ...");
            if (!SetupDiCallClassInstaller(DIF_INSTALLDEVICE, set, data))
                Fail("SetupDiCallClassInstaller(DIF_INSTALLDEVICE)");

            Console.WriteLine("Drivers installed successfully.");
            return 0;
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    static int Remove(string instanceId)
    {
        Guid zero = Guid.Empty;
        IntPtr set = SetupDiGetClassDevs(ref zero, null, IntPtr.Zero, DIGCF_PRESENT | DIGCF_ALLCLASSES);
        if (set == INVALID) Fail("SetupDiGetClassDevs");

        try
        {
            var data = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
            if (!SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, data))
            {
                Console.Error.WriteLine("device not found: " + instanceId);
                return 3;
            }
            if (!SetupDiCallClassInstaller(DIF_REMOVE, set, data))
                Fail("SetupDiCallClassInstaller(DIF_REMOVE)");
            Console.WriteLine("Device removed successfully.");
            return 0;
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(set);
        }
    }

    static int Main(string[] args)
    {
        try
        {
            if (args.Length >= 2 && args[0].Equals("create", StringComparison.OrdinalIgnoreCase))
                return Create(args[1]);
            if (args.Length >= 2 && args[0].Equals("remove", StringComparison.OrdinalIgnoreCase))
                return Remove(args[1]);
            Console.Error.WriteLine("usage: vdd_device create <hardwareId> | remove <instanceId>");
            return 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("vdd_device failed: " + ex.Message);
            return 1;
        }
    }
}
