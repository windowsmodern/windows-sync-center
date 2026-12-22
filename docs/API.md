# Win32.SyncCenter API and Developer Guide

English | [简体中文](API.zh-CN.md)

## 1. Overview

`Win32.SyncCenter` is a .NET Framework 4.0 / C# 6 library for working with the Windows Sync Center on Windows XP through Windows 10.

- Namespace: `Win32.SyncCenter`
- Assembly: `Win32.SyncCenter.dll`
- Target framework: `.NET Framework 4.0` (`lib/net40`)
- Language level: C# 6 (VS2015 / MSBuild 14 compatible)
- Platform: AnyCPU; on 64-bit Vista/10 the process should be 64-bit to access the 64-bit Sync Center registry and COM handlers

The library automatically chooses the backend:

- **Windows XP (5.1)**: legacy `ISyncMgrSynchronize` / Synchronization Manager (`mobsync.exe`).
- **Windows Vista and later (6.0+)**: modern `ISyncMgrHandler`, `ISyncMgrSyncItemContainer`, `ISyncMgrControl`, and `ISyncMgrSyncResult`.

Reference the package from NuGet or add a project reference to `src/Win32.SyncCenter/Win32.SyncCenter.csproj`.

```powershell
Install-Package Win32.SyncCenter
```

## 2. Quick start: enumerate handlers and items

```csharp
using System;
using System.Collections.Generic;
using Win32.SyncCenter;

class Program
{
    [STAThread]
    static void Main()
    {
        List<HandlerSnapshot> handlers = SyncCenter.EnumerateAll(Console.WriteLine);

        Console.WriteLine("Backend: " + SyncCenter.BackendName);
        Console.WriteLine("OS: " + SyncCenter.GetOsVersionText());

        foreach (HandlerSnapshot handler in handlers)
        {
            Console.WriteLine(handler.Name + " (" + handler.ClsidText + ")");
            if (!string.IsNullOrEmpty(handler.Error))
                Console.WriteLine("  handler error: " + handler.Error);

            foreach (ItemSnapshot item in handler.Items)
            {
                Console.WriteLine("  " + item.Name
                    + " | state=" + item.StateText
                    + " | last=" + item.LastUpdateDisplay);
            }
        }
    }
}
```

`SyncCenter.EnumerateAll` accepts a nullable `Action<string>` log callback. Pass `null` if logging is not needed.

## 3. Syncing items

### 3.1 Build sync jobs

A `SyncJob` groups one handler and the selected items to synchronize. The UI sample creates one `SyncJob` per handler.

```csharp
var jobs = new List<SyncJob>();

foreach (HandlerSnapshot handler in handlers)
{
    var job = new SyncJob();
    job.Handler = handler;

    foreach (ItemSnapshot item in handler.Items)
    {
        if (ShouldSync(item))
            job.Items.Add(item);
    }

    if (job.Items.Count > 0)
        jobs.Add(job);
}
```

### 3.2 Choose a runner

Use `SyncCenter.IsModern` to select the backend runner:

```csharp
List<SyncRunItemResult> results;

if (SyncCenter.IsModern)
{
    var runner = new ModernSyncRunner(jobs, IntPtr.Zero);
    runner.Log += message => Console.WriteLine(message);
    runner.Run();
    results = runner.GetResults();
}
else
{
    var runner = new SyncRunner(jobs, IntPtr.Zero);
    runner.Log += message => Console.WriteLine(message);
    runner.Run();
    results = runner.GetResults();
}

foreach (SyncRunItemResult result in results)
{
    Console.WriteLine(result.HandlerName + " / " + result.ItemName
        + " => " + result.StatusType + " " + result.StatusText);
}
```

Important threading details:

- Run `SyncRunner` on an **STA thread** and keep the thread alive until `Run()` returns. The runner pumps Win32 messages while waiting for callbacks.
- In a WinForms/WPF application, start the runner on a dedicated background STA thread and marshal `Log` events / result handling back to the UI thread.
- Pass the owner window handle (`ownerHwnd`) when the handler may show UI; pass `IntPtr.Zero` for headless use.
- `SyncRunner` is the **legacy XP backend**; `ModernSyncRunner` is the **Vista+ backend**.
- `ModernSyncRunner` reports progress through the `Log` event and returns final per-item results from `GetResults()`.

