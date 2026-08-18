using System;
using System.Runtime.InteropServices;

// List modes for the virtual display and optionally set one.
// Args: [list] | [WxH] e.g. 2560x1600
static class ResTool
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY;
        public int dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight;
        public int dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType;
        public int dmReserved1, dmReserved2;
        public int dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern bool EnumDisplaySettings(string deviceName, int modeNum, ref DEVMODE devMode);
    [DllImport("user32.dll", CharSet = CharSet.Ansi)]
    static extern int ChangeDisplaySettingsEx(string deviceName, ref DEVMODE devMode, IntPtr hwnd, uint flags, IntPtr lParam);

    const int ENUM_CURRENT_SETTINGS = -1;
    const int ENUM_REGISTRY_SETTINGS = -2;
    const uint CDS_TEST = 0x00000002;
    const uint CDS_UPDATEREGISTRY = 0x00000001;

    static void Main(string[] args)
    {
        string dev = "\\\\.\\DISPLAY106";
        if (args.Length > 0 && args[0] != "list") dev = args[0];
        string action = args.Length > 1 ? args[1] : (args.Length > 0 ? args[0] : "list");

        if (action == "list")
        {
            var cur = new DEVMODE(); cur.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
            EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref cur);
            Console.WriteLine("current: " + cur.dmPelsWidth + "x" + cur.dmPelsHeight + "@" + cur.dmDisplayFrequency);
            var seen = new System.Collections.Generic.HashSet<string>();
            for (int i = 0; ; i++)
            {
                var m = new DEVMODE(); m.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
                if (!EnumDisplaySettings(dev, i, ref m)) break;
                if (m.dmBitsPerPel != 32) continue;
                string k = m.dmPelsWidth + "x" + m.dmPelsHeight + "@" + m.dmDisplayFrequency;
                if (seen.Add(k)) Console.WriteLine("  " + k);
            }
            return;
        }

        // set mode WxH[@Hz]
        string[] parts = action.Split('x', '@');
        int w = int.Parse(parts[0]);
        string[] hz = parts[1].Split('@');
        int h = int.Parse(hz[0]);
        int f = hz.Length > 1 ? int.Parse(hz[1]) : 60;

        var dm = new DEVMODE();
        dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
        EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref dm);
        dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmDisplayFrequency = f;
        dm.dmFields = 0x00080000 | 0x00100000 | 0x00400000; // PELSWIDTH | PELSHEIGHT | FREQUENCY

        int test = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        Console.WriteLine("test: " + test + " (0=DISP_CHANGE_SUCCESSFUL)");
        if (test == 0)
        {
            int apply = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
            Console.WriteLine("apply: " + apply);
        }
    }
}
