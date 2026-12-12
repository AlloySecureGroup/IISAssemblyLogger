using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace AmsiAsmCapture
{
    // Read once per process from HKLM\SOFTWARE\AmsiAsmCapture (64-bit view,
    // so 32-bit app pools share the same settings).
    //   OutputDir      REG_SZ     default C:\ProgramData\AmsiAsmCapture
    //   ProcessFilter  REG_SZ     ';'-separated exe names, default "w3wp.exe", "*" = all
    //   MaxSizeMB      REG_DWORD  largest image to save, default 64
    internal sealed class Settings
    {
        internal const string ConfigKey = @"SOFTWARE\AmsiAsmCapture";
        internal const string DefaultOutputDir = @"C:\ProgramData\AmsiAsmCapture";

        public string OutputDir;
        public bool ProcessAllowed;
        public long MaxBytes;
        public int Pid;
        public string ProcessName;
        public string AppPool;

        public static Settings Load()
        {
            Settings s = new Settings();
            s.OutputDir = DefaultOutputDir;
            s.MaxBytes = 64L * 1024 * 1024;
            s.ProcessName = string.Empty;
            s.AppPool = string.Empty;

            using (Process p = Process.GetCurrentProcess())
            {
                s.Pid = p.Id;
                try
                {
                    s.ProcessName = Path.GetFileName(p.MainModule.FileName);
                }
                catch
                {
                    s.ProcessName = p.ProcessName + ".exe";
                }
            }

            string filter = "w3wp.exe";
            int maxMb = 64;

            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey key = hklm.OpenSubKey(ConfigKey))
            {
                if (key != null)
                {
                    string value = key.GetValue("ProcessFilter") as string;
                    if (!string.IsNullOrEmpty(value)) filter = value;

                    value = key.GetValue("OutputDir") as string;
                    if (!string.IsNullOrEmpty(value)) s.OutputDir = value;

                    object mb = key.GetValue("MaxSizeMB");
                    if (mb is int && (int)mb > 0) maxMb = (int)mb;
                }
            }

            s.ProcessAllowed = MatchesFilter(s.ProcessName, filter);
            if (!s.ProcessAllowed) return s;

            s.OutputDir = s.OutputDir.TrimEnd('\\', '/');
            s.MaxBytes = (long)maxMb * 1024 * 1024;
            s.AppPool = FindAppPoolName();

            try
            {
                Directory.CreateDirectory(s.OutputDir);
            }
            catch
            {
                // The install script creates it; app pools may not have rights to.
            }
            return s;
        }

        internal static bool MatchesFilter(string exeName, string filter)
        {
            foreach (string raw in filter.Split(';'))
            {
                string item = raw.Trim();
                if (item == "*") return true;
                if (item.Length > 0 && string.Equals(item, exeName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        // IIS sets APP_POOL_ID in w3wp; the command line also has: -ap "PoolName"
        private static string FindAppPoolName()
        {
            string pool = Environment.GetEnvironmentVariable("APP_POOL_ID");
            if (!string.IsNullOrEmpty(pool)) return pool;

            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (string.Equals(args[i], "-ap", StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return string.Empty;
        }
    }
}