### 3.3 Progress and cancellation

For the legacy runner, `CurrentProgress` exposes the latest parsed progress snapshot:

```csharp
ProgressSnapshot progress = legacyRunner.CurrentProgress;
if (progress != null && progress.HasProgressValue && progress.HasProgressMax && progress.ProgressMax > 0)
{
    int percent = (int)((long)progress.ProgressValue * 100 / progress.ProgressMax);
    Console.WriteLine("Progress: " + percent + "%");
}
```

Cancellation:

```csharp
legacyRunner.RequestCancelAll();
legacyRunner.RequestCancelItem(itemId);
modernRunner.RequestCancelAll();
modernRunner.RequestCancelHandler(handlerKey);
modernRunner.RequestCancelItem(handlerKey, itemKey);
```

Legacy cancellation is cooperative: the handler observes the cancellation result returned from `Progress`. A handler may still finish an item already in progress. Modern cancellation calls `ISyncMgrControl.StopItemSync` / `StopHandlerSync`.

### 3.4 Persist history

```csharp
string started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
SyncHistorySession session = SyncHistoryBuilder.CreateFromResults(results, started, "MyApp");
bool saved = SyncHistoryStore.Append(session);
```

`SyncHistoryStore` keeps at most 100 sessions in `%LOCALAPPDATA%\XpSyncCenter\sync-history.xml` (falling back to `Data\sync-history.xml` next to the assembly).

## 4. API reference

### 4.1 `SyncCenter`

Static entry point for backend detection, enumeration and opening the system UI.

| Member | Description |
|---|---|
| `SyncCenterBackend Backend { get; }` | Active backend (`LegacyXp` or `ModernVistaPlus`). |
| `bool IsModern { get; }` | `true` on Vista and later. |
| `bool IsLegacy { get; }` | `true` on Windows XP. |
| `string BackendName { get; }` | Human-readable backend description. |
| `string GetOsVersionText()` | OS version string obtained through `RtlGetVersion`. |
| `List<HandlerSnapshot> EnumerateAll(Action<string> log)` | Enumerates all registered handlers and their items. `log` may be `null`. |
| `bool OpenSystemUI(Action<string> log)` | Opens the native `mobsync.exe` on XP or the Windows Sync Center shell folder on Vista+. |

`SyncCenterBackend` values: `LegacyXp = 0`, `ModernVistaPlus = 1`.

### 4.2 Models

#### `HandlerRegistration`
Registry registration of a handler: `Guid Clsid`, `string Hive`, `string SubKeyName`, `string DefaultName`, `string DefaultIcon`, `uint? RegistrationFlags`.

#### `ItemSnapshot`
Represents one sync item. Fields:

- `Guid ItemId`, `string ProviderItemId`, `bool IsModern`, `bool IsHandlerLevel`
- `string Name`, `uint Flags`, `uint State`
- `bool HasLastUpdateFlag`, `long LastUpdateFileTime`, `DateTime? LastUpdateUtc`, `string LastUpdateDisplay`
- `string TypeLabel`, `string Comment`, `bool? Enabled`, `bool? Connected`
- `uint Capabilities`, `uint Policies`, `System.Drawing.Bitmap Icon`

Computed properties: `Key` (provider item ID or item GUID string), `DisplayId` (provider ID or GUID in braces), `FlagsText`, `StateText` (`CHECKED (1)` / `UNCHECKED (0)`).

#### `HandlerSnapshot`
Represents one handler and its items. Fields:

- `HandlerRegistration Registration`, `string HandlerId`, `bool IsModern`, `string BackendName`, `uint InitFlags`
- COM status: `int CoCreateHr`, `bool CoCreateOk`, `int GetHandlerInfoHr`, `int InitHr`, `bool InitializeOk`, `int EnumHr`, `bool EnumOk`
- Identity/state: `string ComHandlerName`, `string Name`, `uint HandlerFlags`, `string TypeLabel`, `string Comment`, `bool? Active`, `bool? Enabled`, `bool? Connected`, `DateTime? LastSyncUtc`, `string LastSyncDisplay`
- `uint Capabilities`, `uint Policies`, `System.Drawing.Bitmap Icon`, `System.Drawing.Bitmap Icon32`, `System.Drawing.Bitmap IconHighRes`
- `List<ItemSnapshot> Items`, `List<string> Messages`, `string Error`

