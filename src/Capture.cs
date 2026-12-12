using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Text;

namespace AmsiAsmCapture
{
    // Copies a PE image out of an AMSI stream, saves it once per SHA256 and logs every load.
    internal static class Capture
    {
        private const int E_NOT_SUFFICIENT_BUFFER = unchecked((int)0x8007007A);
        private const int ReadChunk = 1024 * 1024;

        internal const string LogHeader =
            "utc_time\tpid\tprocess\tapp_pool\tamsi_app\tcontent_name\tsize\tsha256\tsaved_as\tstatus";

        internal static void Run(IAmsiStream stream, Settings settings)
        {
            long size;
            if (!TryGetInt64(stream, AmsiAttribute.ContentSize, out size)) return;
            if (size < 0x40 || size > settings.MaxBytes || size > int.MaxValue) return;

            byte[] data = ReadContent(stream, (int)size);
            if (data == null || !LooksLikePe(data)) return;

            string hash = Sha256Hex(data);
            string savedPath = Path.Combine(settings.OutputDir, hash + ".bin");
            string status = Save(data, savedPath);

            string[] fields = new string[]
            {
                DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture),
                settings.Pid.ToString(CultureInfo.InvariantCulture),
                Clean(settings.ProcessName),
                Clean(settings.AppPool),
                Clean(GetString(stream, AmsiAttribute.AppName)),
                Clean(GetString(stream, AmsiAttribute.ContentName)),
                size.ToString(CultureInfo.InvariantCulture),
                hash,
                Clean(savedPath),
                status
            };
            AppendLog(settings.OutputDir, string.Join("\t", fields));
        }

        // Returns null when the content does not start with "MZ", so scripts
        // and other buffers are never copied in full.
        private static byte[] ReadContent(IAmsiStream stream, int size)
        {
            IntPtr address;
            if (TryGetPointer(stream, AmsiAttribute.ContentAddress, out address) && address != IntPtr.Zero)
            {
                if (Marshal.ReadByte(address, 0) != (byte)'M' || Marshal.ReadByte(address, 1) != (byte)'Z')
                    return null;
                byte[] copy = new byte[size];
                Marshal.Copy(address, copy, 0, size);
                return copy;
            }

            IntPtr buffer = Marshal.AllocHGlobal(ReadChunk);
            try
            {
                byte[] data = new byte[size];
                int pos = 0;
                bool headerChecked = false;
                while (pos < size)
                {
                    // Read 2 bytes first so non-PE content is rejected cheaply.
                    uint want = (uint)Math.Min(size - pos, headerChecked ? ReadChunk : 2 - pos);
                    uint got;
                    int hr = stream.Read((ulong)pos, want, buffer, out got);
                    if (hr < 0 || got == 0 || got > want) return null;
                    Marshal.Copy(buffer, data, pos, (int)got);
                    pos += (int)got;
                    if (!headerChecked && pos >= 2)
                    {
                        if (data[0] != (byte)'M' || data[1] != (byte)'Z') return null;
                        headerChecked = true;
                    }
                }
                return data;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        internal static bool LooksLikePe(byte[] data)
        {
            if (data.Length < 0x40 || data[0] != (byte)'M' || data[1] != (byte)'Z') return false;
            int lfanew = BitConverter.ToInt32(data, 0x3C);
            if (lfanew < 0 || lfanew > data.Length - 4) return false;
            return data[lfanew] == (byte)'P' && data[lfanew + 1] == (byte)'E' &&
                   data[lfanew + 2] == 0 && data[lfanew + 3] == 0;
        }

        internal static string Sha256Hex(byte[] data)
        {
            byte[] digest;
            using (SHA256CryptoServiceProvider sha = new SHA256CryptoServiceProvider())
            {
                digest = sha.ComputeHash(data);
            }
            StringBuilder sb = new StringBuilder(64);
            foreach (byte b in digest)
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        // "new", "dup" (already saved) or "error:<win32 code>"
        internal static string Save(byte[] data, string path)
        {
            bool created = false;
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    fs.Write(data, 0, data.Length);
                }
                return "new";
            }
            catch (IOException ex)
            {
                int code = ex.HResult & 0xFFFF;
                if (!created && (code == 80 || code == 183)) return "dup";
                TryDelete(path, created);
                return "error:" + code.ToString(CultureInfo.InvariantCulture);
            }
            catch (UnauthorizedAccessException)
            {
                TryDelete(path, created);
                return "error:5";
            }
        }

        private static void TryDelete(string path, bool created)
        {
            if (!created) return;
            try
            {
                File.Delete(path);
            }
            catch
            {
            }
        }

        // Opens with FILE_APPEND_DATA only, so writes from several w3wp
        // processes land at the end of the file without overwriting each other.
        internal static void AppendLog(string outputDir, string line)
        {
            string logPath = Path.Combine(outputDir, "captures.tsv");
            using (FileStream fs = new FileStream(logPath, FileMode.Append, FileSystemRights.AppendData,
                                                  FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.None))
            {
                string text = (fs.Position == 0 ? LogHeader + "\r\n" : string.Empty) + line + "\r\n";
                byte[] bytes = new UTF8Encoding(false).GetBytes(text);
                fs.Write(bytes, 0, bytes.Length);
            }
        }

        private static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
        }

        private static bool TryGetInt64(IAmsiStream stream, AmsiAttribute attribute, out long value)
        {
            value = 0;
            IntPtr buf = Marshal.AllocHGlobal(8);
            try
            {
                uint got;
                int hr = stream.GetAttribute(attribute, 8, buf, out got);
                if (hr < 0 || got != 8) return false;
                value = Marshal.ReadInt64(buf);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private static bool TryGetPointer(IAmsiStream stream, AmsiAttribute attribute, out IntPtr value)
        {
            value = IntPtr.Zero;
            IntPtr buf = Marshal.AllocHGlobal(IntPtr.Size);
            try
            {
                uint got;
                int hr = stream.GetAttribute(attribute, (uint)IntPtr.Size, buf, out got);
                if (hr < 0 || got != (uint)IntPtr.Size) return false;
                value = Marshal.ReadIntPtr(buf);
                return true;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }

        private static string GetString(IAmsiStream stream, AmsiAttribute attribute)
        {
            uint needed;
            int hr = stream.GetAttribute(attribute, 0, IntPtr.Zero, out needed);
            if (hr != E_NOT_SUFFICIENT_BUFFER || needed == 0 || needed > 65536) return string.Empty;

            IntPtr buf = Marshal.AllocHGlobal((int)needed + 2);
            try
            {
                Marshal.WriteInt16(buf, (int)needed, 0);
                hr = stream.GetAttribute(attribute, needed, buf, out needed);
                if (hr < 0) return string.Empty;
                return Marshal.PtrToStringUni(buf) ?? string.Empty;
            }
            finally
            {
                Marshal.FreeHGlobal(buf);
            }
        }
    }
}
