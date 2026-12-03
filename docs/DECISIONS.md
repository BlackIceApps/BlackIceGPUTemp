# BlackIceGPUTemp - Decision Log and License References

## Project License and Third-party Components

- **Project license:** Original BlackIceGPUTemp code is licensed under the MIT License. See the repository's `LICENSE` file for the complete license text.
- **License scope:** The MIT License applies to original work in this repository. It does not replace or override the license terms of third-party components, SDK materials, libraries, or other externally sourced content.
- **AMD SDK materials:** ADL and ADLX SDK headers and documentation remain subject to the applicable AMD GPUOpen SDK license agreements.
- **LibreHardwareMonitorLib:** The library remains subject to the Mozilla Public License 2.0 (MPL-2.0), regardless of the project's MIT License.
- **Forks and redistribution:** Forks and redistribution of original project code are permitted under the MIT License. Anyone redistributing or modifying third-party components must independently comply with their applicable license terms.

## 0. Technical Context & Decisions

- **Target Framework:** `net48` (.NET Framework 4.8), `PlatformTarget = x64`, `Prefer32Bit = false`.

### Target Framework Selection Rationale

**Decision:** Keep `.NET Framework 4.8` (`net48`) as the target framework instead of migrating to a newer .NET runtime using self-contained deployment.

**Context and rationale:**

BlackIceGPUTemp is intentionally designed as a small, lightweight Windows system tray application. Its primary requirements are compatibility with Windows 10, a small distribution footprint, fast startup, and a focused feature set.

.NET Framework 4.8 was selected because it satisfies these requirements without introducing an additional runtime dependency into the distributed application:

- **Windows compatibility:** The application must run on Windows 10. .NET Framework 4.8 provides the required platform compatibility.
- **Small distribution footprint:** .NET Framework 4.8 is available as a Windows component on supported systems. The application does not need to bundle a separate .NET runtime. In contrast, a self-contained deployment using modern .NET would have to include the runtime, significantly increasing the size of the distributed single-file executable.
- **Fast startup:** Keeping the application lightweight and avoiding an additional bundled runtime is consistent with the requirement for fast startup of a background tray utility.
- **Focused functionality:** The application does not currently require capabilities provided by newer .NET versions. Its existing framework supports the required Windows Forms UI, native ADLX interop, and application functionality.

Moving to a newer .NET version solely because it is newer would introduce additional distribution and maintenance costs without providing a meaningful benefit to the current project.

**Reconsideration criteria:**

This decision may be revisited if a concrete requirement emerges that cannot be adequately addressed by .NET Framework 4.8, or if a newer .NET runtime provides a substantial practical benefit that justifies the increased deployment footprint and migration effort.

- **UI:** Windows Forms, including the system tray application (`NotifyIcon`) and the temperature history window (`Form`); WinExe (no console).
- **Architecture:** Zero dependencies in production app (`BlackIceGPUTemp.exe` is a single portable executable). Modular GPU provider architecture isolating native interop (`Native/`) behind robust abstractions (`IGpuProvider`, `IGpuDevice`).

## 1. AMD Libraries & Licensing Sources

- **ADL (Display Library):**
  - Document/Source: AMD Display Library (ADL) SDK License Agreement (included in official GPUOpen ADL SDK).
  - Terms Summary: Permission to use SDK headers and documentation for developing tools for AMD graphics hardware; requires preserving copyright notices in documentation/notices where applicable. Used by `BlackIceGPUTemp.Diagnostics` console utility for diagnostic and comparative purposes only; dynamically loads system `atiadlxx.dll` (`LoadLibraryEx` with `LOAD_LIBRARY_SEARCH_SYSTEM32`). Not used by the production `BlackIceGPUTemp.exe` application. Does not redistribute ADL SDK binaries or headers.
- **ADLX (AMD Device Library):**
  - Document/Source: ADLX SDK License Agreement.pdf (official GPUOpen ADLX SDK).
  - Terms Summary: Similar terms regarding SDK header/documentation usage. Application loads system `amdadlx64.dll` dynamically from `System32`.