Computed properties: `Clsid` (registration CLSID), `ClsidText` (handler ID or CLSID in braces), `HandlerKey` (handler ID or CLSID in `D` format), `InitFlagsText`.

`Icon` is the 16×16 handler bitmap. `Icon32` is a native 32×32 bitmap when the registered `DefaultIcon` or the handler's `HICON` provides one; it is `null` otherwise, in which case callers can fall back to `Icon`. `IconHighRes` is the high-resolution bitmap (up to 256×256) extracted from the icon resource for the modern backend; it is `null` when unavailable, and UI code can prefer it for downscaling at 32 DIP or higher display DPI.

The legacy backend reads `DefaultIcon` from the handler registration and `SYNCMGRHANDLERINFO.hIcon`. The modern backend reads the `DefaultIcon` value under `SyncMgr\Handlers\{handler}` (for example `%SystemRoot%\System32\cscui.dll,-1200` for Offline Files) and populates `Icon`, `Icon32`, and `IconHighRes` from it. High-resolution extraction uses `PrivateExtractIconsW` at the requested pixel size, with `ExtractIconEx` as fallback, so multi-resolution icons are no longer limited to the legacy 32×32 large-icon resource. Dynamic `SYNCMGR_OBJECTID_Icon` objects and modern item icons are not populated yet. For a modern handler that cannot be activated, `Name` falls back to the registry key's default value when present and only then to `HandlerId`.

### 4.3 Syncing types

#### `SyncJob`
Fields: `HandlerSnapshot Handler`, `List<ItemSnapshot> Items`.

#### `SyncRunItemResult`
Per-item result fields: `string HandlerName`, `Guid ItemId`, `string ItemIdText`, `string ItemName`, `string StatusType`, `string StatusText`, `string Detail`, `bool IsTerminal`, `SyncRunStatus Status`, `SyncSeverity Severity`, `int ErrorCount`, `int ConflictCount`.

Typical `StatusType` values: `PENDING`, `UPDATING`, `SUCCEEDED`, `FAILED`, `SKIPPED`, `STOPPED`, `UNKNOWN`. `ItemIdText` contains the provider item key for modern items.

`Status` and `Severity` are the structured, localization-independent status values for UI logic. `StatusType`, `StatusText` and `Detail` remain human-readable compatibility fields and must not be parsed to determine error/warning state. The legacy runner maps native `SYNCMGRSTATUS` values and `SYNCMGRLOGLEVEL` log levels; the modern runner maps `ISyncMgrSyncResult.Result` status plus its `cError` / `cConflicts` counts.

#### `ProgressSnapshot`
Fields: `HandlerName`, `ItemName`, `ItemId`, `HasStatusText`, `StatusText`, `HasStatusType`, `StatusType`, `SyncRunStatus Status`, `SyncSeverity Severity`, `HasProgressValue`, `ProgressValue`, `HasProgressMax`, `ProgressMax`, `UpdatedUtc`.

#### `SyncRunStatus`, `SyncSeverity`, `SyncStatus`

- `SyncRunStatus`: `Unknown`, `Pending`, `Updating`, `UpdatingIndeterminate`, `Succeeded`, `Failed`, `Paused`, `Resuming`, `Skipped`, `Stopped`, `Deleted`.
- `SyncSeverity`: `None`, `Information`, `Warning`, `Error` (ordered from lowest to highest).
- `SyncStatus` helpers: `FromLegacyStatus(uint)`, `Parse(string statusType)`, `SeverityOf(SyncRunStatus)`, `FromLegacyLogLevel(uint)`, `Max(SyncSeverity, SyncSeverity)`.

A legacy `FAILED` status or log level 3 maps to `Error`; log level 2 maps to `Warning`. A modern result with `Errors > 0` maps to `Error`, otherwise `Conflicts > 0` maps to `Warning`. Severity only increases while a result is updated.

#### `SyncRunner` (legacy XP)
Constructors:

- `SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)` — prepare timeout 120 s, sync timeout 30 min.
- `SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int prepareTimeoutMs, int syncTimeoutMs)`.

