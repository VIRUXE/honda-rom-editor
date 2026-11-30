# Windows on ARM

Whether the editor can be a native ARM64 program on Windows, checked on 2026-11-30 from an x64 machine (.NET SDK 11.0.100, Rust stable, Visual Studio 2026 18.11). Nothing on this page was run on an ARM64 machine: every result below is about building, or about what the files hold.

## The editor

No project sets a runtime identifier or a platform target, so a plain build is architecture-neutral and runs as ARM64 where the ARM64 .NET desktop runtime is installed.

Publishing for ARM64 works with no change to the projects:

```powershell
dotnet publish src/HRE.App/HRE.App.csproj -c Release -r win-arm64 --no-self-contained -o out
```

The `HondaRomEditor.exe` this writes has the machine type `0xAA64` (ARM64) in its PE header. The assemblies beside it (`HRE.Core`, `HRE.Definitions`, `Tomlyn`) are managed code with no native part.

Only the launcher, `HondaRomEditor.exe`, differs between the two architectures: it is a small native program that finds the .NET runtime of its own architecture. The x64 launcher on an ARM64 machine runs by emulation and needs the x64 runtime installed. A release that is native on both therefore publishes twice, once with `-r win-x64` and once with `-r win-arm64`, from the same projects.

## The decision

x64 is the main target: it is what the editor is built, tested and pictured on. ARM64 is supported beside it, and no project is tied to an architecture. One x64 download is the starting point, since Windows 11 on ARM runs it by emulation; if that proves not to be enough on an ARM64 machine, the GitHub release carries a second, ARM64 download published from the same code.

## The serial port

`HRE.Comms` uses the `System.IO.Ports` package, version 11.0.0. On Windows the package gives one managed assembly, `runtimes/win/lib/net11.0/System.IO.Ports.dll`, with no file per architecture: it calls the Windows serial API directly. The native helper the package depends on (`runtime.native.System.IO.Ports`) is for the Unix builds only. So the serial link needs nothing extra on ARM64.

## The assembler

`rasm66k` is a separate program the editor starts. Its source has no architecture-specific code (no `target_arch`, no inline assembly, no `unsafe`), and its dependencies (`serde`, `serde_json`, `clap`, `thiserror`) all build for ARM64.

It was not built for ARM64 here. With the `aarch64-pc-windows-msvc` target added, all crates compile and the link step fails, because this Visual Studio installation has no ARM64 C++ tools:

- `VC\Tools\MSVC\14.51.36231\bin\Hostx64` holds `x64` and `x86` only, so there is no ARM64 linker, and the build picks up an unrelated `link.exe` from the `PATH`.
- With Rust's own linker (`-C linker=rust-lld`) the link gets further and stops at `could not open 'msvcrt.lib'`: `lib\arm64` holds no C runtime libraries. The Windows SDK libraries for ARM64 (`ucrt`, `um`) are present.

What is missing is the Visual Studio component "MSVC ARM64/ARM64EC build tools" (`Microsoft.VisualStudio.Component.VC.Tools.ARM64`). The other way is to build on an ARM64 machine or runner.

For Linux it builds from Windows with nothing but Rust: the targets `x86_64-unknown-linux-musl` and `aarch64-unknown-linux-musl` carry their own C library, and Rust's own linker links them (`RUSTFLAGS=-C linker=rust-lld`). Both give one file that needs no library on the machine it runs on; the ELF headers name x86-64 and AArch64.

- The x86-64 Linux build was run under Debian 13 in WSL: it disassembled a 32 KiB P1J image, assembled the listing again, and the result was the same file byte for byte. Its listing is the same text as the one the Windows build writes for that image.
- The ARM64 Linux build was only built. The test suite was run on neither Linux build.

What settled it is the assembler's own repository, [VIRUXE/rasm66k](https://github.com/VIRUXE/rasm66k), whose CI builds and tests it on a machine of each kind. On the first run, 2026-11-30, all five passed: Windows x86-64, Windows ARM64, Linux x86-64, Linux ARM64 and macOS ARM64, each reporting its own architecture as the compiler's host. Each ran the same 165 tests with none failing, then assembled a small program, disassembled the image and assembled the listing again to the same file. The tests that need real ROM images find none there and pass without checking anything, so on ARM64 the round trip of a whole factory ROM is still not seen.

Each run keeps the built program as an artifact, the ARM64 Windows `rasm66k.exe` among them, so the editor has a native assembler on both architectures.

## The devices

Not checked on hardware.

- The Moates devices (Ostrich, Demon, Burn1 and Burn2) are FTDI USB serial devices, vendor id `0403`. They need FTDI's virtual COM port driver, and a driver must match the machine: an x64 driver cannot be loaded on ARM64 Windows. FTDI publishes an ARM64 build of the driver on its [VCP drivers page](https://ftdichip.com/drivers/vcp-drivers/); the version to use was not confirmed.
- The FTDI latency timer, which should be 1 ms for long transfers, is set in the driver's own page in Device Manager. Whether the ARM64 driver has the same setting was not checked.
- Which USB chip or class the CobraRTP and One ROM use was not looked up. A device of the standard USB serial class needs no vendor driver on Windows 10 or later, on any architecture.

## What is left

1. Round-trip factory ROM images through `rasm66k` on an ARM64 machine.
2. Run the editor and its tests on an ARM64 machine.
3. Open an Ostrich on ARM64 Windows with FTDI's ARM64 driver.
