using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Count frames delivered by DXGI Desktop Duplication over N seconds (the same
// capture API CRD's DXGI path uses). Args: seconds [default 12]
static class FrameCounter
{
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)] struct DXGI_OUTDUPL_FRAME_INFO
    {
        public long LastPresentTime, LastRefreshTime, SyncQPCTime, SyncRefreshTime;
        public uint MetadataSize;
        public ulong AccumulatedFrames, RectsCoalesced;
        public RECT ProtectedContentMaskedOut;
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

    [ComImport, Guid("00CDDEA8-939B-4B83-A340-A685226666CC"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDXGIOutput1
    {
        [PreserveSig] int SetPrivateData(ref Guid a, uint b, IntPtr c);
        [PreserveSig] int SetPrivateDataInterface(ref Guid a, IntPtr b);
        [PreserveSig] int GetPrivateData(ref Guid a, ref uint b, IntPtr c);
        [PreserveSig] int GetParent(ref Guid a, out IntPtr b);
        void GetDesc(IntPtr pDesc);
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

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(
        [MarshalAs(UnmanagedType.IUnknown)] object adapter, uint driverType, IntPtr software, uint flags,
        IntPtr featureLevels, uint numFeatureLevels, uint sdkVersion,
        out IntPtr device, out uint featureLevel, out IntPtr context);

    static string Hr(int hr)
    {
        uint u = unchecked((uint)hr);
        switch (u)
        {
            case 0: return "S_OK";
            case 0x887A0027: return "WAIT_TIMEOUT";
            case 0x887A0026: return "SESSION_DISCONNECTED";
            case 0x887A0007: return "DEVICE_REMOVED";
            case 0x887A0001: return "INVALID_CALL";
            case 0x80004002: return "E_NOINTERFACE";
            default: return "0x" + u.ToString("X8");
        }
    }

    static void Main(string[] args)
    {
        int seconds = 12;
        if (args.Length > 0) int.TryParse(args[0], out seconds);

        Guid iidFactory = new Guid("770AAE78-F26F-4DBA-A829-253C83D1B387");
        Guid iidOutput1 = new Guid("00CDDEA8-939B-4B83-A340-A685226666CC");

        IntPtr pFactory;
        int hr0 = CreateDXGIFactory1(ref iidFactory, out pFactory);
        if (hr0 != 0) { Console.WriteLine("factory fail " + Hr(hr0)); return; }
        object factoryObj = Marshal.GetObjectForIUnknown(pFactory);
        Marshal.Release(pFactory);
        IDXGIFactory1 factory = (IDXGIFactory1)factoryObj;

        // find first adapter/output with a successful DuplicateOutput
        IDXGIOutputDuplication dup = null; object dupObj = null; object devObj = null; object adapterKeep = null;
        for (uint a = 0; a < 8; a++)
        {
            IntPtr pAdapter;
            if (factory.EnumAdapters1(a, out pAdapter) != 0) break;
            object ao = Marshal.GetObjectForIUnknown(pAdapter);
            Marshal.Release(pAdapter);
            adapterKeep = ao;
            IntPtr dev, ctx; uint fl;
            if (D3D11CreateDevice(ao, 0, IntPtr.Zero, 0x20, IntPtr.Zero, 0, 7, out dev, out fl, out ctx) != 0) continue;
            devObj = Marshal.GetObjectForIUnknown(dev);
            Marshal.Release(dev);
            if (ctx != IntPtr.Zero) Marshal.Release(ctx);

            for (uint o = 0; ; o++)
            {
                IntPtr pOut;
                IDXGIAdapter ad = (IDXGIAdapter)ao;
                if (ad.EnumOutputs(o, out pOut) != 0) break;
                IntPtr pO1;
                if (Marshal.QueryInterface(pOut, ref iidOutput1, out pO1) != 0) { Marshal.Release(pOut); continue; }
                object o1obj = Marshal.GetObjectForIUnknown(pO1);
                Marshal.Release(pO1);
                Marshal.Release(pOut);
                IDXGIOutput1 out1 = (IDXGIOutput1)o1obj;
                IntPtr pDup;
                int hrD = out1.DuplicateOutput(devObj, out pDup);
                if (hrD == 0)
                {
                    dupObj = Marshal.GetObjectForIUnknown(pDup);
                    Marshal.Release(pDup);
                    dup = (IDXGIOutputDuplication)dupObj;
                    Console.WriteLine("duplication: adapter " + a + " output " + o + " OK");
                }
                Marshal.ReleaseComObject(o1obj);
                if (dup != null) break;
            }
            if (dup != null) break;
        }
        if (dup == null) { Console.WriteLine("NO duplication possible"); return; }

        Console.WriteLine("counting frames for " + seconds + "s ...");
        Stopwatch sw = Stopwatch.StartNew();
        long frames = 0, timeouts = 0, errors = 0;
        int lastReport = 0;
        while (sw.ElapsedMilliseconds < seconds * 1000)
        {
            DXGI_OUTDUPL_FRAME_INFO info; IntPtr res;
            int hr = dup.AcquireNextFrame(100, out info, out res);
            int hrTimeout = unchecked((int)0x887A0027);
            if (hr == 0) { frames++; dup.ReleaseFrame(); }
            else if (hr == hrTimeout) timeouts++;
            else { errors++; if (errors > 20) { Console.WriteLine("aborting: " + Hr(hr)); break; } }

            int sec = (int)(sw.ElapsedMilliseconds / 1000);
            if (sec != lastReport)
            {
                lastReport = sec;
                Console.WriteLine("t+" + sec + "s frames=" + frames + " timeouts=" + timeouts + " errors=" + errors + " rate=" + (frames / (double)sec).ToString("F1") + "/s");
            }
        }
        double total = sw.ElapsedMilliseconds / 1000.0;
        Console.WriteLine("");
        Console.WriteLine("RESULT: " + frames + " frames in " + total.ToString("F1") + "s = " + (frames / total).ToString("F1") + " fps (timeouts=" + timeouts + " errors=" + errors + ")");
    }
}