Members: `event Action<string> Log`; `bool IsCancellationRequested`; `ProgressSnapshot CurrentProgress`; `void RequestCancelAll()`; `void RequestCancelItem(Guid itemId)`; `bool IsItemCancellationRequested(Guid itemId)`; `void Run()`; `List<SyncRunItemResult> GetResults()`.

#### `ModernSyncRunner` (Vista+)
Constructors: `ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)` (30 min timeout) and `ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int timeoutMs)`.

Members: `event Action<string> Log`; `void RequestCancelAll()`; `void RequestCancelHandler(string handlerKey)`; `void RequestCancelItem(string handlerKey, string itemKey)`; `void Run()`; `List<SyncRunItemResult> GetResults()`.

`ModernSyncRunner` uses `ISyncMgrControl` and `ISyncMgrSyncResult`. If a modern handler exposes zero child items, the library creates a handler-level item and calls `StartHandlerSync` / `StopHandlerSync`.

#### COM callbacks
`SyncCallback` exposes the Windows XP `ISyncMgrSynchronizeCallback` methods plus `PrepareCompletedHr`, `SynchronizeCompletedHr`, `ShowPropertiesCompletedHr`, and wait helpers. It is created internally by `SyncRunner`.

`ModernSyncCallback` implements `ISyncMgrSyncResult`; constructor `ModernSyncCallback(string handlerName, Action<string> log)`, fields `Status`, `Errors`, `Conflicts`, methods `Result(...)` and `Wait(int timeoutMs)`. It is created internally by `ModernSyncRunner`.

### 4.4 History

- `SyncHistoryEntry`: `TimeLocal`, `HandlerName`, `ItemName`, `ItemId`, `StatusType`, `StatusText`, `Detail`.
- `SyncHistorySession`: `StartedLocal`, `FinishedLocal`, `Source`, `Outcome`, `Summary`, `List<SyncHistoryEntry> Entries`.
- `HistoryFile`: `List<SyncHistorySession> Sessions` (XML root `XpSyncCenterHistory`).
- `SyncHistoryStore`: `const int MaxSessions = 100`; `GetStoragePath()`, `Load()`, `Append(SyncHistorySession)`, `Clear()`.
- `SyncHistoryBuilder.CreateFromResults(List<SyncRunItemResult> results, string startedLocal, string source)` builds a session and summary.
- `SyncDisplay.Status(string raw)` maps raw status type text to UI display text (Chinese labels).

### 4.5 Settings

`AppSettings` fields:

- `bool AutoSyncEnabled` (default `false`)
- `int AutoSyncMinutes` (default `30`, normalized to 1–1440)
- `bool ScheduledSyncEnabled` (default `false`)
- `int ScheduledSyncMinutes` (default `30`, normalized to 1–1439)
- `bool ShowBalloon` (default `true`)
- `bool MinimizeToTray` (default `false`)

`SettingsStore`: `GetStoragePath()` returns `%LOCALAPPDATA%\XpSyncCenter\settings.xml`; `Load()` returns defaults on missing/corrupt files; `Save(AppSettings)` writes atomically and returns success.

### 4.6 External mobsync monitor

`ExternalSyncMonitor.Poll()` returns `ExternalSyncState` describing the native XP `SyncMgr_HwndDialog` window:

- `Found`, `ListControlId`, `WindowClass`, `DialogTitle`, `Headline`, `CurrentItemText`, `CurrentStatusText`, `SummaryText`
- `HasProgress`, `ProgressValue`, `ProgressMin`, `ProgressMax`, `ProgressVisible`, `StopEnabled`
- `Rows` (`ExternalSyncRow` with `Item`, `Status`, `Detail`, `State`), `Fingerprint`, `LogKey`
- `IsCompletion` uses the dialog structure (list ID 1015 and hidden progress bar ID 1000), not localized text.
- `ToLogLine()` / `ToDetailedText()` produce readable summaries.

`ExternalSyncRow` fields: `Item`, `Status`, `Detail`, and `ExternalSyncRowState State` (`Unknown`, `Active`, `Succeeded`, `Warning`, `Error`). Because external `mobsync.exe` exposes only localized UI text, `ExternalSyncStatus.Classify(status, detail)` centralizes the best-effort mapping into the library; progress and completion detection remain structural.

Example polling loop:

