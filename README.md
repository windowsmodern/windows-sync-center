# Win32.SyncCenter

English | [简体中文](README.zh-CN.md)

A unified Windows Sync Center library for Windows XP through Windows 10.

- Target framework: .NET Framework 4.0
- Language level: C# 6 (VS2015 / MSBuild 14 compatible)
- Platform: AnyCPU (32-bit process on XP; 64-bit process on 64-bit Vista/10 for the modern 64-bit Sync Center registry and COM handlers)
- NuGet package ID: `Win32.SyncCenter`
- The repository also contains a WinForms demo/diagnostic application (`Win32.SyncCenter.Demo`).
- Compatibility note: settings/history still use `%LOCALAPPDATA%\XpSyncCenter` and the scheduled task name remains `XpSyncCenter Scheduled Sync`.

## Repository layout

- `src/Win32.SyncCenter/`: class library (`.NET Framework 4.0`, C# 6): sync APIs, COM interop, scheduling, history and settings storage.
- `src/Win32.SyncCenter.Demo/`: WinForms GUI and command-line diagnostic probes referencing the library.
- `.github/workflows/build.yml`: GitHub Actions workflow.
- `docs/`: API documentation.
- `docs/API.md` / `docs/API.zh-CN.md`: detailed library API reference and usage examples (English / Chinese).

## Features

- Discovers SyncMgr handlers registered under `HKLM` / `HKCU` and enumerates handler metadata and items.
- Windows XP legacy backend using `ISyncMgrSynchronize` / `Synchronization Manager` (`mobsync.exe`):
  - handler and item names, icons, flags, checked state, and last sync time when the handler provides `SYNCMGRITEM_LASTUPDATETIME`
  - initialization fallback across `MANUAL`, `MANUAL|SETTINGS`, and `SETTINGS` to collect as many items as possible
  - self-hosted SyncMgr synchronization with real progress, per-item results, error text, and completion callbacks
  - menu/toolbar operations for sync item, sync handler, stop item, stop handler and properties dialog
- Modern backend for Windows Vista through Windows 10 using `ISyncMgrHandler`, `ISyncMgrSyncItemContainer`, `IEnumSyncMgrSyncItems`, `ISyncMgrControl`, and `ISyncMgrSyncResult`:
  - enumerates `SyncMgr\Handlers` and `SyncMgr\HandlerCollections`
  - reads handler/item names, type labels, comments, enabled/connected state, last sync time, capabilities, and policies
  - starts/stops synchronization through `ISyncMgrControl` and gets final results through `ISyncMgrSyncResult`
  - automatically falls back to handler-level sync when a modern handler exposes no child items
- Monitors external `mobsync.exe` windows and reads real-time progress from the progress bar HWND (`PBM_GETPOS` / `PBM_GETRANGE`); completion is detected by window structure, independent of localized UI text.
- Provides multi-size handler icons: `HandlerSnapshot.Icon` is 16×16 and `HandlerSnapshot.Icon32` is 32×32 when available. The legacy backend reads the registered `DefaultIcon` and handler `HICON`; the modern backend reads the handler registry `DefaultIcon` value (for example `%SystemRoot%\System32\cscui.dll,-1200` for Offline Files). For modern handlers it also extracts the high-resolution variant (up to 256×256) into `HandlerSnapshot.IconHighRes` using `PrivateExtractIconsW`, so UI icons stay sharp when downscaled at 32 DIP or on high-DPI Windows 8.1/10 displays.
- Modern handlers that fail to activate keep a display name: the `SyncMgr\Handlers` registry key default value is used as a fallback before the handler ID/GUID.
- `SyncTimeFormatter` formats last-sync timestamps with a three-stage fallback: Windows Shell friendly/relative date, compact resource templates, then the current-culture absolute date/time.
- Sync history persisted to `%LOCALAPPDATA%\XpSyncCenter\sync-history.xml` (up to 100 sessions).
- Tray icon, balloon notifications, minimize-to-tray, auto-sync while the program is running, and a settings page saved to `%LOCALAPPDATA%\XpSyncCenter\settings.xml`.
- System scheduled sync through Windows Task Scheduler (`schtasks.exe`):
  - task name `XpSyncCenter Scheduled Sync`
  - runs the entry executable with `--scheduled-sync` as the current user
  - the logon password is passed to `schtasks.exe` only and is not saved in `settings.xml`
  - headless execution via `ScheduledSync.Run()`, writes history source `计划任务` and appends `%LOCALAPPDATA%\XpSyncCenter\scheduled-sync.log`
- CLI diagnostic modes in the demo application: `--probe`, `--sync-probe`, `--cancel-probe`, `--props-probe`, `--watch-external`, `--scheduled-sync`.

## Limitations

- Legacy `ISyncMgrSynchronize` callbacks only cover sync operations initiated and hosted by this library. Synchronization started by the system `mobsync.exe` is observed through its UI windows; that is not an official API and depends on the XP dialog layout. Progress and completion detection use window structure, while per-row severity (`ExternalSyncRow.State`) is a best-effort classification of the localized UI status text.
- `SYNCMGRITEM` does not contain the underlying folder path or PIDL; folder thumbnails require a handler-specific path plus Shell APIs such as `IExtractImage` / `IExtractIcon` / `SHGetFileInfo`.
- Last sync time depends on the handler; XP has no single global storage for it.
- Legacy stop is cooperative: the handler checks the cancellation return from `Progress`, so an in-progress item may still complete.
- Modern item properties are not exposed through the legacy `ShowProperties` path; use the system Sync Center. Modern handler icons are loaded from the registered `DefaultIcon`; runtime `SYNCMGR_OBJECTID_Icon` objects and modern item icons are not currently populated.

## Build

Open `Win32.SyncCenter.sln` in VS2015 and build Release / Any CPU. You can also use the PowerShell build script:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -FileVersion 1.0.0.0
```

Or invoke MSBuild 14 directly:

```
"C:\Program Files (x86)\MSBuild\14.0\Bin\MSBuild.exe" Win32.SyncCenter.sln /p:Configuration=Release /p:Platform="Any CPU"
```

Outputs:

- Library: `src\Win32.SyncCenter\bin\Release\Win32.SyncCenter.dll`
- Demo/diagnostic app: `src\Win32.SyncCenter.Demo\bin\Release\Win32.SyncCenter.Demo.exe` (copy `Win32.SyncCenter.dll` and the `.exe.config` beside it)
- XP requires .NET Framework 4.0; Vista-10 requires the system Sync Center components.

## API documentation

- [Developer Guide and API Reference (English)](docs/API.md)
- [开发文档 / API 说明（中文）](docs/API.zh-CN.md)

Main public types:

- `SyncCenter`, `SyncCenterBackend`: backend detection, enumeration and system UI
- `HandlerSnapshot`, `ItemSnapshot`, `HandlerRegistration`: handler/item snapshots
- `SyncJob`, `SyncRunner`, `ModernSyncRunner`, `SyncRunItemResult`, `ProgressSnapshot`: sync execution with structured `Status` / `Severity` fields
- `SyncHistoryStore`, `SyncHistoryBuilder`, `SyncHistorySession`, `SyncHistoryEntry`: history persistence
- `SettingsStore`, `AppSettings`: settings persistence
- `SyncStatus`, `SyncRunStatus`, `SyncSeverity`: localization-independent status/severity mapping
- `SyncTimeFormatter`: last-sync timestamp formatting with Windows friendly-date, resource-template relative-time and system-culture absolute fallbacks
- `ExternalSyncMonitor`, `ExternalSyncState`, `ExternalSyncRowState`: XP `mobsync` window monitoring
- `ScheduledSync`, `TaskSchedulerHelper`: headless scheduled sync and Task Scheduler integration
- `PropertiesRunner`: legacy XP properties dialog

## Code structure

- `src/Win32.SyncCenter/`: `SyncCenter.cs`, `Models.cs`, `SyncMgrInterop.cs`, `SyncDiscovery.cs`, `SyncRunner.cs`, `SyncMgrModernInterop.cs`, `ModernSyncCenter.cs`, `ModernSyncRunner.cs`, `SyncHistory.cs`, `Settings.cs`, `PropertiesRunner.cs`, `SyncStatus.cs`, `SyncTimeFormatter.cs`, `ExternalSyncMonitor.cs`, `MessagePump.cs`, `ScheduledSync.cs`, `TaskSchedulerHelper.cs`, `IconUtil.cs`, `Properties/AssemblyInfo.cs`
- `src/Win32.SyncCenter.Demo/`: `MainForm.cs`, `Program.cs`, `Probe.cs`, `SyncProbe.cs`, `CancelProbe.cs`, `PropertiesProbe.cs`, `ExternalWatchProbe.cs`, `App.config`, `app.manifest`
- `docs/`: API guides
