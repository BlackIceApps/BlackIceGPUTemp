# BlackIceGPUTemp

Lightweight Windows tray application for GPU temperature monitoring.

BlackIceGPUTemp uses a **modular GPU provider architecture designed to support additional GPU vendors**. The current release includes an AMD ADLX provider only; support for NVIDIA and Intel GPUs has not yet been implemented.

Temperature is read through **AMD ADLX** (`amdadlx64.dll`) as **GPU Edge** temperature. The production app is distributed as a **single portable executable**, with no bundled third-party runtime dependencies. It uses the installed .NET Framework 4.8 and AMD's system-provided ADLX library.

## Features

- Temperature displayed on the tray icon (monitoring scheduled approximately once per second)
- Tooltip with device name and status
- Configurable temperature text color in the system tray icon, with the selected color persisted between application restarts
- Tray icon context menu: **Exit**, **Text color...**, **Show/Hide** (toggles the temperature history window), and **Retry** when initialization failed
- Left double-click on the tray icon opens and activates the temperature history window
- Temperature history window showing GPU temperature chart with up to 100 minutes of in-memory history
- The temperature history window has its own menu bar with **File** (Reset stats, Open settings folder, Exit), **Options** (Start with Windows, Start minimized), and **Help** (GitHub repository, Report a bug, About)
- Light and Dark themes for the history chart, persisted between application launches
- Custom application icon embedded in the executable (used by the history window; the tray temperature icon remains dynamically generated)
- Single instance per Windows user session
- No installer, no elevation required for normal ADLX temperature reading
- Modular GPU provider architecture (V1 ships AMD ADLX only)

## Project Status

BlackIceGPUTemp is a completed personal project developed primarily for the author's own hardware and needs.

The original repository is not actively seeking new features or ongoing development. However, bug reports, compatibility issues, and reports of reproducible problems are welcome. They may help identify issues worth fixing.

External forks are welcome. Anyone interested in extending hardware support, adding features, or taking the project in a different direction is free to do so under the terms of the project license.

Pull requests may be submitted, but there is no commitment to review or merge external contributions.

## Requirements

| Item | Requirement |
| ------ | ------------- |
| OS | Windows 10 or Windows 11, **x64** |
| Runtime | [.NET Framework 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) |
| GPU | **AMD** GPU with working ADLX stack |
| Driver | Current AMD Software / drivers that provide `amdadlx64.dll` in System32 |

**Not supported in V1:** NVIDIA and Intel GPUs, GPU hot-plug while the app is running, multi-GPU selection UI.

## Download