```csharp
while (true)
{
    ExternalSyncState state = ExternalSyncMonitor.Poll();
    if (state.Found)
        Console.WriteLine(state.ToLogLine());
    Thread.Sleep(200);
}
```

### 4.7 Properties dialog (XP)

`PropertiesRunner.Show(Guid handlerClsid, string handlerName, Guid itemId, string itemName, IntPtr ownerHwnd, Action<string> log)`

Creates the legacy handler, calls `ISyncMgrSynchronize.ShowProperties` for the item, and waits for `ShowPropertiesCompleted` for up to 3 seconds. `log` is optional. Modern handlers do not expose properties through this API; open the system Sync Center instead.

### 4.8 Scheduled sync and Task Scheduler

`ScheduledSync.Run(string outputPath = null)`

- Enumerates all handlers and items, runs the appropriate backend runner, writes a history session with source `计划任务`, and appends a log.
- Returns `0` on success (also when there are no items) and `1` on an unexpected exception.
- Default log: `%LOCALAPPDATA%\XpSyncCenter\scheduled-sync.log`.

`TaskSchedulerHelper`

- `ScheduledTaskName = "XpSyncCenter Scheduled Sync"`
- `ScheduledSyncArgument = "--scheduled-sync"`
- `bool Apply(bool enabled, int minutes, string password, out string message)`

`Apply` uses `schtasks.exe` to create or delete a scheduled task. Enabling requires a non-empty Windows logon password; the password is passed to Task Scheduler and is not written to `settings.xml`. The task runs the **entry executable** of the current process with `--scheduled-sync` as the current user. A library consumer that wants scheduling to work must handle `--scheduled-sync` in its own entry executable (for example by calling `ScheduledSync.Run()`), or reference the demo executable. The interval is clamped to 1–1439 minutes.

### 4.9 Enumeration / low-level helpers

`SyncDiscovery` (legacy XP):

- Fields: `UiInitFlags`, `ProbeInitFlags`, `HklmHandlersPath`, `HkcuHandlersPath`
- `List<HandlerRegistration> ReadHandlerRegistrations(Action<string> log)`
- `List<HandlerSnapshot> EnumerateAll(Action<string> log)`

`SyncMgrApi` exposes HRESULT/flag formatting and constants: `S_OK`, `S_FALSE`, `E_FAIL`, `E_NOINTERFACE`, `E_ACCESSDENIED`, `E_OUTOFMEMORY`, `E_INVALIDARG`, `REGDB_E_CLASSNOTREG`, `S_SYNCMGR_MISSINGITEMS`, `S_SYNCMGR_CANCELITEM`, `S_SYNCMGR_CANCELALL`, `CLSCTX_ALL`; methods `HrText(int)`, `InitFlagsText(uint)`, `ItemFlagsText(uint)`, `HandlerFlagsText(uint)`, `StatusTypeText(uint)`.

`IconUtil` exposes `ToBitmap(IntPtr hIcon, int size)`, `TryLoadFromIconLocation(string location)` (16×16), `TryLoadFromIconLocation(string location, int size)` (for sizes above 16 on Windows Vista and later, requests that exact pixel size through `PrivateExtractIconsW`, falling back to `ExtractIconEx`; Windows XP intentionally stays on its original `ExtractIconEx` path), `ToBitmapIfNativeSize(IntPtr hIcon, int size)`, `GetFallbackBitmap()`, and `GetFallbackBitmap(int size)`.

Low-level COM interop interfaces are public for advanced scenarios: `IEnumString`, `IEnumSyncMgrSyncItems`, `ISyncMgrControl`, `ISyncMgrHandler`, `ISyncMgrHandlerCollection`, `ISyncMgrHandlerInfo`, `ISyncMgrSynchronizeCallback`, `ISyncMgrSyncItem`, `ISyncMgrSyncItemContainer`, `ISyncMgrSyncItemInfo`, `ISyncMgrSyncResult`. Their signatures mirror the Windows SDK.

### 4.10 `SyncTimeFormatter`

Formats a UTC last-sync timestamp without embedding relative-time rules in the caller.

| Member | Description |
|---|---|
| `string Format(DateTime utc, Func<string, string> resourceProvider)` | Formats a UTC timestamp relative to local `DateTime.Now`. |
| `string Format(DateTime utc, DateTime nowLocal, Func<string, string> resourceProvider)` | Formats relative to the supplied local reference time (useful for deterministic tests). |

