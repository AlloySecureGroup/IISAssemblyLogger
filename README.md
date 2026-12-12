# AmsiAsmCapture (.NET Framework 4.8, C# 5)

An AMSI provider for IIS servers, written in C# 5 for .NET Framework 4.8. It
saves every assembly loaded from a byte array (`Assembly.Load(byte[])`) to disk,
with its SHA256 hash and a log line saying which worker process and app pool
loaded it.

## How it works

1. In .NET Framework 4.8, the CLR passes the full assembly buffer to AMSI
   (`AmsiScanBuffer`) before it loads an assembly from bytes.
2. Windows calls every registered AMSI provider with that buffer. This provider
   is a COM class (`AsmCaptureProvider`, CLSID
   `{6F28C987-E0C4-4A01-BA86-D4AB510B574C}`). It is registered with `regasm`,
   so `mscoree.dll` hosts it in each process.
3. If the buffer is a PE image (MZ and PE headers), the provider saves it as
   `<sha256>.bin`, once per hash, and appends a line to `captures.tsv`.
4. It never blocks anything. `Scan` always returns `AMSI_RESULT_NOT_DETECTED`,
   and Defender or your antivirus keeps scanning as usual.

## Requirements

- Windows Server 2016 or later (or Windows 10/11) with IIS
- .NET Framework 4.8
- Administrator rights to install

No Visual Studio or SDK is needed. The build uses the C# 5 compiler (`csc.exe`)
that ships with .NET Framework.

## Files

| Path | What it is |
|---|---|
| `src/AmsiInterop.cs` | `IAntimalwareProvider` and `IAmsiStream` COM definitions |
| `src/AsmCaptureProvider.cs` | The provider class, plus registration hooks for `regasm` |
| `src/Capture.cs` | Reads the buffer, checks the PE header, hashes, saves, logs |
| `src/Settings.cs` | Reads settings from the registry, finds the process and app pool |
| `src/AssemblyInfo.cs` | Assembly attributes |
| `build.cmd` | Builds `bin\AmsiAsmCapture.dll` with the built-in `csc.exe` |
| `AmsiAsmCapture.csproj` | Optional, for Visual Studio or `dotnet build` (`LangVersion` 5, `net48`) |
| `tools/New-StrongNameKey.ps1` | Makes the `.snk` key without `sn.exe` |
| `install.ps1` / `uninstall.ps1` | Install, register, configure, remove |
| `test/LoadTest.cs` | Console app that calls `Assembly.Load(byte[])` |
| `test/AmsiTest.aspx` | The same call, inside w3wp |

## 1. Build

```
build.cmd
```

- The first build creates `AmsiAsmCapture.snk`, a strong-name key. Keep it and
  reuse it, so later builds keep the same assembly identity.
- The output is `bin\AmsiAsmCapture.dll`. It's AnyCPU, so one file serves both
  64-bit and 32-bit app pools.

To use Visual Studio instead, run `tools\New-StrongNameKey.ps1 -Path AmsiAsmCapture.snk`
once, then build `AmsiAsmCapture.csproj`.

## 2. Sign (recommended)

Since Windows 10 1903 / Server 2019, AMSI checks the provider's signature
before loading it. For a .NET COM class, the DLL that Windows loads is
`mscoree.dll`, which Microsoft signs. Sign your assembly anyway, so its origin
can be checked:

```powershell
$cert = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
Set-AuthenticodeSignature .\bin\AmsiAsmCapture.dll $cert -TimestampServer http://timestamp.digicert.com
```

If the provider still doesn't load (no captures after a recycle),
`install.ps1 -AllowUnsignedProviders` sets
`HKLM\SOFTWARE\Microsoft\AMSI\FeatureBits = 0x2`. This lets **any** unsigned
AMSI provider load on the machine, so keep it to test servers.

## 3. Install

Copy the folder (with `bin`) to the IIS server, then run this in an elevated
PowerShell:

```powershell
.\install.ps1 -RecycleAppPools
```

| Option | Default | Meaning |
|---|---|---|
| `-OutputDir` | `C:\ProgramData\AmsiAsmCapture` | Where `.bin` files and `captures.tsv` go |
| `-ProcessFilter` | `w3wp.exe` | `;`-separated exe names to capture in; `*` = all |
| `-MaxSizeMB` | `64` | Larger images are ignored |
| `-AllowUnsignedProviders` | off | See step 2 |
| `-RecycleAppPools` | off | Recycles started pools so w3wp loads the provider |

The script:

1. Copies the DLL to `C:\Program Files\AmsiAsmCapture\`.
2. Writes the settings to `HKLM\SOFTWARE\AmsiAsmCapture`.
3. Creates the output folder. SYSTEM and Administrators get full control.
   `IIS_IUSRS`, which includes every ApplicationPoolIdentity, can create and
   append files but not read or delete them.
4. Runs `RegAsm /codebase` from both `Framework64` and `Framework`, so the
   64-bit and 32-bit registry views are both set. The assembly's
   `ComRegisterFunction` adds `HKLM\SOFTWARE\Microsoft\AMSI\Providers\{6F28C987-...}`.

If an app pool runs as a custom account that isn't in `IIS_IUSRS`, give that
account the same `(OI)(CI)(W,RA)` rights on the output folder.

Each process reads the settings once, so recycle app pools after changing them.

Install either this build or the native C++ build, not both. Each has its own
CLSID, so with both installed every load would be logged twice.

## 4. Test

```
copy test\AmsiTest.aspx C:\inetpub\wwwroot\
curl http://localhost/AmsiTest.aspx
type C:\ProgramData\AmsiAsmCapture\captures.tsv
del C:\inetpub\wwwroot\AmsiTest.aspx
```

Delete the test page when you're done. It uses the same pattern web shells use.

To test outside IIS:

```powershell
Set-ItemProperty HKLM:\SOFTWARE\AmsiAsmCapture ProcessFilter 'w3wp.exe;LoadTest.exe'
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /out:LoadTest.exe test\LoadTest.cs
.\LoadTest.exe
```

To check the registration:

```powershell
Get-ChildItem HKLM:\SOFTWARE\Microsoft\AMSI\Providers
Get-ItemProperty 'HKLM:\SOFTWARE\Classes\CLSID\{6F28C987-E0C4-4A01-BA86-D4AB510B574C}\InprocServer32'
```

## Output

Each unique image is saved once as `<sha256>.bin`. The `.bin` extension keeps
anyone from running it by double-clicking. Every load is logged in
`captures.tsv`, repeats included:

| Column | Meaning |
|---|---|
| `utc_time` | When AMSI scanned it |
| `pid` | Worker process ID |
| `process` | Exe name (`w3wp.exe`) |
| `app_pool` | From w3wp's `APP_POOL_ID` (or its `-ap` argument) |
| `amsi_app` | Name the caller gave AMSI (`DotNet` for .NET Framework) |
| `content_name` | Usually empty for assembly loads |
| `size` | Bytes |
| `sha256` | Hash of the image |
| `saved_as` | Path of the `.bin` file |
| `status` | `new`, `dup` (already saved) or `error:<win32 code>` |

Several w3wp processes can write the log at once. Each line is appended in a
single write, so lines don't overwrite each other.

To inspect a capture, open the `.bin` in ILSpy or dnSpy. For just its identity, use
`[Reflection.AssemblyName]::GetAssemblyName('C:\ProgramData\AmsiAsmCapture\<hash>.bin')`.
Captures may be live malware, so handle them accordingly.

## Uninstall

```powershell
.\uninstall.ps1 -RecycleAppPools
```

This unregisters the provider in both registry views and puts `FeatureBits`
back if the install changed it. Captured files are kept.

## Things to know about the .NET build

- **The CLR loads into every process that uses AMSI.** The AMSI provider list is
  machine-wide, so Windows creates the provider in every AMSI client. That
  includes PowerShell, Office macros, `wscript`, `cscript` and `pwsh`, not only
  w3wp. With a .NET provider, each of those loads the .NET Framework 4.8 CLR
  before the process filter can skip it. On a dedicated IIS server that's
  usually fine. On a busy multi-purpose server, or anywhere PowerShell 7 or other
  .NET (Core) processes use AMSI, the native C++ build is the safer choice: it
  checks the filter without loading a runtime.
- **The assembly file is locked** while any process has it loaded. Recycle app
  pools (or reboot) before upgrading or uninstalling.
- **No recursion.** A per-thread guard keeps the provider from capturing
  anything its own code triggers.

## Limits

- **What AMSI sees.** .NET Framework 4.8+ scans `Assembly.Load(byte[])`.
  Loads from a file path aren't sent to AMSI, but those files are on disk
  anyway. Older Framework versions don't call AMSI. Coverage for in-process
  ASP.NET Core (.NET 5+) depends on the runtime version, so test with your own
  app.
- **Only PE images are kept.** Content that doesn't start with `MZ` is dropped
  after reading two bytes, so PowerShell scripts and other text aren't copied.
- **AMSI can be bypassed in-process.** Code already running in w3wp can patch
  `AmsiScanBuffer` before it loads its next payload. Pair this with ETW loader
  events and file monitoring rather than relying on it alone.
- **Tampering.** App pool accounts can't delete captures, but a process owns the
  files it creates. Forward `captures.tsv` to your SIEM so a compromised pool
  can't quietly change the record.

## Testing status

- **Done:** compiled as C# 5. The capture logic was run against simulated AMSI
  streams: memory-pointer and chunked-read paths, a multi-megabyte image,
  duplicates, non-PE content and the log header.
- **Not done yet:** COM registration and real AMSI calls in IIS. Validate on a
  test server before production.
