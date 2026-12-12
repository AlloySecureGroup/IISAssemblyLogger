// COM definitions from the Windows SDK amsi.h / amsi.idl.
using System;
using System.Runtime.InteropServices;

namespace AmsiAsmCapture
{
    public enum AmsiResult
    {
        Clean = 0,
        NotDetected = 1,
        BlockedByAdminStart = 0x4000,
        BlockedByAdminEnd = 0x4FFF,
        Detected = 32768
    }

    public enum AmsiAttribute
    {
        AppName = 0,
        ContentName = 1,
        ContentSize = 2,
        ContentAddress = 3,
        Session = 4
    }

    [ComImport]
    [Guid("3e47f2e5-81d4-4d3b-897f-545096770373")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAmsiStream
    {
        [PreserveSig]
        int GetAttribute(AmsiAttribute attribute, uint dataSize, IntPtr data, out uint retData);

        [PreserveSig]
        int Read(ulong position, uint size, IntPtr buffer, out uint readSize);
    }

    [ComImport]
    [Guid("b2cabfe3-fe04-42b1-a5df-08d483d4d125")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAntimalwareProvider
    {
        [PreserveSig]
        int Scan(IAmsiStream stream, out AmsiResult result);

        [PreserveSig]
        void CloseSession(ulong session);

        [PreserveSig]
        int DisplayName(out IntPtr displayName);
    }
}
