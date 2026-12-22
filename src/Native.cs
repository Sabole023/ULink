using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace ULink
{
    [StructLayout(LayoutKind.Sequential)]
    struct PropKey
    {
        public Guid Id; public uint Pid;
        public PropKey(string g, uint pid) { Id = new Guid(g); Pid = pid; }
    }
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLENDFUNCTION { public byte Op, Flags, Alpha, Format; }

    static class Native
    {
        // ---- cfgmgr32: device tree ----
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_List_SizeW(out uint len, ref Guid cls, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_Interface_ListW(ref Guid cls, string id, [Out] char[] buf, uint len, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out uint len, string filter, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string filter, [Out] char[] buf, uint len, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);
        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_DevNode_PropertyW(uint node, ref PropKey key, out uint type, [Out] byte[] buf, ref uint size, uint flags);

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid g);
        [DllImport("hid.dll")] public static extern bool HidD_GetFeature(IntPtr h, byte[] buf, int len);
        [DllImport("hid.dll")] public static extern bool HidD_GetPreparsedData(IntPtr h, out IntPtr data);
        [DllImport("hid.dll")] public static extern bool HidD_FreePreparsedData(IntPtr data);
        [DllImport("hid.dll")] public static extern int HidP_GetCaps(IntPtr data, [Out] ushort[] caps);

        static List<string> Split(char[] b)
        {
            return new List<string>(new string(b).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries));
        }

        public static List<string> HidPaths()
        {
            Guid g; HidD_GetHidGuid(out g);
            uint len;
            if (CM_Get_Device_Interface_List_SizeW(out len, ref g, null, 0) != 0 || len < 2) return new List<string>();
            var b = new char[len + 512]; // room for a device arriving between the two calls
            if (CM_Get_Device_Interface_ListW(ref g, null, b, (uint)b.Length, 0) != 0) return new List<string>();
            return Split(b);
        }

        /// <summary>Instance ids of present devices below one enumerator (USB, BTHENUM, ...).</summary>
        public static List<string> DeviceIds(string enumerator)
        {
            const uint flags = 0x1 | 0x100; // FILTER_ENUMERATOR | FILTER_PRESENT
            uint len;
            if (CM_Get_Device_ID_List_SizeW(out len, enumerator, flags) != 0 || len < 2) return new List<string>();
            var b = new char[len + 512];
            if (CM_Get_Device_ID_ListW(enumerator, b, (uint)b.Length, flags) != 0) return new List<string>();
            return Split(b);
        }

        public static bool Locate(string id, out uint node) { return CM_Locate_DevNodeW(out node, id, 0) == 0; }

        public static byte[] Prop(uint node, PropKey key)
        {
            uint type, size = 1024; var b = new byte[size];
            if (CM_Get_DevNode_PropertyW(node, ref key, out type, b, ref size, 0) != 0 || size == 0) return null;
            Array.Resize(ref b, (int)size); return b;
        }
        public static string PropText(uint node, PropKey key)
        {
            var b = Prop(node, key);
            return b == null ? null : Encoding.Unicode.GetString(b).TrimEnd('\0').Trim();
        }

        // ---- kernel32: overlapped HID reads ----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
        [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool ReadFile(IntPtr h, IntPtr buf, int len, IntPtr read, IntPtr ov);
        [DllImport("kernel32.dll")] static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out int n, bool wait);
        [DllImport("kernel32.dll")] static extern bool CancelIoEx(IntPtr h, IntPtr ov);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool set, string name);

        public static byte[] ReadReport(IntPtr h, int len, uint timeoutMs)
        {
            IntPtr buf = Marshal.AllocHGlobal(len), ov = Marshal.AllocHGlobal(64), ev = CreateEventW(IntPtr.Zero, true, false, null);
            try
            {
                for (int i = 0; i < 64; i++) Marshal.WriteByte(ov, i, 0);
                Marshal.WriteIntPtr(ov, IntPtr.Size == 8 ? 24 : 16, ev); // OVERLAPPED.hEvent
                bool ok = ReadFile(h, buf, len, IntPtr.Zero, ov);
                if (!ok && Marshal.GetLastWin32Error() != 997) return null; // ERROR_IO_PENDING
                if (WaitForSingleObject(ev, timeoutMs) != 0) CancelIoEx(h, ov);
                int n;
                if (!GetOverlappedResult(h, ov, out n, true) || n <= 0) return null;
                var r = new byte[n]; Marshal.Copy(buf, r, 0, n); return r;
            }
            finally { CloseHandle(ev); Marshal.FreeHGlobal(buf); Marshal.FreeHGlobal(ov); }
        }

        // ---- user32 / gdi32: taskbar overlay ----
        public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc cb, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowW(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowExW(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        public static IntPtr TopWindowAt(int x, int y) { return GetAncestor(WindowFromPoint(new POINT(x, y)), 2); }
        public static IntPtr MainTaskbar() { return FindWindowW("Shell_TrayWnd", null); }
        /// <summary>The taskbars Windows shows on the other displays.</summary>
        public static List<IntPtr> OtherTaskbars()
        {
            var l = new List<IntPtr>(); IntPtr h = IntPtr.Zero;
            while (l.Count < 16 && (h = FindWindowExW(IntPtr.Zero, h, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) l.Add(h);
            return l;
        }
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassNameW(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr ctx);
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT pos, ref POINT size, IntPtr src, ref POINT srcPos, uint key, ref BLENDFUNCTION bf, uint flags);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);

        public static void EnableDpi()
        {
            try { if (SetProcessDpiAwarenessContext(new IntPtr(-4))) return; } catch (EntryPointNotFoundException) { }
            SetProcessDPIAware();
        }
        public static float Scale(IntPtr h)
        {
            try { int d = GetDpiForWindow(h); return d > 0 ? d / 96f : 1f; } catch (EntryPointNotFoundException) { return 1f; }
        }
        public static void PushLayered(IntPtr h, System.Drawing.Bitmap bmp, int x, int y)
        {
            IntPtr screen = GetDC(IntPtr.Zero), dc = CreateCompatibleDC(screen);
            IntPtr hb = bmp.GetHbitmap(System.Drawing.Color.FromArgb(0)), old = SelectObject(dc, hb);
            try
            {
                POINT p = new POINT(x, y), s = new POINT(bmp.Width, bmp.Height), z = new POINT(0, 0);
                var bf = new BLENDFUNCTION { Alpha = 255, Format = 1 };
                UpdateLayeredWindow(h, screen, ref p, ref s, dc, ref z, 0, ref bf, 2);
            }
            finally { SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
        }
    }
}