Get the latest portable build from [Releases](https://github.com/BlackIceApps/BlackIceGPUTemp/releases).

Run `BlackIceGPUTemp.exe` — no installation required.

## Usage

1. Start `BlackIceGPUTemp.exe`.
2. A tray icon appears (temperature in °C, or `--` while starting / on failure).
3. Hover the icon for device name and status.
4. Right-click the tray icon to open the **tray icon context menu**:
   - **Show/Hide** — toggles the temperature history window
   - **Retry** — only when GPU monitoring failed to initialize (same flow as startup)
   - **Text color...** — opens a color picker that lets you change the temperature text color. The change is applied immediately and saved for subsequent application launches. The icon background remains transparent
   - **Exit** — quit the application
5. Left double-click the tray icon to open and activate the temperature history window.

### Temperature History Window

The temperature history window is a separate application window with its own menu bar (**File**, **Options**, **Help**):

- The history chart displays GPU temperature samples collected by the existing monitoring cycle (approximately once per second).
- The in-memory history buffer retains up to 100 minutes of samples. History is not persisted to disk and is lost when the application exits.
- Failed or unavailable readings are represented as gaps in the chart rather than connecting the surrounding samples.
- The chart supports Light and Dark themes. The theme is switched using the sun/moon button in the history window and the selection is persisted between application launches.
- **File** menu: **Reset stats** (clears the history buffer), **Open settings folder**, **Exit** (requests application exit).
- **Options** menu: **Start with Windows** (toggle autostart), **Start minimized** (toggle whether the history window is hidden on startup; the application starts in the system tray).
- **Help** menu: **GitHub repository**, **Report a bug**, **About** (opens the About dialog).
- Closing the history window with the window close button hides it; it does not exit the application. The window can be reopened via **Show/Hide** in the tray icon context menu or by double-clicking the tray icon.
- The application has a custom icon embedded in the executable and used by the history window. The tray temperature icon is dynamically generated and is a separate mechanism.

If another instance is already running in the same user session, a new launch **exits silently** (no second tray icon, no notification).

### Settings

Application settings are stored in:

`%LocalAppData%\BlackIceGPUTemp\settings.json`

The file stores:

- **Tray temperature text color** — the selected color is restored between application launches. If the setting is missing or invalid, the application uses white.
- **Temperature history chart theme** — the selected Light or Dark theme is restored between application launches. If the setting is missing or invalid, the application uses Light.
- **Start minimized** — when enabled, the temperature history window is hidden on application startup and the app runs in the system tray. The window can be opened later via **Show/Hide** in the tray menu or by double-clicking the tray icon.

Settings read or write errors do not prevent normal application operation.

### Logs

Logs are written to:

`%LocalAppData%\BlackIceGPUTemp\BlackIceGPUTemp.log`

Repeated warnings and errors are deduplicated. There is no automatic log rotation (low expected volume in normal use).

## Troubleshooting

If GPU initialization fails:

1. Verify that an AMD GPU and a working AMD driver are installed.
2. Verify that `amdadlx64.dll` is available in the Windows System32 directory.
3. Check the application log:
   `%LocalAppData%\BlackIceGPUTemp\BlackIceGPUTemp.log`
4. Use **Retry** in the tray menu after correcting the issue.

If initialization continues to fail, include the log when reporting the problem.

## Behavior and limitations

These are intentional product decisions (see [`docs/DECISIONS.md`](docs/DECISIONS.md)):

- **AMD only (V1)** — temperature via ADLX Edge metric; NVIDIA/Intel are out of scope for V1.
- **Primarily single-GPU** — the app selects the **first** device returned by ADLX (`devices[0]`). There is no preference for discrete vs integrated, and no UI to pick a GPU. With multiple GPUs, order depends on ADLX and is not guaranteed stable across driver or hardware changes.
- **Fail-fast enumeration** — if any enumerated GPU fails validation during production enumeration, enumeration fails as a whole (no partial device list).
- **No hot-plug** — GPUs connected or removed while the app is running are not detected. Restart the application to re-enumerate devices. Manual Retry is available only after an initialization failure.
- **Native ADLX calls are not cancellable** — cancellation is checked between native calls only. A hung ADLX call may block monitoring until it returns or the process exits.
- **Single instance** — one process per user session via a local named mutex.

## Build from source

### Prerequisites

- Windows x64
- .NET SDK matching [`global.json`](global.json) (CI uses the pinned SDK)
- .NET Framework 4.8 targeting pack / developer tools suitable for `net48`

### Build and test

```bat
dotnet restore BlackIceGPUTemp.sln --locked-mode
dotnet build BlackIceGPUTemp.sln --configuration Release --no-restore
dotnet test BlackIceGPUTemp.sln --configuration Release --no-build
```

Release output (portable EXE):

`src\BlackIceGPUTemp\bin\x64\Release\BlackIceGPUTemp.exe`

CI also verifies that exactly one production EXE is produced and publishes it as an artifact.

### Solution layout

```text
src/BlackIceGPUTemp/          Production Windows Forms application (system tray and temperature history window)
tests/BlackIceGPUTemp.Tests/  Unit tests
docs/DECISIONS.md             Design decisions and license notes
diagnostics/                  Diagnostic console utility (not part of the production EXE)
```

The production project targets `net48`, `PlatformTarget=x64`, and Windows Forms. It includes the system tray application (`NotifyIcon`) and the temperature history window (`Form`), uses nullable reference types, and treats warnings as errors.

## Architecture (short)

- **UI:** Windows Forms application with a system tray icon (`NotifyIcon`) and a separate temperature history window; no console window.
- **Providers:** GPU access is isolated behind abstractions (`IGpuProvider`, `IGpuDevice`, lifecycle/probe/enumerate contracts). V1 registers the AMD ADLX provider only.
- **Native interop:** `amdadlx64.dll` is loaded dynamically from **System32** (`LoadLibraryEx` with `LOAD_LIBRARY_SEARCH_SYSTEM32`). No ADLX SDK binaries are redistributed with the app.
- **Diagnostics project:** may use ADL / LibreHardwareMonitorLib for comparison only; those are **not** included in `BlackIceGPUTemp.exe`.

Design rationale, vendor choice, and runtime limits are recorded in [`docs/DECISIONS.md`](docs/DECISIONS.md).

## Third-party / licensing notes

- **ADLX** — system DLL loaded at runtime; usage of headers/docs governed by the AMD ADLX SDK license (GPUOpen). The app does not ship ADLX binaries.
- **ADL** and **LibreHardwareMonitorLib** — used only in the diagnostics utility, not in the production executable (see DECISIONS).

The project's MIT License applies to original project code only. Third-party components, SDK materials, and libraries remain subject to their respective licenses and terms.

If you redistribute or fork the project, review `docs/DECISIONS.md` and the relevant third-party license terms for your use case.

## Development Guidelines

- Keep production free of extra runtime dependencies unless there is a strong reason and an update to DECISIONS.
- Changes to ADLX caching, temperature reading, or native lifetime must keep existing hot-path regression tests green.
- Document intentional behavior changes in `docs/DECISIONS.md`.

## License

This project is licensed under the MIT License. See the `LICENSE` file for details.

The MIT License applies to original project code only. Third-party components and materials are subject to their respective licenses, as described in the Third-party / licensing notes section and `docs/DECISIONS.md`.
