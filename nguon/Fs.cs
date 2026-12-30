// Đọc folder và copy file: dùng thẳng bộ copy của Windows (CopyFileEx) nên giữ ngày giờ, chạy được đường dẫn dài, dừng được giữa chừng.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace TimDon
{
    class FsItem
    {
        public string Name, Path; public bool IsDir, On; public long Size; public DateTime Time, Born; public int Files = -1; public uint Attr; public long Stamp;    // Stamp: giờ sửa (UTC) dạng Ticks
        public FsItem Clone() { return (FsItem)MemberwiseClone(); }
    }

    static class Fs
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct FIND
        {
            public uint attr; public uint c1, c2, a1, a2, w1, w2; public uint sizeHigh, sizeLow, r0, r1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string alt;
        }
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr FindFirstFileExW(string p, int level, out FIND d, int op, IntPtr filter, int flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool FindNextFileW(IntPtr h, out FIND d);
        [DllImport("kernel32.dll")] static extern bool FindClose(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CreateDirectoryW(string p, IntPtr s);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern uint GetFileAttributesW(string p);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool SetFileAttributesW(string p, uint a);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetDiskFreeSpaceExW(string p, out ulong free, out ulong total, out ulong all);
        public delegate uint Progress(long total, long done, long st, long sd, uint stream, uint why, IntPtr a, IntPtr b, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CopyFileExW(string a, string b, Progress p, IntPtr data, ref int cancel, uint flags);

        // Đường dẫn kiểu \\?\ để không bị giới hạn 260 ký tự.
        public static string Long(string p)
        {
            if (p.StartsWith(@"\\?\")) return p;
            if (p.EndsWith(":")) p += "\\";
            return p.StartsWith(@"\\") ? @"\\?\UNC\" + p.Substring(2) : @"\\?\" + p;
        }
        public static bool Exists(string p) { return GetFileAttributesW(Long(p)) != 0xFFFFFFFF; }
        public static bool IsDir(string p) { uint a = GetFileAttributesW(Long(p)); return a != 0xFFFFFFFF && (a & 16) != 0; }
        public static long Free(string dir) { ulong f, t, a; return GetDiskFreeSpaceExW(dir.EndsWith("\\") ? dir : dir + "\\", out f, out t, out a) ? (long)Math.Min(f, long.MaxValue) : -1; }

        public static bool Junk(string n)
        {
            string s = n.ToLowerInvariant();
            return s == "thumbs.db" || s == "desktop.ini" || s == ".ds_store" || s.StartsWith("~ai-") || s.StartsWith("~$") || s.StartsWith("~timdon-") || s.StartsWith("._");
        }

        const long FILETIME0 = 504911232000000000L;

        // Đọc thô, giữ nguyên thứ tự server trả về. Level 1 + cờ 2: Windows xin cả mẻ lớn mỗi lượt nên qua mạng nhanh hơn hẳn.
        public static List<FsItem> Scan(string dir)
        {
            List<FsItem> r = new List<FsItem>(); FIND d; string b = dir.TrimEnd('\\') + "\\";
            IntPtr h = FindFirstFileExW(Long(dir).TrimEnd('\\') + "\\*", 1, out d, 0, IntPtr.Zero, 2);
            if (h == new IntPtr(-1))
            {
                int e = Marshal.GetLastWin32Error(); if (e == 2 || e == 18) return r;
                throw new IOException(Native.Explain(e), unchecked((int)(0x80070000 | (uint)e)));
            }
            try
            {
                do
                {
                    if (d.name == "." || d.name == "..") continue; bool dr = (d.attr & 16) != 0;
                    long ft = ((long)d.w2 << 32) | d.w1; DateTime t = DateTime.MinValue; try { if (ft > 0) t = DateTime.FromFileTime(ft); } catch (ArgumentOutOfRangeException) { }
                    long bt = ((long)d.c2 << 32) | d.c1; DateTime bn = DateTime.MinValue; try { if (bt > 0) bn = DateTime.FromFileTime(bt); } catch (ArgumentOutOfRangeException) { }
                    r.Add(new FsItem { Born = bn, Name = d.name, Path = b + d.name, IsDir = dr, Attr = d.attr, Size = dr ? 0 : ((long)d.sizeHigh << 32) | d.sizeLow, Time = t, Stamp = ft > 0 ? ft + FILETIME0 : 0 });
                } while (FindNextFileW(h, out d));
            }
            finally { FindClose(h); }
            return r;
        }
        public static List<FsItem> List(string dir)
        {
            List<FsItem> r = Scan(dir); r.RemoveAll(delegate(FsItem i) { return Junk(i.Name); });
            r.Sort(delegate(FsItem x, FsItem y) { return x.IsDir != y.IsDir ? (x.IsDir ? -1 : 1) : Natural(x.Name, y.Name); });
            return r;
        }
        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] static extern int StrCmpLogicalW(string a, string b);
        public static int Natural(string a, string b) { return StrCmpLogicalW(a, b); }

        // Đếm số file và dung lượng cả folder con.
        public static bool Measure(string dir, Func<bool> stop, ref int files, ref long size)
        {
            Stack<string> s = new Stack<string>(); s.Push(dir);
            while (s.Count > 0)
            {
                if (stop()) return false;
                List<FsItem> l; try { l = Scan(s.Pop()); } catch (IOException) { continue; }
                foreach (FsItem i in l) if (Junk(i.Name)) continue; else if (i.IsDir) s.Push(i.Path); else { files++; size += i.Size; }
            }
            return true;
        }

        // Folder con khi copy: tạo thẳng, có rồi thì thôi, khỏi hỏi trước.
        public static void MakeDirQuick(string p) { if (!CreateDirectoryW(Long(p), IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); if (e != 183 && e != 80) MakeDir(p); } }
        public static void MakeDir(string p)
        {
            if (IsDir(p)) return;
            string up = System.IO.Path.GetDirectoryName(p.TrimEnd('\\'));
            if (!string.IsNullOrEmpty(up) && !IsDir(up)) MakeDir(up);
            if (!CreateDirectoryW(Long(p), IntPtr.Zero)) { int e = Marshal.GetLastWin32Error(); if (e != 183) throw new IOException("Không tạo được folder " + p + ": " + Native.Explain(e)); }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool MoveFileExW(string a, string b, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool DeleteFileW(string p);

        // Ghi đè thì copy ra file tạm bên cạnh trước, xong hẳn mới thay file cũ: rớt mạng giữa chừng vẫn còn bản cũ.
        public static int CopyOne(string from, string to, bool overwrite, Progress p)
        {
            int cancel = 0;
            int first = CopyFileExW(Long(from), Long(to), p, IntPtr.Zero, ref cancel, 1u) ? 0 : Marshal.GetLastWin32Error();      // thử copy luôn, đỡ một lượt hỏi "có file chưa"
            if (!overwrite || (first != 80 && first != 183)) return first; cancel = 0;
            string tmp = to.Substring(0, to.LastIndexOf('\\') + 1) + "~timdon-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp"; int e = 0;
            if (!CopyFileExW(Long(from), Long(tmp), p, IntPtr.Zero, ref cancel, 1u)) e = Marshal.GetLastWin32Error();
            else
            {
                uint a = GetFileAttributesW(Long(to)); if (a != 0xFFFFFFFF && (a & 1) != 0) SetFileAttributesW(Long(to), a & ~1u);
                if (MoveFileExW(Long(tmp), Long(to), 1u)) return 0; e = Marshal.GetLastWin32Error();
            }
            uint t = GetFileAttributesW(Long(tmp)); if (t != 0xFFFFFFFF) { if ((t & 1) != 0) SetFileAttributesW(Long(tmp), t & ~1u); DeleteFileW(Long(tmp)); }
            return e == 0 ? 1 : e;
        }

        // Mở để đọc mà không giữ file: máy khác vẫn lưu, đổi tên, xóa được trong lúc mình đang xem.
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string p, uint access, int share, IntPtr sec, int mode, int flags, IntPtr t);
        public static FileStream OpenRead(string path, int buffer)
        {
            Microsoft.Win32.SafeHandles.SafeFileHandle h = CreateFileW(Long(path), 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h.IsInvalid) { int e = Marshal.GetLastWin32Error(); h.Dispose(); throw new IOException(Native.Explain(e)); } return new FileStream(h, FileAccess.Read, buffer);
        }

        // Tên có dùng được cho file / folder trong Windows không? null = được.
        public static string BadName(string n)
        {
            if (n.Trim().Length == 0) return "Chưa có tên.";
            if (n.IndexOfAny(new char[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0) return "Tên không được có các ký tự \\ / : * ? \" < > |";
            foreach (char c in n) if (c < 32) return "Tên có ký tự lạ, gõ lại nhé.";
            if (n.EndsWith(".") || n.EndsWith(" ")) return "Tên không được kết thúc bằng dấu chấm hoặc dấu cách.";
            string b = n.Split('.')[0].Trim().ToUpperInvariant();
            if (b == "CON" || b == "PRN" || b == "AUX" || b == "NUL" || (b.Length == 4 && (b.StartsWith("COM") || b.StartsWith("LPT")) && b[3] >= '1' && b[3] <= '9')) return "\"" + b + "\" là tên Windows cấm dùng.";
            if (n.Length > 240) return "Tên dài quá."; return null;
        }
        // Trả về null nếu xong, ngược lại là lý do.
        public static string NewDir(string path)
        {
            if (CreateDirectoryW(Long(path), IntPtr.Zero)) return null; int e = Marshal.GetLastWin32Error();
            return e == 183 || e == 80 ? "Đã có folder hoặc file tên này." : e == 5 ? "Không có quyền tạo folder ở đây." : Native.Explain(e);
        }
        public static string Rename(string from, string to)
        {
            if (MoveFileExW(Long(from), Long(to), 0u)) return null; int e = Marshal.GetLastWin32Error();
            switch (e)
            {
                case 183: case 80: return "Đã có file hoặc folder tên này.";
                case 2: case 3: return "Không còn thấy file này, có thể ai đó vừa đổi tên hoặc chuyển đi.";
                case 32: case 33: return "File đang mở ở đâu đó. Đóng lại rồi đổi tên.";
                case 5: return "Không đổi được: file đang mở, hoặc không có quyền sửa.";
            }
            return Native.Explain(e);
        }

        // Xóa trên server: chuyển vào một folder ẩn ngay cạnh đó, hết giờ hoàn tác mới xóa thật. Chuyển được trọn vẹn thì mới tính là xóa, file đang mở thì để nguyên.
        public const string BIN = "~timdon-xoa-";
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool RemoveDirectoryW(string p);
        public static string NewBin(string dir) { string b = dir + "\\" + BIN + Guid.NewGuid().ToString("N").Substring(0, 8), e = NewDir(b); if (e != null) throw new IOException(e); SetFileAttributesW(Long(b), 2); return b; }
        public static void DropBin(string bin) { if (IsBin(bin)) RemoveDirectoryW(Long(bin)); }       // chỉ bỏ khi đã trống
        static bool IsBin(string p) { return p.Substring(p.LastIndexOf('\\') + 1).StartsWith(BIN, StringComparison.Ordinal); }
        public static int Wipe(string bin) { if (!IsBin(bin)) return -1; return WipeIn(bin, 0); }
        static int WipeIn(string dir, int depth)
        {
            int bad = 0; if (depth > 60) return 1; List<FsItem> l; try { l = Scan(dir); } catch (IOException) { return 1; }
            foreach (FsItem i in l)
            {
                if (i.IsDir && (i.Attr & 0x400) == 0) { bad += WipeIn(i.Path, depth + 1); continue; } string p = Long(i.Path);
                if (i.IsDir ? RemoveDirectoryW(p) : DeleteFileW(p)) continue; SetFileAttributesW(p, 128); if (!(i.IsDir ? RemoveDirectoryW(p) : DeleteFileW(p))) bad++;
            }
            if (!RemoveDirectoryW(Long(dir))) { SetFileAttributesW(Long(dir), 16); if (!RemoveDirectoryW(Long(dir)) && bad == 0) bad = 1; } return bad;
        }

        // Tên chưa dùng: "DH057612 (2)", "DH057612 (3)"...
        public static string FreeName(string dir, string name, bool isDir)
        {
            string b = isDir ? name : System.IO.Path.GetFileNameWithoutExtension(name), x = isDir ? "" : System.IO.Path.GetExtension(name);
            for (int i = 2; ; i++) { string n = b + " (" + i + ")" + x; if (!Exists(dir + "\\" + n)) return n; }
        }
    }

    // Hộp chọn folder kiểu mới của Windows.
    static class FolderPick
    {
        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")] class Dialog { }
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint n, IntPtr f); void SetFileTypeIndex(uint i); void GetFileTypeIndex(out uint i); void Advise(IntPtr e, out uint c); void Unadvise(uint c);
            void SetOptions(uint o); void GetOptions(out uint o); void SetDefaultFolder(IShellItem i); void SetFolder(IShellItem i); void GetFolder(out IShellItem i); void GetCurrentSelection(out IShellItem i);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string s); void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string s);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string s); void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string s); void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string s);
            void GetResult(out IShellItem i);
        }
        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr a, ref Guid b, ref Guid c, out IntPtr d); void GetParent(out IShellItem p);
            void GetDisplayName(uint n, [MarshalAs(UnmanagedType.LPWStr)] out string s);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string p, IntPtr bc, ref Guid iid, out IShellItem i);

        public static string Ask(IWin32Window owner, string title, string start)
        {
            try
            {
                IFileDialog d = (IFileDialog)new Dialog(); uint o;
                d.GetOptions(out o); d.SetOptions(o | 0x20 | 0x40 | 0x800); d.SetTitle(title); d.SetOkButtonLabel("Chọn nơi này");
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start))
                    try { Guid g = typeof(IShellItem).GUID; IShellItem i; SHCreateItemFromParsingName(start, IntPtr.Zero, ref g, out i); d.SetFolder(i); } catch (Exception) { }
                if (d.Show(owner == null ? IntPtr.Zero : owner.Handle) != 0) return null;
                IShellItem r; string p; d.GetResult(out r); r.GetDisplayName(0x80058000, out p); return p;
            }
            catch (Exception ex)
            {
                Log.Write("pick", ex);
                using (FolderBrowserDialog f = new FolderBrowserDialog { Description = title, SelectedPath = start ?? "" }) return f.ShowDialog(owner) == DialogResult.OK ? f.SelectedPath : null;
            }
        }
    }
}
