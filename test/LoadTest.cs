// Loads a .NET assembly from a byte array, which is what AmsiAsmCapture records.
//
// Build (no Visual Studio needed):
//   C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /out:LoadTest.exe LoadTest.cs
// Run:
//   LoadTest.exe C:\path\to\Some.dll
//
// LoadTest.exe is not in the default ProcessFilter, so add it first, e.g.
//   Set-ItemProperty HKLM:\SOFTWARE\AmsiAsmCapture ProcessFilter 'w3wp.exe;LoadTest.exe'

using System;
using System.IO;
using System.Reflection;

class LoadTest
{
    static int Main(string[] args)
    {
        string path = args.Length > 0 ? args[0] : typeof(LoadTest).Assembly.Location;
        byte[] bytes = File.ReadAllBytes(path);
        Assembly asm = Assembly.Load(bytes);
        Console.WriteLine("Loaded " + asm.FullName + " (" + bytes.Length + " bytes) from memory.");
        Console.WriteLine("Check captures.tsv in the output folder.");
        return 0;
    }
}