The formatter resolves text in this order:

1. **Windows Shell friendly date.** On Windows, `PSFormatForDisplayAlloc` is called for `PKEY_DateModified` with `PDFF_RELATIVEDATE` (also tried with `PDFF_PREFERFRIENDLY`). The returned text is reused only if it differs from Windows' absolute date/time formats, contains letters, and does not contain the local year. If Windows returns only an absolute date, or `propsys.dll` is unavailable (for example on XP), formatting falls through.
2. **Compact resource templates.** `resourceProvider` is called with the public key constants: `JustNowKey` (`TILE_SYNC_TIME_JUSTNOW`), `MinuteKey` / `MinutesKey`, `HourKey` / `HoursKey`, `YesterdayKey`, `DayKey` / `DaysKey`. Values below one minute use "Just now"; below one hour use minutes; the same local calendar day uses hours; the previous calendar day uses "Yesterday"; earlier dates use days. The singular minute/hour keys are optional and fall back to the plural key. A missing, empty or malformed template falls through.
3. **System-culture absolute time.** `ToString("g", CultureInfo.CurrentCulture)` uses the current culture's short date/time pattern.

`resourceProvider` may return `null` for missing keys. Exceptions thrown by the provider are treated as missing resources.

## 5. More usage examples

### 5.1 Background sync from WinForms

```csharp
private void StartSync(List<SyncJob> jobs)
{
    var thread = new Thread(delegate ()
    {
        List<SyncRunItemResult> results;
        if (SyncCenter.IsModern)
        {
            var runner = new ModernSyncRunner(jobs, this.Handle);
            runner.Log += delegate (string m) { BeginInvoke(new Action(() => Log(m))); };
            runner.Run();
            results = runner.GetResults();
        }
        else
        {
            var runner = new SyncRunner(jobs, this.Handle);
            runner.Log += delegate (string m) { BeginInvoke(new Action(() => Log(m))); };
            runner.Run();
            results = runner.GetResults();
        }
        BeginInvoke(new Action(delegate () { ShowResults(results); }));
    });
    thread.SetApartmentState(ApartmentState.STA);
    thread.IsBackground = true;
    thread.Start();
}
```

### 5.2 Settings

```csharp
AppSettings settings = SettingsStore.Load();
settings.AutoSyncEnabled = true;
settings.AutoSyncMinutes = 15;
bool ok = SettingsStore.Save(settings);
```

### 5.3 Show XP properties

```csharp
PropertiesRunner.Show(
    handler.Clsid,
    handler.Name,
    item.ItemId,
    item.Name,
    ownerHwnd,
    Console.WriteLine);
```

### 5.4 Register scheduled sync

```csharp
string message;
bool ok = TaskSchedulerHelper.Apply(
    enabled: true,
    minutes: 30,
    password: logonPassword,
    message: out message);
Console.WriteLine(message);
```

Note: `Apply` schedules the current entry executable. If your application is not `Win32.SyncCenter.Demo.exe`, add a command-line branch for `--scheduled-sync` that calls `ScheduledSync.Run()`.

## 6. Threading, lifetime, and compatibility notes

- `SyncRunner` and `PropertiesRunner` expect an STA thread. Do not call `Run()` on a UI thread if the handler may block.
- `Log` events may arrive on the runner thread; marshal UI updates.
- On 64-bit Windows, use an AnyCPU/64-bit process for the modern backend so the 64-bit registry and COM handlers are visible.
- XP requires .NET Framework 4.0 and the legacy Synchronization Manager components.
- Modern backend property dialogs are not available through `ISyncMgrSynchronize`; use the Windows Sync Center UI.
- The settings/history directory remains `%LOCALAPPDATA%\XpSyncCenter` and the scheduled task name remains `XpSyncCenter Scheduled Sync` for compatibility with earlier builds.
- The library does not require a console; it has no dependency on `System.Windows.Forms`.

## 7. Build and package

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -FileVersion 1.0.0.0
nuget pack src\Win32.SyncCenter\Win32.SyncCenter.nuspec -Version 1.0.0 -OutputDirectory artifacts
```

See [README.md](../README.md) for the repository overview and [API.zh-CN.md](API.zh-CN.md) for the Chinese version of this guide.
