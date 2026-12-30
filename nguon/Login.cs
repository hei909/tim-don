// Mật khẩu server: cất trong kho mật khẩu của Windows (Credential Manager), Windows mã hóa theo tài khoản đang dùng máy.
// App không ghi mật khẩu ra file. Mỗi lần mở app thì lấy ra để tự đăng nhập.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace TimDon
{
    static class Login
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CRED
        {
            public int Flags, Type; public string Target, Comment; public System.Runtime.InteropServices.ComTypes.FILETIME Written;
            public int Size; public IntPtr Blob; public int Persist, Count; public IntPtr Attributes; public string Alias, User;
        }
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredWriteW(ref CRED c, int flags);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredReadW(string target, int type, int flags, out IntPtr c);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CredDeleteW(string target, int type, int flags);
        [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);
        const int OWN = 1, NET = 2;      // OWN: mục riêng của app, đọc lại được để tự đăng nhập. NET: mục của Windows, để cả Explorer cũng vào thẳng được.

        static string Host(string server) { return server.Trim('\\').ToLowerInvariant(); }
        static string Key(string server) { return "TimDon:" + Host(server); }
        static readonly HashSet<string> done = new HashSet<string>(), wrong = new HashSet<string>();      // đã nối trong lần chạy này; mật khẩu đã lưu bị server từ chối

        static bool Write(string target, int type, string user, string pass)
        {
            byte[] b = Encoding.Unicode.GetBytes(pass); IntPtr p = Marshal.AllocCoTaskMem(b.Length + 2);
            try { Marshal.Copy(b, 0, p, b.Length); CRED c = new CRED { Type = type, Persist = type == OWN ? 2 : 3, Target = target, User = user, Blob = p, Size = b.Length }; return CredWriteW(ref c, 0); }
            finally { for (int i = 0; i < b.Length; i++) { Marshal.WriteByte(p, i, 0); b[i] = 0; } Marshal.FreeCoTaskMem(p); }
        }
        public static bool Save(string server, string user, string pass)
        {
            lock (known) known.Clear(); bool a = Write(Key(server), OWN, user, pass), b = Write(server.Trim('\\'), NET, user, pass); lock (done) { wrong.Remove(Host(server)); done.Add(Host(server)); } return a || b;
        }
        static bool Read(string server, out string user, out string pass)
        {
            user = pass = null; IntPtr p; if (!CredReadW(Key(server), OWN, 0, out p)) return false;
            try { CRED c = (CRED)Marshal.PtrToStructure(p, typeof(CRED)); user = c.User; pass = c.Size > 0 ? Marshal.PtrToStringUni(c.Blob, c.Size / 2) : ""; return !string.IsNullOrEmpty(user); } finally { CredFree(p); }
        }
        static readonly Dictionary<string, bool> known = new Dictionary<string, bool>();
        public static bool Saved(string server)
        {
            string h = Host(server); bool v; lock (known) if (known.TryGetValue(h, out v)) return v; IntPtr p; v = CredReadW(Key(server), OWN, 0, out p); if (v) CredFree(p); lock (known) known[h] = v; return v;
        }
        public static bool Wrong(string server) { lock (done) return wrong.Contains(Host(server)); }
        public static void Forget(string server) { CredDeleteW(Key(server), OWN, 0); CredDeleteW(server.Trim('\\'), NET, 0); lock (known) known.Clear(); lock (done) { wrong.Remove(Host(server)); done.Remove(Host(server)); } }

        // Tự đăng nhập bằng mật khẩu đã lưu, mỗi lần mở app làm một lần cho mỗi server. again: server vừa đòi đăng nhập, thử lại.
        // Trả về 0: nối xong hoặc không có gì để làm. Khác 0: mã lỗi của Windows. Sai mật khẩu thì thôi hẳn, không thử tiếp để khỏi bị khóa tài khoản.
        public static int Auto(string server, bool again)
        {
            if (!server.StartsWith("\\\\")) return 0; string h = Host(server), user, pass; lock (done) if (wrong.Contains(h) || (!again && done.Contains(h))) return 0;
            if (!Read(server, out user, out pass)) return 0; int rc = Native.ConnectAs(server, user, pass);
            lock (done) { if (rc == 0 || rc == 1219) { done.Add(h); return 0; } if (Native.IsLoginError(rc)) wrong.Add(h); } return rc;      // 1219: Windows đã nối sẵn rồi
        }
        // Người dùng vừa gõ mật khẩu. Đang nối sẵn thì Windows không cho đăng nhập chồng lên (1219): thử mật khẩu qua địa chỉ IP của server, đúng thì mới lưu.
        public static int Try(string server, string user, string pass, out string name, out bool sure)
        {
            sure = true; int rc = Native.Connect(server, user, pass, out name); if (rc != 1219) return rc; string host = server.Trim('\\'); string[] names = user.IndexOf('\\') >= 0 || user.IndexOf('@') >= 0 ? new string[] { user } : new string[] { host + "\\" + user, user }; name = names[0];
            string ip = null; try { foreach (System.Net.IPAddress a in System.Net.Dns.GetHostAddresses(host)) if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork) { ip = a.ToString(); break; } } catch (Exception) { }
            if (ip == null || ip == host) { sure = false; return 0; } foreach (string u in names) { rc = Native.ConnectAs("\\\\" + ip, u, pass); if (rc == 0) { name = u; Native.Leave("\\\\" + ip); return 0; } if (!Native.IsLoginError(rc) || rc == 1219) { sure = false; return 0; } } return rc;      // không thử được thì cứ lưu, lần mở sau sẽ biết
        }
        public static bool Retry(string server) { return Saved(server) && !Wrong(server) && Auto(server, true) == 0; }
    }
}
