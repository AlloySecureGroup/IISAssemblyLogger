using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("AmsiAsmCapture")]
[assembly: AssemblyDescription("AMSI provider that saves assemblies loaded from byte arrays")]
[assembly: AssemblyProduct("AmsiAsmCapture")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

// Only AsmCaptureProvider is exposed to COM.
[assembly: ComVisible(false)]