- **LibreHardwareMonitorLib (Diagnostics Only):**
  - License: MPL-2.0 (Mozilla Public License 2.0).
  - Usage scope: Strictly limited to `BlackIceGPUTemp.Diagnostics` console utility as a reference comparison during Stage 1 and future vendor analysis. Never included in the production `BlackIceGPUTemp.exe` release.

## 2. Vendor Selection & Roadmap

- V1.0 candidate APIs: ADL (`atiadlxx.dll`) and ADLX (`amdadlx64.dll`). Stage 1 diagnostics concluded:
  - **AMD ADLX** is selected as the primary API for GPU temperature reading in BlackIceGPUTemp.
  - ADLX successfully detected the GPU and read `IADLXGPUMetrics::GPUTemperature` on all tested machines (Windows 10 with Radeon RX 580 at 74°C, and Windows 11 with Radeon RX 9070 GRE at 27°C, both with Edge Temperature semantics).
  - In both cases, `IsSupportedGPUTemperature` returned `Supported: 1`, and metric reading finished with `Result: 0`.
  - Results matched LHM GPU Core readings (73°C and 27°C respectively), with ADLX confirming Edge Temperature semantics.
  - ADL worked on RX 580, but checked ADL temperature methods (OD5, OD6, OverdriveN) failed to read temperature on RX 9070 GRE. ADL will not be the primary API, but may be considered as a future alternative if needed.
  - Tests were executed without administrator privileges in an x64 process.
  - CI after changing ADLX `IADLXGPUList::At_GPUList` to vtable index 11 completed successfully.
- **V1.0 vendor support scope:** The initial release supports AMD GPUs only, using AMD ADLX as the primary temperature-reading API. NVIDIA and Intel GPUs are explicitly out of scope for V1.0. The provider architecture is designed to allow additional vendors to be supported in future releases.

### ADLX Provider and Session Complexity

The current separation between `AmdAdlxProvider`, `AdlxSession`, and `AdlxPendingCleanup` is considered sufficient for the current application scope.

Further extraction of classes solely to reduce file size or method count is not required. Changes to ADLX caching, temperature reading, or native interface lifetime must preserve the existing hot-path cache regression tests, including interface reuse, fresh metrics acquisition, per-GPU cache isolation, and correct resource cleanup.

Reconsider the structure only when a concrete maintainability or correctness issue justifies further separation.

## 3. GPU Device Selection Policy

- **Intended scope:** BlackIceGPUTemp is designed primarily for systems with a single GPU. The application targets typical users who have one graphics card.
- **Selection mechanism:** The application selects the preferred GPU device from the enumerated list using the following priority order:
  1. **Discrete GPU** (`GpuKind.Discrete`) — dedicated graphics card
  2. **Integrated GPU** (`GpuKind.Integrated`) — on-die GPU
  3. **Unknown** (`GpuKind.Unknown`) — fallback when kind cannot be determined
  
  Within the same kind, the original enumeration order returned by the provider is preserved. No additional sorting or selection criteria are applied.
- **Enumeration failure policy:** Production GPU enumeration is fail-fast. If retrieving or validating any enumerated GPU fails (including handle, device identity, name, or temperature support checks), the enumeration fails as a whole and does not return a partial device list. This is intentional for the current single-GPU-focused scope; partial enumeration and per-device error recovery are not supported.
- **Probe behavior:** GPU probing may tolerate individual device errors while checking for a supported GPU. This does not change the stricter failure policy used by production enumeration.
- **User interface:** No UI is provided for manual GPU selection. The user cannot override the automatic choice.
- **Rationale:** Preferring discrete GPUs provides better thermal monitoring for the primary graphics workload on systems with both integrated and discrete GPUs. Simplicity of operation and avoidance of unnecessary configuration are maintained. The product is a lightweight utility, not a multi-GPU management tool.
- **Multi-GPU behavior:** When multiple GPUs of the same kind are present, the selected device depends on the enumeration order returned by the underlying provider (ADLX). This order is not guaranteed to be stable across driver updates or hardware changes.
- **Future consideration:** Manual GPU selection may be revisited if the product scope changes to explicitly support multi-GPU configurations. This is not a commitment to implement.

## 4. Runtime Behavior & Limitations

### GPU Hot-Plug Is Not Supported

