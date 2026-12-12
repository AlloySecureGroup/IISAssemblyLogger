using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace AmsiAsmCapture
{
    // The AMSI provider. Windows creates it through COM (mscoree.dll hosts it)
    // and calls Scan for every buffer any AMSI client submits. It never blocks:
    // the result is always AMSI_RESULT_NOT_DETECTED.
    [ComVisible(true)]
    [Guid("6F28C987-E0C4-4A01-BA86-D4AB510B574C")]
    [ClassInterface(ClassInterfaceType.None)]
    [ProgId("AmsiAsmCapture.Provider")]
    public sealed class AsmCaptureProvider : IAntimalwareProvider
    {
        internal const string ProviderName = "AmsiAsmCapture Provider (.NET)";
        private const string AmsiProvidersKey = @"SOFTWARE\Microsoft\AMSI\Providers\";

        // AMSI does not free the display name, so it is allocated once and kept.
        private static readonly IntPtr NamePtr = Marshal.StringToCoTaskMemUni(ProviderName);
        private static readonly object InitLock = new object();
        private static volatile Settings settings;

        [ThreadStatic]
        private static bool inScan;

        public int Scan(IAmsiStream stream, out AmsiResult result)
        {
            result = AmsiResult.NotDetected;
            if (stream == null || inScan) return 0;

            inScan = true;
            try
            {
                Settings s = GetSettings();
                if (s != null && s.ProcessAllowed)
                    Capture.Run(stream, s);
            }
            catch
            {
                // Never let a capture failure affect the host process.
            }
            finally
            {
                inScan = false;
            }
            return 0;
        }

        public void CloseSession(ulong session)
        {
        }

        public int DisplayName(out IntPtr displayName)
        {
            displayName = NamePtr;
            return 0;
        }

        private static Settings GetSettings()
        {
            Settings s = settings;
            if (s != null) return s;
            lock (InitLock)
            {
                if (settings == null)
                {
                    try
                    {
                        settings = Settings.Load();
                    }
                    catch
                    {
                        Settings off = new Settings();
                        off.ProcessAllowed = false;
                        settings = off;
                    }
                }
                return settings;
            }
        }

        // regasm calls these after writing (or before removing) the COM class keys.
        // Each regasm bitness writes its own registry view, so run both.
        [ComRegisterFunction]
        private static void RegisterAmsiProvider(Type type)
        {
            if (type != typeof(AsmCaptureProvider)) return;
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(AmsiProvidersKey + type.GUID.ToString("B").ToUpperInvariant()))
            {
                key.SetValue(string.Empty, ProviderName);
            }
        }

        [ComUnregisterFunction]
        private static void UnregisterAmsiProvider(Type type)
        {
            if (type != typeof(AsmCaptureProvider)) return;
            Registry.LocalMachine.DeleteSubKeyTree(AmsiProvidersKey + type.GUID.ToString("B").ToUpperInvariant(), false);
        }
    }
}
