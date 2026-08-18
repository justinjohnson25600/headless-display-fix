using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

// Probe display liveness: (1) IDXGIOutput::WaitForVBlank timing over N calls,
// (2) DwmGetCompositionTimingInfo freshness. Dead output link => vblank returns
// instantly/composition LastCompose frozen; live link => ~16.7ms per vblank.
static class VblankProbe
{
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
    }

    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr ppFactory);

    [StructLayout(LayoutKind.Sequential)]
    struct DWM_TIMING_INFO
    {
        public int cbSize;
        public uint rateRefreshUiN, rateRefreshUiD;
        public ulong qpcRefreshPeriod;
        public uint rateComposeN, rateComposeD;
        public ulong qpcVBlank, cRefresh, cDXRefresh, cQPCCompose;
        public ulong cFrame, cDXFrame, cFramePresented, cFrameDropped;
        public ulong cFramesQueued, cFramesQueuedPresented, cActualFramesPresented, cActualFramesDropped;
    }
    [DllImport("dwmapi.dll")] static extern int DwmGetCompositionTimingInfo(IntPtr hwnd, ref DWM_TIMING_INFO info);

    [DllImport("kernel32.dll")] static extern long QueryPerformanceCounter(out long v);
    [DllImport("kernel32.dll")] static extern long QueryPerformanceFrequency(out long f);

    static void Main()
    {
        long freq; QueryPerformanceFrequency(out freq);

        // ---- DWM composition timing, sampled twice 3s apart ----
        var t1 = new DWM_TIMING_INFO(); t1.cbSize = Marshal.SizeOf(typeof(DWM_TIMING_INFO));
        int hr1 = DwmGetCompositionTimingInfo(IntPtr.Zero, ref t1);
        Console.WriteLine("DwmGetCompositionTimingInfo#1 hr=0x" + hr1.ToString("X8"));
        if (hr1 == 0)
        {
            Console.WriteLine("  composeRate=" + t1.rateComposeN + "/" + t1.rateComposeD
                + " refreshPeriod_qpc=" + t1.qpcRefreshPeriod
                + " cRefresh=" + t1.cRefresh + " cCompose=" + t1.cQPCCompose
                + " cFrame=" + t1.cFrame + " cFramePresented=" + t1.cFramePresented
                + " cActualPresented=" + t1.cActualFramesPresented + " cDropped=" + t1.cActualFramesDropped);
            long qpcNow; QueryPerformanceCounter(out qpcNow);
            Console.WriteLine("  qpcVBlank age_ms=" + ((qpcNow - (long)t1.qpcVBlank) * 1000.0 / freq).ToString("F1")
                + "  qpcCompose age_ms=" + ((qpcNow - (long)t1.cQPCCompose) * 1000.0 / freq).ToString("F1"));
        }

        Guid iidFactory = new Guid("770AAE78-F26F-4DBA-A829-253C83D1B387");
        IntPtr pFactory;
        if (CreateDXGIFactory1(ref iidFactory, out pFactory) != 0) { Console.WriteLine("factory fail"); return; }
        object factoryObj = Marshal.GetObjectForIUnknown(pFactory);
        Marshal.Release(pFactory);
        IDXGIFactory1 factory = (IDXGIFactory1)factoryObj;

        for (uint a = 0; a < 3; a++)
        {
            IntPtr pAdapter;
            if (factory.EnumAdapters1(a, out pAdapter) != 0) break;
            object ao = Marshal.GetObjectForIUnknown(pAdapter);
            Marshal.Release(pAdapter);
            IDXGIAdapter adapter = (IDXGIAdapter)ao;
            IntPtr pOut;
            if (adapter.EnumOutputs(0, out pOut) != 0) { Marshal.ReleaseComObject(ao); continue; }
            object oo = Marshal.GetObjectForIUnknown(pOut);
            Marshal.Release(pOut);
            IDXGIOutput output = (IDXGIOutput)oo;

            Console.WriteLine("");
            Console.WriteLine("adapter " + a + " output 0: WaitForVBlank x10:");
            for (int i = 0; i < 10; i++)
            {
                long t0, t1b;
                QueryPerformanceCounter(out t0);
                int hr = output.WaitForVBlank();
                QueryPerformanceCounter(out t1b);
                double ms = (t1b - t0) * 1000.0 / freq;
                Console.WriteLine("  vblank[" + i + "] hr=0x" + unchecked((uint)hr).ToString("X8") + " elapsed_ms=" + ms.ToString("F1"));
            }
            Marshal.ReleaseComObject(oo);
            Marshal.ReleaseComObject(ao);
        }

        // DWM again 3s later
        System.Threading.Thread.Sleep(3000);
        var t2 = new DWM_TIMING_INFO(); t2.cbSize = Marshal.SizeOf(typeof(DWM_TIMING_INFO));
        int hr2 = DwmGetCompositionTimingInfo(IntPtr.Zero, ref t2);
        if (hr2 == 0 && hr1 == 0)
        {
            Console.WriteLine("");
            Console.WriteLine("DWM after 3s: cRefresh delta=" + (t2.cRefresh - t1.cRefresh)
                + " cFrame delta=" + (t2.cFrame - t1.cFrame)
                + " cFramePresented delta=" + (t2.cFramePresented - t1.cFramePresented)
                + " cActualPresented delta=" + (t2.cActualFramesPresented - t1.cActualFramesPresented));
        }
        Console.WriteLine("vblank_probe_complete");
    }
}
