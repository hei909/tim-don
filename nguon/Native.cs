// Các hàm Windows: phím tắt Win + T, danh sách ổ chia sẻ trên server, đăng nhập server.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace TimDon
{
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
        [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);

        public static void Cue(IntPtr textBox, string text) { SendMessage(textBox, 0x1501, new IntPtr(1), text); }

        // Phím "trống" (0xE8): để Windows không bật Start khi nhả phím Win, và cho phép đưa cửa sổ lên trước.
        public static void DummyKey()
        {
            keybd_event(0xE8, 0, 0, IntPtr.Zero);
            keybd_event(0xE8, 0, 2, IntPtr.Zero);
        }

        public static void BringToFront(IntPtr h)
        {
            if (GetForegroundWindow() == h) return;
            DummyKey();
            SetForegroundWindow(h);
            if (GetForegroundWindow() == h) return;
            uint other = GetWindowThreadProcessId(GetForegroundWindow(), IntPtr.Zero);
            uint me = GetCurrentThreadId();
            if (other != 0 && other != me && AttachThreadInput(me, other, true))
            {
                BringWindowToTop(h);
                SetForegroundWindow(h);
                AttachThreadInput(me, other, false);
            }
        }

        // Cửa sổ không viền khi phóng to: vừa khít phần màn hình trừ thanh taskbar.
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MONITORINFO { public int Size; public RECT All, Work; public int Flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int flags);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MONITORINFO i);
        // Khung kéo chuẩn của Windows (WS_THICKFRAME): thiếu nó thì Windows không cho kéo mép đổi cỡ.
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i); [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h, int i, int v); [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint flags);
        public const int THICK = 0x40000;
        public static void Sizable(IntPtr h) { SetWindowLongW(h, -16, GetWindowLongW(h, -16) | THICK); SetWindowPos(h, IntPtr.Zero, 0, 0, 0, 0, 0x37); }      // 0x37: chỉ tính lại khung, không đổi chỗ, cỡ, thứ tự

        public static void FitScreen(IntPtr h, IntPtr minMax)
        {
            MONITORINFO i = new MONITORINFO(); i.Size = Marshal.SizeOf(typeof(MONITORINFO)); if (!GetMonitorInfoW(MonitorFromWindow(h, 2), ref i)) return;
            int w = i.Work.R - i.Work.L, t = i.Work.B - i.Work.T; Marshal.WriteInt32(minMax, 8, w); Marshal.WriteInt32(minMax, 12, t); Marshal.WriteInt32(minMax, 16, i.Work.L - i.All.L); Marshal.WriteInt32(minMax, 20, i.Work.T - i.All.T);
            if (Marshal.ReadInt32(minMax, 32) < w) Marshal.WriteInt32(minMax, 32, w); if (Marshal.ReadInt32(minMax, 36) < t) Marshal.WriteInt32(minMax, 36, t);
        }

        // Ẩn app rồi mà còn mảnh cửa sổ nào của app nằm lại trên màn hình (bóng, chú thích...) thì ẩn nốt.
        delegate bool EnumProc(IntPtr h, IntPtr l); [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, EnumProc p, IntPtr l); [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        public static int HideLeftovers(List<IntPtr> keep)
        {
            int n = 0; EnumProc p = delegate(IntPtr h, IntPtr l) { if (IsWindowVisible(h) && !keep.Contains(h)) { ShowWindow(h, 0); n++; } return true; }; EnumThreadWindows(GetCurrentThreadId(), p, IntPtr.Zero); GC.KeepAlive(p); return n;
        }

        // Bóng cửa sổ kiểu cũ (lớp SysShadow) đôi khi nằm lại màn hình thành vệt đen sau khi cửa sổ của nó đã ẩn. Tìm những bóng không còn cửa sổ nào đi kèm rồi ẩn đi.
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p, IntPtr l); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr h, StringBuilder s, int n); [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r); [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h, int cmd);
        public static int ClearShadows()
        {
            List<IntPtr> sh = new List<IntPtr>(); List<RECT> sr = new List<RECT>(), wr = new List<RECT>(); EnumProc p = delegate(IntPtr h, IntPtr l)
            {
                RECT r; if (!IsWindowVisible(h) || !GetWindowRect(h, out r) || r.R <= r.L || r.B <= r.T) return true; StringBuilder c = new StringBuilder(64); GetClassNameW(h, c, 64); if (c.ToString() == "SysShadow") { sh.Add(h); sr.Add(r); } else wr.Add(r); return true;
            };
            EnumWindows(p, IntPtr.Zero); GC.KeepAlive(p); int n = 0;
            for (int i = 0; i < sh.Count; i++) { RECT s = sr[i]; if (!wr.Exists(delegate(RECT w) { return Owns(w, s); })) { ShowWindowAsync(sh[i], 0); n++; } } return n;
        }
        // Bóng đi kèm cửa sổ: ló ra vài điểm ở mép phải và mép dưới, hoặc nằm sát ngay cạnh.
        static bool Owns(RECT w, RECT s)
        {
            int r = s.R - w.R, b = s.B - w.B; if (r >= 0 && r < 24 && b >= 0 && b < 24 && s.L >= w.L - 24 && s.T >= w.T - 24) return true;
            return (Math.Abs(s.L - w.R) < 4 && s.T < w.B && s.B > w.T) || (Math.Abs(s.T - w.B) < 4 && s.L < w.R && s.R > w.L);
        }

        // Mở Explorer và trỏ sẵn vào file. Nhanh hơn gọi explorer.exe, folder đang mở thì dùng lại cửa sổ đó.
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr ctx, out IntPtr pidl, uint sfgaoIn, out uint sfgaoOut);
        [DllImport("shell32.dll")] static extern int SHOpenFolderAndSelectItems(IntPtr folder, uint count, IntPtr items, uint flags);
        public static bool ShowInFolder(string file)
        {
            IntPtr p; uint o; if (SHParseDisplayName(file, IntPtr.Zero, out p, 0, out o) != 0) return false;
            try { return SHOpenFolderAndSelectItems(p, 0, IntPtr.Zero, 0) == 0; } finally { Marshal.FreeCoTaskMem(p); }
        }

        // Xóa file trên máy: cho vào Thùng rác của Windows.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct SHFILEOP { public IntPtr hwnd; public uint func; public string from, to; public ushort flags; public int aborted; public IntPtr map; public string title; }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHFileOperationW(ref SHFILEOP o);
        public static bool Recycle(List<string> paths) { SHFILEOP o = new SHFILEOP { func = 3, from = string.Join("\0", paths.ToArray()) + "\0\0", flags = 0x40 | 0x10 | 0x400 | 0x4 }; return SHFileOperationW(ref o) == 0 && o.aborted == 0; }

        // ---------- Ổ chia sẻ trên server ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHARE_INFO_1 { public string netname; public uint type; public string remark; }
        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        static extern int NetShareEnum(string server, int level, out IntPtr buf, int max, out int read, out int total, ref int resume);
        [DllImport("netapi32.dll")] static extern int NetApiBufferFree(IntPtr p);

        public static int ListShares(string server, List<string> names)
        {
            IntPtr buf = IntPtr.Zero; int read, total, resume = 0;
            int rc = NetShareEnum(server, 1, out buf, -1, out read, out total, ref resume);
            try
            {
                if (rc != 0 && rc != 234) return rc;
                int size = Marshal.SizeOf(typeof(SHARE_INFO_1));
                for (int i = 0; i < read; i++)
                {
                    SHARE_INFO_1 s = (SHARE_INFO_1)Marshal.PtrToStructure(new IntPtr(buf.ToInt64() + (long)i * size), typeof(SHARE_INFO_1));
                    if ((s.type & 0x0FFFFFFF) == 0 && !s.netname.EndsWith("$")) names.Add(s.netname);
                }
                return 0;
            }
            finally { if (buf != IntPtr.Zero) NetApiBufferFree(buf); }
        }

        // ---------- Đăng nhập server ----------
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        class NETRESOURCE
        {
            public int scope, type = 0, displayType, usage;
            public string localName, remoteName, comment, provider;
        }
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetAddConnection2(NETRESOURCE r, string pass, string user, int flags);
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        static extern int WNetCancelConnection2(string name, int flags, bool force);

        // Thử "server\\tên" trước rồi tới "tên"; trả về tên nào vào được để lưu đúng tên đó.
        public static int Connect(string server, string user, string pass, out string good)
        {
            string host = server.Trim('\\');
            string[] tries = user.IndexOf('\\') >= 0 || user.IndexOf('@') >= 0 ? new string[] { user } : new string[] { host + "\\" + user, user };
            int rc = 0; good = user;
            foreach (string u in tries)
            {
                rc = ConnectAs(server, u, pass);
                if (rc == 0) { good = u; return 0; }
                if (rc != 1326 && rc != 86 && rc != 5 && rc != 2202) return rc;
            }
            return rc;
        }

        static int ConnectAs(string server, string user, string pass)
        {
            NETRESOURCE r = new NETRESOURCE();
            r.remoteName = server + "\\IPC$";
            int rc = WNetAddConnection2(r, pass, user, 0);
            if (rc == 1219)
            {
                WNetCancelConnection2(r.remoteName, 0, false);
                rc = WNetAddConnection2(r, pass, user, 0);
            }
            return rc;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CREDENTIAL
        {
            public int Flags, Type;
            public string TargetName, Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int BlobSize; public IntPtr Blob;
            public int Persist, AttributeCount; public IntPtr Attributes;
            public string TargetAlias, UserName;
        }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CredWrite(ref CREDENTIAL c, int flags);

        // Lưu vào Windows Credential Manager (Windows tự mã hóa), app không tự giữ mật khẩu.
        public static bool SaveLogin(string server, string user, string pass)
        {
            byte[] b = Encoding.Unicode.GetBytes(pass);
            IntPtr p = Marshal.AllocCoTaskMem(b.Length + 2);
            try
            {
                Marshal.Copy(b, 0, p, b.Length);
                CREDENTIAL c = new CREDENTIAL();
                c.Type = 2; c.Persist = 3;
                c.TargetName = server.Trim('\\');
                c.UserName = user;
                c.Blob = p; c.BlobSize = b.Length;
                return CredWrite(ref c, 0);
            }
            finally
            {
                for (int i = 0; i < b.Length; i++) Marshal.WriteByte(p, i, 0);
                Marshal.FreeCoTaskMem(p);
            }
        }

        public static bool IsLoginError(int e)
        {
            return e == 5 || e == 86 || e == 1219 || e == 1272 || e == 1240 || e == 1909 || e == 2202 || (e >= 1326 && e <= 1331);
        }

        public static bool IsOffline(int e)
        {
            return e == 51 || e == 53 || e == 54 || e == 59 || e == 64 || e == 67 || e == 121 || e == 1203 || e == 1225 || e == 1231 || e == 1232 || e == 1722;
        }

        public static string Explain(int e)
        {
            switch (e)
            {
                case 2: case 3: case 15: return "Không tìm thấy đường dẫn này.";
                case 86: case 1326: case 2202: return "Sai tên đăng nhập hoặc mật khẩu.";
                case 5: return "Tài khoản này không có quyền vào.";
                case 1219: return "Windows đang vào server bằng tài khoản khác. Khởi động lại máy rồi đăng nhập lại.";
                case 1272: return "Windows chặn vào server không mật khẩu. Hãy đăng nhập.";
                case 1909: return "Tài khoản đang bị khóa.";
                case 53: case 51: case 64: case 67: case 121: case 1231: case 1232: case 1203: case 1225: case 1722: return "Không tìm thấy server trên mạng.";
            }
            return new Win32Exception(e).Message.Trim() + " (" + e + ")";
        }

        public static int ErrorCode(Exception ex)
        {
            int hr = Marshal.GetHRForException(ex);
            if (ex is UnauthorizedAccessException) return 5;
            return (hr & 0x7FFF0000) == 0x00070000 ? hr & 0xFFFF : hr;
        }
    }

    // Một phím mở nhanh: F10, Win + T, Ctrl + Alt + D...
    struct Combo
    {
        public int Mods, Vk;                       // Mods: 1 Alt, 2 Ctrl, 4 Shift, 8 Win
        public Combo(int mods, int vk) { Mods = mods; Vk = vk; }
        public bool Empty { get { return Vk == 0; } }
        public bool Same(Combo c) { return Mods == c.Mods && Vk == c.Vk; }
        public bool IsF { get { return Vk >= 0x70 && Vk <= 0x87; } }

        static string Name(int v)
        {
            if (v >= 0x70 && v <= 0x87) return "F" + (v - 0x6F);
            if ((v >= '0' && v <= '9') || (v >= 'A' && v <= 'Z')) return ((char)v).ToString();
            if (v >= 0x60 && v <= 0x69) return "Num " + (v - 0x60);
            switch (v)
            {
                case 0x13: return "Pause"; case 0x91: return "Scroll Lock"; case 0x2C: return "Print Screen"; case 0x2D: return "Insert"; case 0x24: return "Home"; case 0x23: return "End"; case 0x21: return "Page Up"; case 0x22: return "Page Down";
                case 0x20: return "Space"; case 0xC0: return "`"; case 0x25: return "←"; case 0x26: return "↑"; case 0x27: return "→"; case 0x28: return "↓"; case 0xBB: return "="; case 0xBD: return "-"; case 0xBC: return ","; case 0xBE: return "."; case 0xBF: return "/"; case 0xDC: return "\\";
            }
            return null;
        }
        public List<string> Parts()
        {
            List<string> p = new List<string>(); if (Vk == 0) return p;
            if ((Mods & 8) != 0) p.Add("Win"); if ((Mods & 2) != 0) p.Add("Ctrl"); if ((Mods & 1) != 0) p.Add("Alt"); if ((Mods & 4) != 0) p.Add("Shift"); p.Add(Name(Vk) ?? "?"); return p;
        }
        public override string ToString() { return string.Join(" + ", Parts().ToArray()); }

        public static bool TryRead(string s, out Combo c)
        {
            c = new Combo(); string[] p = s.Split(','); int m, v;
            if (p.Length != 2 || !int.TryParse(p[0], out m) || !int.TryParse(p[1], out v)) return false;
            c = new Combo(m & 15, v); return c.Problem() == null;
        }

        // null = dùng được; khác null = lý do không dùng được.
        public string Problem()
        {
            if (Vk == 0 || Name(Vk) == null) return "Phím này không dùng được, chọn phím khác nhé.";
            bool alone = IsF || Vk == 0x13 || Vk == 0x91 || Vk == 0x2D;
            if ((Mods & 11) == 0 && !alone) return "Phím " + ToString() + " dùng để gõ chữ, phải kèm Ctrl, Alt hoặc Win.";
            if (Mods == 8 && (Vk == 'L' || Vk == 'D' || Vk == 'E' || Vk == 'R' || Vk == 'V')) return ToString() + " Windows đang cần, chọn phím khác nhé.";
            if (Mods == 1 && Vk == 0x73) return "Alt + F4 dùng để tắt phần mềm, chọn phím khác nhé.";
            if (Mods == 2 && "ACVXZSNOPWDFY".IndexOf((char)Vk) >= 0 && Vk < 0x60) return ToString() + " phần mềm nào cũng cần, chọn phím khác nhé.";
            return null;
        }

        // Phím này đang được phần mềm nào dùng (theo phím mặc định của các hãng).
        public string Used()
        {
            if (Mods == 8 && Vk == 'T') return "lướt các nút trên taskbar";
            if (Mods != 0) return null;
            switch (Vk - 0x6F)
            {
                case 1: return "trợ giúp của hầu hết phần mềm";
                case 2: return "đổi tên file (Windows), Cut (Illustrator, Photoshop)";
                case 3: return "Tìm sâu (app này), tìm chữ (trình duyệt), Copy (Photoshop)";
                case 4: return "Paste (Photoshop), lặp lại thao tác (Excel)";
                case 5: return "tải lại trang web, bảng Brushes (Illustrator, Photoshop)";
                case 6: return "bảng Color (Illustrator, Photoshop)";
                case 7: return "bảng Layers (Illustrator, Photoshop)";
                case 8: return "bảng Info (Photoshop)";
                case 9: return "bảng Actions (Photoshop)";
                case 11: return "xem toàn màn hình (trình duyệt)";
                case 12: return "Revert (Illustrator, Photoshop), Save As (Word, Excel)";
            }
            return null;
        }
    }

    // Phím tắt toàn hệ thống. Phím nào Windows hoặc phần mềm khác đã giữ (như Win + T của taskbar) thì "chặn" bằng hook.
    class HotKey
    {
        delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential)] struct KBD { public uint vk, scan, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public int x, y; }
        [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc p, IntPtr mod, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
        [DllImport("user32.dll")] static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr proc);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int vk);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);

        const uint CHANGE = 0x8001;
        public static HotKey Current;
        readonly Action pressed; readonly HookProc proc; readonly ManualResetEvent ready = new ManualResetEvent(false);
        readonly object gate = new object();
        List<Combo> want = new List<Combo>();       // phím người dùng chọn
        volatile Combo[] hooked = new Combo[0];     // những phím phải chặn bằng hook
        volatile Action<Combo> capture;             // đang chờ người dùng nhấn phím mới trong Cài đặt
        IntPtr hook = IntPtr.Zero; uint thread; int held, registered;

        public HotKey(Action pressed)
        {
            this.pressed = pressed; proc = OnKey; Current = this;
            Thread t = new Thread(Loop);
            t.IsBackground = true; t.Name = "hotkey"; t.Priority = ThreadPriority.AboveNormal;
            t.Start(); ready.WaitOne(3000);
        }

        public void Apply(IEnumerable<Combo> keys) { lock (gate) want = new List<Combo>(keys); PostThreadMessage(thread, CHANGE, IntPtr.Zero, IntPtr.Zero); }
        public void Capture(Action<Combo> got) { capture = got; PostThreadMessage(thread, CHANGE, IntPtr.Zero, IntPtr.Zero); }

        void Loop()
        {
            MSG m; thread = GetCurrentThreadId(); PeekMessage(out m, IntPtr.Zero, 0, 0, 0); ready.Set();
            SetTimer(IntPtr.Zero, IntPtr.Zero, 60000, IntPtr.Zero);
            while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
            {
                if (m.message == 0x0312) Fire();
                else if (m.message == CHANGE) Setup();
                else if (m.message == 0x0113 && held == 0 && hook != IntPtr.Zero)
                {
                    if (hooked.Length == 0 && capture == null) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; continue; }
                    // Windows có thể âm thầm gỡ hook khi máy bận nặng, nên gắn lại đều đặn.
                    IntPtr old = hook, fresh = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
                    if (fresh != IntPtr.Zero) { hook = fresh; UnhookWindowsHookEx(old); }
                }
            }
        }

        void Setup()
        {
            for (int i = 1; i <= registered; i++) UnregisterHotKey(IntPtr.Zero, i);
            List<Combo> keys, rest = new List<Combo>(); lock (gate) keys = want; registered = keys.Count;
            for (int i = 0; i < keys.Count; i++) if (!RegisterHotKey(IntPtr.Zero, i + 1, (uint)keys[i].Mods | 0x4000, (uint)keys[i].Vk)) rest.Add(keys[i]);
            hooked = rest.ToArray(); bool need = rest.Count > 0 || capture != null;
            if (need && hook == IntPtr.Zero) hook = SetWindowsHookEx(13, proc, GetModuleHandle(null), 0);
            else if (!need && hook != IntPtr.Zero && held == 0) { UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
        }

        static bool Down(int vk) { return (GetAsyncKeyState(vk) & 0x8000) != 0; }
        static int Mods() { return (Down(0x12) ? 1 : 0) | (Down(0x11) ? 2 : 0) | (Down(0x10) ? 4 : 0) | (Down(0x5B) || Down(0x5C) ? 8 : 0); }

        IntPtr OnKey(int code, IntPtr w, IntPtr l)
        {
            if (code >= 0)
            {
                int vk = (int)((KBD)Marshal.PtrToStructure(l, typeof(KBD))).vk, msg = w.ToInt32(); bool down = msg == 0x0100 || msg == 0x0104;
                if (vk == held && held != 0) { if (!down) held = 0; return new IntPtr(1); }     // đã nhận phím này rồi: nuốt luôn phần lặp và lúc nhả
                if (down && vk != 0xE8)
                {
                    Action<Combo> cap = capture;
                    if (cap != null)
                    {
                        if (!((vk >= 0x10 && vk <= 0x12) || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C))
                        {
                            Combo c = new Combo(Mods(), vk); held = vk; if ((c.Mods & 9) != 0) Native.DummyKey();
                            ThreadPool.QueueUserWorkItem(delegate { cap(c); }); return new IntPtr(1);
                        }
                    }
                    else foreach (Combo c in hooked)
                        if (c.Vk == vk && c.Mods == Mods()) { held = vk; if ((c.Mods & 9) != 0) Native.DummyKey(); Fire(); return new IntPtr(1); }
                }
            }
            return CallNextHookEx(hook, code, w, l);
        }

        void Fire() { if (capture == null) ThreadPool.QueueUserWorkItem(delegate { pressed(); }); }
    }
}
