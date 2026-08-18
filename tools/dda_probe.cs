using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Probe v2: DXGI adapter/output/DuplicateOutput HRESULTs + full DisplayConfig topology
// (all paths, active+inactive, monitor friendly names, HDR state) via raw interop.
static class DdaProbe
{
    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct RATIONAL { public uint Num, Den; }

    [StructLayout(LayoutKind.Sequential)]
    struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public ulong DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public int LuidLow, LuidHigh;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct DXGI_OUTDUPL_FRAME_INFO
    {
        public long LastPresentTime, LastRefreshTime, SyncQPCTime, SyncRefreshTime;
        public uint MetadataSize;
        public ulong AccumulatedFrames, RectsCoalesced;
        public RECT ProtectedContentMaskedOut;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DXGI_OUTPUT_DESC
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        public RECT DesktopCoordinates;
        public int AttachedToDesktop;
        public uint Rotation;
        // DXGI_MODE_DESC Desktop
        public uint W, H;
        public RATIONAL RefreshRate;
        public uint Format, ScanlineOrdering, Scaling;
    }

    [ComImport, Guid("770AAE78-F26F-4DBA-A829-253C83D1B387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIFactory1
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        [PreserveSig] int EnumAdapters(uint index, out IntPtr adapter);
        [PreserveSig] int MakeWindowAssociation(IntPtr hwnd, uint flags);
        [PreserveSig] int GetWindowAssociation(out IntPtr hwnd);
        [PreserveSig] int CreateSwapChain(IntPtr device, IntPtr desc, out IntPtr swapChain);
        [PreserveSig] int CreateSoftwareAdapter(IntPtr module, out IntPtr adapter);
        [PreserveSig] int EnumAdapters1(uint index, out IntPtr adapter);
        [PreserveSig] int IsCurrent();
    }

    [ComImport, Guid("2411E7E1-12AC-4CCF-BD14-9798E8534DC0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIAdapter
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        [PreserveSig] int EnumOutputs(uint index, out IntPtr output);
        void GetDesc(IntPtr pDesc);
        [PreserveSig] int CheckInterfaceSupport(ref Guid a, out long qpcTime);
    }

    [ComImport, Guid("AE02EEDB-C735-4690-8D52-5A8DC20213AA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        void GetDesc(out DXGI_OUTPUT_DESC desc);
        [PreserveSig] int GetDisplayModeList(uint format, uint flags, ref uint numModes, IntPtr modes);
        [PreserveSig] int FindClosestMatchingMode(IntPtr inMode, IntPtr outMode, IntPtr device);
        [PreserveSig] int WaitForVBlank();
        [PreserveSig] int TakeOwnership(IntPtr device, int exclusive);
        void ReleaseOwnership();
        void GetGammaControlCapabilities(IntPtr caps);
        void SetGammaControl(IntPtr arrays);
        void GetGammaControl(IntPtr arrays);
        [PreserveSig] int SetDisplaySurface(IntPtr surface);
        [PreserveSig] int GetDisplaySurface(IntPtr surface);
        [PreserveSig] int GetFrameStatistics(IntPtr stats);
    }

    [ComImport, Guid("00CDDEA8-939B-4B83-A340-A685226666CC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput1
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        void GetDesc(out DXGI_OUTPUT_DESC desc);
        [PreserveSig] int GetDisplayModeList(uint format, uint flags, ref uint numModes, IntPtr modes);
        [PreserveSig] int FindClosestMatchingMode(IntPtr inMode, IntPtr outMode, IntPtr device);
        [PreserveSig] int WaitForVBlank();
        [PreserveSig] int TakeOwnership(IntPtr device, int exclusive);
        void ReleaseOwnership();
        void GetGammaControlCapabilities(IntPtr caps);
        void SetGammaControl(IntPtr arrays);
        void GetGammaControl(IntPtr arrays);
        [PreserveSig] int SetDisplaySurface(IntPtr surface);
        [PreserveSig] int GetDisplaySurface(IntPtr surface);
        [PreserveSig] int GetFrameStatistics(IntPtr stats);
        [PreserveSig] int GetDisplayModeList1(uint format, uint flags, ref uint numModes, IntPtr modes);
        [PreserveSig] int FindClosestMatchingMode1(IntPtr inMode, IntPtr outMode, IntPtr device);
        [PreserveSig] int GetDisplaySurfaceData1(IntPtr srcSurface, IntPtr dstResource);
        [PreserveSig] int DuplicateOutput([MarshalAs(UnmanagedType.IUnknown)] object device, out IntPtr ppDup);
    }

    [ComImport, Guid("191CFAC3-A341-470D-B26E-A864F428319C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutputDuplication
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        void GetDesc(IntPtr pDesc);
        [PreserveSig] int AcquireNextFrame(uint timeoutMs, out DXGI_OUTDUPL_FRAME_INFO info, out IntPtr desktopResource);
        [PreserveSig] int GetFrameDirtyRects(uint a, IntPtr b, ref uint c);
        [PreserveSig] int GetFrameMoveRects(uint a, IntPtr b, ref uint c);
        [PreserveSig] int GetFramePointerShape(uint a, IntPtr b, ref uint c, out IntPtr d);
        [PreserveSig] int MapDesktopSurface(IntPtr a);
        [PreserveSig] int UnMapDesktopSurface();
        [PreserveSig] int ReleaseFrame();
    }

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [DllImport("d3d11.dll")]
    static extern int D3D11CreateDevice(
        [MarshalAs(UnmanagedType.IUnknown)] object adapter,
        uint driverType,
        IntPtr software,
        uint flags,
        IntPtr featureLevels,
        uint numFeatureLevels,
        uint sdkVersion,
        out IntPtr device,
        out uint featureLevel,
        out IntPtr context);

    // ---- DisplayConfig ----
    [StructLayout(LayoutKind.Sequential)] struct LUID { public int Low, High; }
    [StructLayout(LayoutKind.Sequential)] struct D2DREGION { public uint Cx, Cy; }
    [StructLayout(LayoutKind.Sequential)] struct VIDEO_SIGNAL_INFO
    {
        public ulong PixelRate; public RATIONAL HSync, VSync; public D2DREGION ActiveSize, TotalSize;
        public uint VideoStandard, ScanLineOrdering;
    }
    [StructLayout(LayoutKind.Sequential)] struct TARGET_MODE { public VIDEO_SIGNAL_INFO Sig; }
    [StructLayout(LayoutKind.Sequential)] struct SOURCE_MODE { public uint Width, Height, PixelFormat; public POINT Position; }
    [StructLayout(LayoutKind.Explicit)] struct MODE_UNION
    {
        [FieldOffset(0)] public TARGET_MODE T;
        [FieldOffset(0)] public SOURCE_MODE S;
    }
    [StructLayout(LayoutKind.Sequential)] struct MODE_INFO { public uint InfoType, Id; public LUID AdapterId; public MODE_UNION U; }
    [StructLayout(LayoutKind.Sequential)] struct PATH_SOURCE { public LUID AdapterId; public uint Id; public uint ModeInfoIdx; }
    [StructLayout(LayoutKind.Sequential)] struct PATH_TARGET
    {
        public LUID AdapterId; public uint Id; public uint ModeInfoIdx; public uint OutputTechnology;
        public uint Rotation, Scaling; public RATIONAL RefreshRate; public uint ScanLineOrdering;
        public int TargetAvailable; public uint StatusFlags;
    }
    [StructLayout(LayoutKind.Sequential)] struct PATH_INFO { public PATH_SOURCE Source; public PATH_TARGET Target; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] struct DEVICE_INFO_HEADER { public uint Type, Size; public LUID AdapterId; public uint Id; }
    [StructLayout(LayoutKind.Sequential)] struct ADVANCED_COLOR_INFO
    {
        public DEVICE_INFO_HEADER Header;
        public uint Value;
        public uint ColorEncoding;
        public RATIONAL BitsPerChannel;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct TARGET_DEVICE_NAME
    {
        public DEVICE_INFO_HEADER Header;
        public uint OutputTechnology;
        public ushort EdidMfg, EdidCode;
        public uint ConnectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string MonitorFriendlyName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string MonitorDevicePath;
    }

    [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPath, out uint numMode);
    [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags, ref uint numPath, [Out] PATH_INFO[] pathArray, ref uint numMode, [Out] MODE_INFO[] modeInfoArray, IntPtr topologyId);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref ADVANCED_COLOR_INFO req);
    [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref TARGET_DEVICE_NAME req);

    static string Hr(int hr)
    {
        uint u = unchecked((uint)hr);
        switch (u)
        {
            case 0: return "S_OK";
            case 0x887A0022: return "DXGI_ERROR_NOT_CURRENTLY_AVAILABLE (dup limit reached or session issue)";
            case 0x887A0026: return "DXGI_ERROR_SESSION_DISCONNECTED";
            case 0x887A0004: return "DXGI_ERROR_UNSUPPORTED";
            case 0x887A0002: return "DXGI_ERROR_WAIT_TIMEOUT (normal on idle desktop)";
            case 0x887A0007: return "DXGI_ERROR_DEVICE_REMOVED";
            case 0x80070005: return "E_ACCESSDENIED";
            case 0x80004005: return "E_FAIL";
            default: return "0x" + u.ToString("X8");
        }
    }

    static string TechName(uint t)
    {
        switch (t)
        {
            case 0: return "OTHER";
            case 1: return "HD15";
            case 2: return "HDMI";
            case 3: return "LVDS";
            case 4: return "DVI";
            case 5: return "SDI";
            case 10: return "DISPLAYPORT_EXTERNAL";
            case 11: return "DISPLAYPORT_EMBEDDED";
            case 12: return "UDI_EXTERNAL";
            case 13: return "UDI_EMBEDDED";
            case 14: return "SDTV_DONGLE";
            case 15: return "MIRACAST";
            case 16: return "INDIRECT_WIRED";
            case 17: return "INDIRECT_VIRTUAL";
            case 18: return "DISPLAYPORT_USB_TUNNEL";
            case 0x80000000: return "INTERNAL";
            default: return "TECH_" + t;
        }
    }

    static void DumpDisplayConfig(uint flags, string label)
    {
        Console.WriteLine("--- display paths (" + label + ") ---");
        uint np, nm;
        int hrS = GetDisplayConfigBufferSizes(flags, out np, out nm);
        if (hrS != 0) { Console.WriteLine("GetDisplayConfigBufferSizes hr=" + Hr(hrS)); return; }
        PATH_INFO[] paths = new PATH_INFO[np];
        MODE_INFO[] modes = new MODE_INFO[nm];
        int hrQ = QueryDisplayConfig(flags, ref np, paths, ref nm, modes, IntPtr.Zero);
        if (hrQ != 0) { Console.WriteLine("QueryDisplayConfig hr=" + Hr(hrQ)); return; }
        Console.WriteLine("path_count=" + np);
        for (int i = 0; i < np; i++)
        {
            PATH_INFO p = paths[i];
            TARGET_DEVICE_NAME tn = new TARGET_DEVICE_NAME();
            tn.Header.Type = 2; // GET_TARGET_NAME
            tn.Header.Size = (uint)Marshal.SizeOf(typeof(TARGET_DEVICE_NAME));
            tn.Header.AdapterId = p.Target.AdapterId;
            tn.Header.Id = p.Target.Id;
            string name = "(?)", tech = TechName(p.Target.OutputTechnology);
            if (DisplayConfigGetDeviceInfo(ref tn) == 0) { name = tn.MonitorFriendlyName; tech = TechName(tn.OutputTechnology); }

            ADVANCED_COLOR_INFO ac = new ADVANCED_COLOR_INFO();
            ac.Header.Type = 8; // GET_ADVANCED_COLOR_INFO
            ac.Header.Size = (uint)Marshal.SizeOf(typeof(ADVANCED_COLOR_INFO));
            ac.Header.AdapterId = p.Target.AdapterId;
            ac.Header.Id = p.Target.Id;
            string hdr = "(?)";
            if (DisplayConfigGetDeviceInfo(ref ac) == 0)
            {
                hdr = ((ac.Value & 1) != 0) ? "HDR_ON" : "HDR_off";
                if ((ac.Value & 2) != 0) hdr += ",supported";
            }

            Console.WriteLine("path[" + i + "] active=" + ((p.Flags & 1) != 0 ? "YES" : "no")
                + " targetAvailable=" + p.Target.TargetAvailable
                + " refresh=" + p.Target.RefreshRate.Num + "/" + p.Target.RefreshRate.Den
                + " tech=" + tech
                + " monitor=\"" + name + "\""
                + " " + hdr
                + " adapterLuid=" + p.Target.AdapterId.Low + "/" + p.Target.AdapterId.High
                + " targetId=" + p.Target.Id);
        }
        Console.WriteLine("");
    }

    static Guid[] ProbeIids = new Guid[]
    {
        new Guid("2411E7E1-12AC-4CCF-BD14-9798E8534DC0"), // IDXGIAdapter
        new Guid("29038F61-3839-4626-91FD-086879011A05"), // IDXGIAdapter1
        new Guid("0AA1AE0A-FA0E-4B84-8644-E05FF8E5ACB5"), // IDXGIAdapter2
        new Guid("645967A4-1392-4310-A798-8053CE3E93FD"), // IDXGIAdapter3
        new Guid("3C3D5B0F-1E2F-4A05-8D2F-9E18D5A1B8C4")  // sentinel unknown IID
    };

    static void ProbeQI(IntPtr pUnk, string what)
    {
        for (int i = 0; i < ProbeIids.Length; i++)
        {
            Guid iid = ProbeIids[i];
            IntPtr p;
            int hr = Marshal.QueryInterface(pUnk, ref iid, out p);
            string note = (i == 4) ? "(sentinel, expect FAIL)" : "";
            Console.WriteLine("    QI " + what + " " + iid + " -> " + Hr(hr) + " " + note);
            if (hr == 0) Marshal.Release(p);
        }
    }

    static string ModulePath(IntPtr hModule)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder(1024);
        uint n = GetModuleFileName(hModule, sb, (uint)sb.Capacity);
        return (n > 0 && n < sb.Capacity) ? sb.ToString() : "(GetModuleFileName failed)";
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GetModuleFileName(IntPtr hModule, System.Text.StringBuilder lpFilename, uint nSize);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);

    static void Main()
    {
        Console.WriteLine("probe_session_id=" + Process.GetCurrentProcess().SessionId);
        DumpDisplayConfig(2, "active only");

        foreach (string m in new string[] { "dxgi.dll", "d3d11.dll" })
        {
            IntPtr h = GetModuleHandle(m);
            Console.WriteLine("module " + m + " -> " + (h == IntPtr.Zero ? "not loaded" : ModulePath(h)));
        }

        Guid iidFactory = new Guid("770AAE78-F26F-4DBA-A829-253C83D1B387");
        Guid iidAdapterBase = new Guid("2411E7E1-12AC-4CCF-BD14-9798E8534DC0");
        Guid iidAdapter1 = new Guid("29038F61-3839-4626-91FD-086879011A05");
        Guid iidOutput1 = new Guid("00CDDEA8-939B-4B83-A340-A685226666CC");

        IntPtr pFactory;
        int hr0 = CreateDXGIFactory1(ref iidFactory, out pFactory);
        Console.WriteLine("CreateDXGIFactory1 -> " + Hr(hr0));
        if (hr0 != 0) return;
        Console.WriteLine("  factory module: " + ModulePath(GetModuleHandle("dxgi.dll")));
        object factoryObj = Marshal.GetObjectForIUnknown(pFactory);
        Marshal.Release(pFactory);
        IDXGIFactory1 factory = (IDXGIFactory1)factoryObj;

        for (uint a = 0; a < 8; a++)
        {
            IntPtr pAdapter;
            int hrA = factory.EnumAdapters1(a, out pAdapter);
            Console.WriteLine("");
            Console.WriteLine("EnumAdapters1(" + a + ") -> " + Hr(hrA));
            if (hrA != 0) break;
            ProbeQI(pAdapter, "adapter" + a);

            // Get adapter desc via IDXGIAdapter1 if supported, else generic
            object adapterObj = Marshal.GetObjectForIUnknown(pAdapter);
            Marshal.Release(pAdapter);
            IDXGIAdapter adapter = (IDXGIAdapter)adapterObj;

            IntPtr pA1;
            string descLine = "(desc unavailable)";
            if (Marshal.QueryInterface(pAdapter, ref iidAdapter1, out pA1) == 0)
            {
                // Re-fetch a fresh interface pointer via GetObjectForIUnknown for typed access
                object a1obj = Marshal.GetObjectForIUnknown(pA1);
                Marshal.Release(pA1);
                // Use reflection-free approach: manual vtable call for GetDesc1 is complex;
                // fall back to GetDesc buffer layout via base interface.
                Marshal.ReleaseComObject(a1obj);
            }
            int descSize = 64 + 4 * 4 + 8 * 3 + 4 + 4; // DXGI_ADAPTER_DESC ballpark (unicode128=256B actually)
            descSize = 256 + 4 * 4 + 8 * 3 + 4 + 4;
            IntPtr pDesc = Marshal.AllocHGlobal(descSize);
            adapter.GetDesc(pDesc);
            string descStr = Marshal.PtrToStringUni(pDesc).TrimEnd('\0');
            uint vendorId = (uint)Marshal.ReadInt32(pDesc, 256);
            Marshal.FreeHGlobal(pDesc);
            string vendor = "other(0x" + vendorId.ToString("X") + ")";
            if (vendorId == 0x10DE) vendor = "NVIDIA";
            else if (vendorId == 0x1002 || vendorId == 0x1022) vendor = "AMD";
            else if (vendorId == 0x8086) vendor = "Intel";
            else if (vendorId == 0x1414) vendor = "Microsoft(WARP/basic-render)";
            Console.WriteLine("adapter " + a + ": " + vendor + " | " + descStr);

            IntPtr dev; uint fl; IntPtr ctx;
            int hrDev = D3D11CreateDevice(adapterObj, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out fl, out ctx);
            Console.WriteLine("  D3D11CreateDevice -> " + Hr(hrDev) + (hrDev == 0 ? " (FL 0x" + fl.ToString("X") + ")" : ""));
            if (hrDev != 0) { Marshal.ReleaseComObject(adapterObj); continue; }
            object devObj = Marshal.GetObjectForIUnknown(dev);
            Marshal.Release(dev);
            if (ctx != IntPtr.Zero) Marshal.Release(ctx);
            Console.WriteLine("  d3d11 module: " + ModulePath(GetModuleHandle("d3d11.dll")));

            for (uint o = 0; ; o++)
            {
                IntPtr pOut;
                int hrO = adapter.EnumOutputs(o, out pOut);
                if (hrO != 0) { Console.WriteLine("  output " + o + ": EnumOutputs end/err -> " + Hr(hrO)); break; }

                IntPtr pO1;
                int hrQI = Marshal.QueryInterface(pOut, ref iidOutput1, out pO1);
                Console.WriteLine("  output " + o + ": QI IDXGIOutput1 -> " + Hr(hrQI));
                if (hrQI != 0) { Marshal.Release(pOut); continue; }
                object out1Obj = Marshal.GetObjectForIUnknown(pO1);
                Marshal.Release(pO1);
                Marshal.Release(pOut);
                IDXGIOutput1 out1 = (IDXGIOutput1)out1Obj;

                IntPtr pDup;
                int hrD = out1.DuplicateOutput(devObj, out pDup);
                Console.WriteLine("    DuplicateOutput -> " + Hr(hrD));
                if (hrD == 0)
                {
                    object dupObj = Marshal.GetObjectForIUnknown(pDup);
                    Marshal.Release(pDup);
                    IDXGIOutputDuplication dup = (IDXGIOutputDuplication)dupObj;
                    DXGI_OUTDUPL_FRAME_INFO fi; IntPtr res;
                    int hrF = dup.AcquireNextFrame(1500, out fi, out res);
                    Console.WriteLine("    AcquireNextFrame(1500ms) -> " + Hr(hrF));
                    if (hrF == 0) dup.ReleaseFrame();
                    Marshal.ReleaseComObject(dupObj);
                }
                Marshal.ReleaseComObject(out1Obj);
            }
            Marshal.ReleaseComObject(adapterObj);
        }
        Console.WriteLine("");
        Console.WriteLine("probe_complete");
    }
}