The application does not support dynamically detecting GPU devices being connected or disconnected while it is running.

GPU enumeration and initialization are performed as part of the provider lifecycle. Monitoring changes to the available GPU devices and reinitializing the provider at runtime are outside the scope of the current version.

This is a deliberate scope limitation, not an accidental omission. Supporting GPU hot-plug would require a separate device-change detection and lifecycle management mechanism.

### Native ADLX Calls Are Not Cancellable

**Decision:**

Accept that synchronous native ADLX calls cannot be interrupted by `CancellationToken` or application-level timeouts.

**Context:**

The application checks `CancellationToken` between native ADLX calls. However, cancellation cannot interrupt a native call that is already executing.

ADLX provider operations are serialized using a shared synchronization lock. If a native ADLX call hangs while this lock is held, subsequent provider operations must wait for the lock. This includes monitoring reads, probing, device enumeration, connection management, and lifecycle cleanup through `Disconnect()` or `Dispose()`.

Consequently, an unresponsive native call may block not only GPU monitoring but also provider shutdown and resource cleanup.

**Rationale:**

- A timeout applied to the managed task would only stop waiting for the result; it would not terminate the native call.
- Attempting to release ADLX interfaces while a native call is still executing could introduce resource-lifetime and memory-safety issues.
- Releasing the provider lock while a native call is still executing would require a substantially different concurrency and native-resource lifetime model.
- Proper isolation would require moving ADLX operations into a separate process, which is not justified by the current application requirements.

**Consequences:**

- Keep cancellation checks between native calls.
- Do not introduce misleading task-level timeouts as a substitute for native cancellation.
- Do not attempt concurrent cleanup or release of ADLX resources while a native call may still be using them.
- Accept that an unresponsive ADLX call may block GPU monitoring, subsequent provider operations, and provider shutdown until the call returns or the process exits.
- Reconsider this decision if monitoring reliability requirements change. A separate process boundary is the preferred direction for genuine native-call isolation.

### Single-Instance Application Behavior

BlackIceGPUTemp enforces a single running instance per Windows user session using a named local mutex.

If another instance is already running, the newly launched instance exits silently before initializing the GPU provider or creating the tray application context.

No notification is displayed, and the existing instance is not activated or brought to the foreground. This is intentional behavior for the background tray application. Forwarding activation requests to an existing instance is outside the scope of the current version.

### Manual GPU Initialization Retry

If the initial GPU monitoring initialization fails, the tray menu exposes a manual Retry option. Retry is available only while initialization has failed; no automatic retry or periodic reinitialization is performed. A retry uses the same initialization flow as application startup.

### GPU Initialization Cancellation and Lifecycle Cleanup

GPU initialization cancellation is handled by the `GpuInitializationCoordinator` and the initialization result callback.

If cancellation is detected by the coordinator after the factory returns, the coordinator disconnects the returned provider lifecycle and does not invoke the result callback.

If cancellation occurs after the coordinator's cancellation check, the result callback is responsible for checking the token and preventing the initialization result from being published to the UI or monitoring lifecycle.

These paths are mutually exclusive for a single initialization attempt. The provider lifecycle must be disconnected exactly once when initialization completes successfully but is cancelled before being adopted by the monitoring lifecycle.

This behavior is intentional and is covered by `CancellationAfterFactorySuccess_DisconnectsLifecycle_AndSkipsCallback`. Do not remove the cancellation checks in the result callback based solely on the coordinator's earlier check; they protect against a cancellation race.

### Provider Disconnect and Terminal Disposal

Provider lifecycle distinguishes between a reversible disconnect and terminal disposal.

`IGpuProviderLifecycle.Disconnect()` stops the current provider session but does not permanently invalidate the provider. A provider may be connected again through `Connect()`.

Providers that own disposable resources may additionally implement `IDisposable`. Disposing such a provider marks the end of its lifetime. It must release its active session and perform any final pending cleanup, and it must not allow subsequent reconnection or automatic session recreation.

Application shutdown performs `Disconnect()` first and then invokes `Dispose()` when the lifecycle provider implements `IDisposable`. These operations are independent cleanup steps so that a failure during disconnect does not prevent terminal disposal.

This distinction is required to preserve retry and reconnection behavior during normal operation while ensuring that pending native resources receive a final cleanup attempt during application shutdown.

### Explicit Application Lifecycle State Machine Deferred

The application lifecycle is currently coordinated through dedicated components, including `GpuInitializationCoordinator`, `MonitoringShutdownState`, `MonitoringLifecycleOwner`, and `MonitoringShutdownCleanup`.

Introducing a single explicit application lifecycle state machine (for example, `Initializing`, `Running`, `Failed`, and `ShuttingDown`) is deferred.

The existing lifecycle coordination is considered sufficient for the current application scope. A centralized state machine would introduce additional complexity and potentially duplicate responsibilities already handled by the existing components.

Reconsider this decision if the application lifecycle becomes more complex, particularly if new recovery, reconnection, device-switching, or additional failure states are introduced.

Any future implementation must preserve retry behavior, correctly handle concurrency and initialization/shutdown races, and treat `ShuttingDown` as a terminal state.

### Log File Rotation Is Not Required

The application uses append-only logging without automatic log rotation.

This is an intentional decision based on the expected low logging volume during normal operation. Repeated warning and error messages are deduplicated to avoid unnecessarily growing the log file during a long-running session.

Automatic log rotation, size limits, and log retention management are not required for the current application scope.

Reconsider this decision only if real-world usage shows sustained log growth or log files becoming impractically large.

### Configurable Tray Icon Text Color

The tray menu allows users to change the temperature text color using the standard Windows color dialog. Only the text color is configurable; the icon background remains transparent. The selected color is persisted in `%LocalAppData%\BlackIceGPUTemp\settings.json` using the `IconTextColor` field (`#RRGGBB`). White is used when the setting is missing or invalid. Settings errors must not prevent application startup or terminate the application.

### Fixed Tray Temperature Icon Size

The dynamically generated tray temperature icon uses a fixed
16x16 pixel bitmap size, independent of monitor DPI.

DPI-dependent icon scaling is intentionally not implemented.
Keep the rendering dimensions fixed unless a concrete compatibility
or usability issue justifies revisiting this decision.

## 5. Temperature History Window

- History is kept in memory, with a 100-minute retention period.
- History is not persisted across application restarts.
- Samples are recorded through the existing monitoring cycle; no separate GPU polling timer is introduced for the chart.
- Missing/failed readings create gaps in the plotted line.
- The history window is hidden rather than destroyed when the user closes it; it is disposed during application shutdown.
- The window supports Light and Dark themes, and the selected theme is persisted in the existing settings file. Light is used when the setting is missing or invalid.
- The application icon is embedded in the executable and reused by the history window. The dynamically generated tray temperature icon remains separate.
- The tray context menu provides `Show/Hide` to toggle the temperature history window.
- The tray menu uses a fixed `Show/Hide` label for the history window toggle.
  The label does not change based on whether the window is currently visible.
  This is intentional minimalism; dynamic Show/Hide captions are out of scope.
- A left double-click on the tray icon opens and activates the temperature history window.

### Temperature history chart refresh timing

The temperature history chart is invalidated on the monitoring timer tick before the next GPU read starts. As a result, the chart may display the history buffer state from the previous monitoring cycle, introducing up to approximately one monitoring interval of visual delay.

This is intentional and accepted. The one-tick delay is negligible for temperature history visualization and avoids additional UI-dispatch coordination between the monitoring read cycle and the history form. No additional timer or GPU read is introduced.

### Temperature History Window Initial Visibility

The `Start minimized` option (persisted as `StartMinimized` in `settings.json`) controls whether the temperature history window is shown at application startup.

- `StartMinimized = false` (default): the history window is shown on startup.
- `StartMinimized = true`: the history window is **hidden** on startup. The application runs in the system tray with only the tray icon visible.

This is a deliberate tray-first design. "Start minimized" does **not** mean the window is minimized to the Windows taskbar. It means the temperature history window is created but remains hidden during startup; the application continues running in the system tray. The user can open it later via **Show/Hide** in the tray icon context menu or by left double-clicking the tray icon.

Do not change this to a taskbar minimization behavior.
