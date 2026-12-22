# Win32.SyncCenter API 与开发文档

[English](API.md) | 简体中文

## 1. 概述

`Win32.SyncCenter` 是一个面向 .NET Framework 4.0 / C# 6 的类库，用于在 Windows XP 到 Windows 10 上访问 Windows 同步中心相关能力。

- 命名空间：`Win32.SyncCenter`
- 程序集：`Win32.SyncCenter.dll`
- 目标框架：`.NET Framework 4.0`（`lib/net40`）
- 语言版本：C# 6（兼容 VS2015 / MSBuild 14）
- 平台：AnyCPU；在 64 位 Vista/10 上应以 64 位进程运行，才能访问 64 位 Sync Center 注册表与 COM 处理器

类库会自动选择后端：

- **Windows XP（5.1）**：传统 `ISyncMgrSynchronize` / Synchronization Manager（`mobsync.exe`）。
- **Windows Vista 及以上（6.0+）**：现代 `ISyncMgrHandler`、`ISyncMgrSyncItemContainer`、`ISyncMgrControl` 和 `ISyncMgrSyncResult`。

可以通过 NuGet 引用，也可以直接添加 `src/Win32.SyncCenter/Win32.SyncCenter.csproj` 的工程引用：

```powershell
Install-Package Win32.SyncCenter
```

## 2. 快速开始：枚举处理器和同步项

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

        Console.WriteLine("后端: " + SyncCenter.BackendName);
        Console.WriteLine("系统: " + SyncCenter.GetOsVersionText());

        foreach (HandlerSnapshot handler in handlers)
        {
            Console.WriteLine(handler.Name + " (" + handler.ClsidText + ")");
            if (!string.IsNullOrEmpty(handler.Error))
                Console.WriteLine("  处理器错误: " + handler.Error);

            foreach (ItemSnapshot item in handler.Items)
            {
                Console.WriteLine("  " + item.Name
                    + " | 状态=" + item.StateText
                    + " | 上次同步=" + item.LastUpdateDisplay);
            }
        }
    }
}
```

`SyncCenter.EnumerateAll` 接受可空的 `Action<string>` 日志回调；不需要日志时传 `null`。

## 3. 执行同步

### 3.1 组装同步任务

`SyncJob` 表示一个处理器及其中要同步的同步项。示例程序按处理器创建一个 `SyncJob`：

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

### 3.2 选择执行器

使用 `SyncCenter.IsModern` 判断后端：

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

线程与消息泵注意事项：

- `SyncRunner` 必须在 **STA 线程**上运行，并在 `Run()` 返回前保持线程存活；执行器在等待处理器回调时会 Pump Win32 消息。
- 在 WinForms/WPF 中，建议在独立后台 STA 线程中执行，并把 `Log` 事件和结果处理切回 UI 线程。
- 如果处理器可能显示 UI，传入 owner 窗口句柄；无界面场景可传入 `IntPtr.Zero`。
- 旧后端（XP）使用 `SyncRunner`；现代后端（Vista+）使用 `ModernSyncRunner`。
- `ModernSyncRunner` 通过 `Log` 事件报告过程日志，通过 `GetResults()` 返回最终逐项结果。

### 3.3 进度与取消

旧后端的 `CurrentProgress` 属性返回最新进度快照：

```csharp
ProgressSnapshot progress = legacyRunner.CurrentProgress;
if (progress != null && progress.HasProgressValue && progress.HasProgressMax && progress.ProgressMax > 0)
{
    int percent = (int)((long)progress.ProgressValue * 100 / progress.ProgressMax);
    Console.WriteLine("进度: " + percent + "%");
}
```

取消同步：

```csharp
legacyRunner.RequestCancelAll();
legacyRunner.RequestCancelItem(itemId);
modernRunner.RequestCancelAll();
modernRunner.RequestCancelHandler(handlerKey);
modernRunner.RequestCancelItem(handlerKey, itemKey);
```

旧后端的停止是协作式的：处理器在 `Progress` 回调中观察取消结果，已经进行中的同步项可能仍会完成。现代后端通过 `ISyncMgrControl` 的停止接口执行取消。

### 3.4 保存同步历史

```csharp
string started = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
SyncHistorySession session = SyncHistoryBuilder.CreateFromResults(results, started, "MyApp");
bool saved = SyncHistoryStore.Append(session);
```

`SyncHistoryStore` 将最多 100 次会话保存到 `%LOCALAPPDATA%\XpSyncCenter\sync-history.xml`；如果无法取得 LocalApplicationData，则回退到程序目录下的 `Data\sync-history.xml`。

## 4. API 参考

### 4.1 `SyncCenter`

用于选择后端、枚举处理器以及打开系统同步界面的静态入口。

| 成员 | 说明 |
|---|---|
| `SyncCenterBackend Backend { get; }` | 当前后端（`LegacyXp` 或 `ModernVistaPlus`）。 |
| `bool IsModern { get; }` | Vista 及以上为 `true`。 |
| `bool IsLegacy { get; }` | Windows XP 为 `true`。 |
| `string BackendName { get; }` | 后端名称。 |
| `string GetOsVersionText()` | 通过 `RtlGetVersion` 获取的操作系统版本文本。 |
| `List<HandlerSnapshot> EnumerateAll(Action<string> log)` | 枚举全部已注册处理器及同步项；`log` 可以为 `null`。 |
| `bool OpenSystemUI(Action<string> log)` | XP 启动 `mobsync.exe`，Vista+ 打开 Sync Center 的 shell 文件夹。 |

`SyncCenterBackend` 枚举值：`LegacyXp = 0`，`ModernVistaPlus = 1`。

### 4.2 模型类型

#### `HandlerRegistration`
处理器注册表信息字段：`Guid Clsid`、`string Hive`、`string SubKeyName`、`string DefaultName`、`string DefaultIcon`、`uint? RegistrationFlags`。

#### `ItemSnapshot`
表示一个同步项。字段：

- `Guid ItemId`、`string ProviderItemId`、`bool IsModern`、`bool IsHandlerLevel`
- `string Name`、`uint Flags`、`uint State`
- `bool HasLastUpdateFlag`、`long LastUpdateFileTime`、`DateTime? LastUpdateUtc`、`string LastUpdateDisplay`
- `string TypeLabel`、`string Comment`、`bool? Enabled`、`bool? Connected`
- `uint Capabilities`、`uint Policies`、`System.Drawing.Bitmap Icon`

计算属性：`Key`（ProviderItemId 或 GUID 字符串）、`DisplayId`（ProviderItemId 或 GUID 带花括号形式）、`FlagsText`、`StateText`（`CHECKED (1)` / `UNCHECKED (0)`）。

#### `HandlerSnapshot`
表示一个处理器及其同步项。字段：

- `HandlerRegistration Registration`、`string HandlerId`、`bool IsModern`、`string BackendName`、`uint InitFlags`
- COM 状态：`int CoCreateHr`、`bool CoCreateOk`、`int GetHandlerInfoHr`、`int InitHr`、`bool InitializeOk`、`int EnumHr`、`bool EnumOk`
- 标识与状态：`string ComHandlerName`、`string Name`、`uint HandlerFlags`、`string TypeLabel`、`string Comment`、`bool? Active`、`bool? Enabled`、`bool? Connected`、`DateTime? LastSyncUtc`、`string LastSyncDisplay`
- `uint Capabilities`、`uint Policies`、`System.Drawing.Bitmap Icon`、`System.Drawing.Bitmap Icon32`、`System.Drawing.Bitmap IconHighRes`
- `List<ItemSnapshot> Items`、`List<string> Messages`、`string Error`

计算属性：`Clsid`（注册 CLSID）、`ClsidText`（HandlerId 或带花括号 CLSID）、`HandlerKey`（HandlerId 或 `D` 格式 CLSID）、`InitFlagsText`。

`Icon` 是 16×16 的处理器位图。`Icon32` 仅在注册的 `DefaultIcon` 或处理器的 `HICON` 原生提供 32×32 图标时填充；否则为 `null`，调用方可回退到 `Icon`。`IconHighRes` 是现代后端从图标资源提取的高分辨率位图（最高 256×256）；不可用时为 `null`，界面代码可在 32 DIP 或更高显示 DPI 下优先使用它进行缩放。

旧后端从处理器注册的 `DefaultIcon` 和 `SYNCMGRHANDLERINFO.hIcon` 读取图标。现代后端读取 `SyncMgr\Handlers\{handler}` 下的 `DefaultIcon` 值（例如脱机文件的 `%SystemRoot%\System32\cscui.dll,-1200`），并据此填充 `Icon`、`Icon32` 和 `IconHighRes`。高清图标通过 `PrivateExtractIconsW` 按请求的像素尺寸提取，失败时回退到 `ExtractIconEx`，不再局限于旧式 32×32 大图标资源。运行时动态提供的 `SYNCMGR_OBJECTID_Icon` 对象以及现代同步项图标目前尚未填充。对于无法激活的现代处理器，`Name` 会先回退到注册表键的默认值（若存在），最后才使用 `HandlerId`。

### 4.3 同步相关类型

#### `SyncJob`
字段：`HandlerSnapshot Handler`、`List<ItemSnapshot> Items`。

#### `SyncRunItemResult`
逐项结果字段：`string HandlerName`、`Guid ItemId`、`string ItemIdText`、`string ItemName`、`string StatusType`、`string StatusText`、`string Detail`、`bool IsTerminal`、`SyncRunStatus Status`、`SyncSeverity Severity`、`int ErrorCount`、`int ConflictCount`。

常见 `StatusType`：`PENDING`、`UPDATING`、`SUCCEEDED`、`FAILED`、`SKIPPED`、`STOPPED`、`UNKNOWN`。现代同步项的 `ItemIdText` 保存 provider item key。

`Status` 和 `Severity` 是供界面逻辑使用的结构化状态，不依赖本地化文本；`StatusType`、`StatusText`、`Detail` 继续作为兼容/显示字符串保留，不应再通过解析它们判断错误/警告。旧后端把原生 `SYNCMGRSTATUS` 和 `SYNCMGRLOGLEVEL` 映射为这些字段；现代后端从 `ISyncMgrSyncResult.Result` 的状态及 `cError` / `cConflicts` 计数生成。

#### `ProgressSnapshot`
字段：`HandlerName`、`ItemName`、`ItemId`、`HasStatusText`、`StatusText`、`HasStatusType`、`StatusType`、`SyncRunStatus Status`、`SyncSeverity Severity`、`HasProgressValue`、`ProgressValue`、`HasProgressMax`、`ProgressMax`、`UpdatedUtc`。

#### `SyncRunStatus`、`SyncSeverity`、`SyncStatus`

- `SyncRunStatus`：`Unknown`、`Pending`、`Updating`、`UpdatingIndeterminate`、`Succeeded`、`Failed`、`Paused`、`Resuming`、`Skipped`、`Stopped`、`Deleted`。
- `SyncSeverity`：`None`、`Information`、`Warning`、`Error`，按由低到高排序。
- `SyncStatus` 辅助方法：`FromLegacyStatus(uint)`、`Parse(string statusType)`、`SeverityOf(SyncRunStatus)`、`FromLegacyLogLevel(uint)`、`Max(SyncSeverity, SyncSeverity)`。

旧后端 `FAILED` 状态或日志级别 3 映射为 `Error`，日志级别 2 映射为 `Warning`。现代后端结果 `Errors > 0` 映射为 `Error`，否则 `Conflicts > 0` 映射为 `Warning`。同一结果更新过程中严重级别只升不降。

#### `SyncRunner`（旧后端 XP）
构造函数：

- `SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)`：准备超时 120 秒，同步超时 30 分钟。
- `SyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int prepareTimeoutMs, int syncTimeoutMs)`。

成员：`event Action<string> Log`；`bool IsCancellationRequested`；`ProgressSnapshot CurrentProgress`；`void RequestCancelAll()`；`void RequestCancelItem(Guid itemId)`；`bool IsItemCancellationRequested(Guid itemId)`；`void Run()`；`List<SyncRunItemResult> GetResults()`。

#### `ModernSyncRunner`（Vista+）
构造函数：`ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd)`（默认 30 分钟超时）和 `ModernSyncRunner(List<SyncJob> jobs, IntPtr ownerHwnd, int timeoutMs)`。

成员：`event Action<string> Log`；`void RequestCancelAll()`；`void RequestCancelHandler(string handlerKey)`；`void RequestCancelItem(string handlerKey, string itemKey)`；`void Run()`；`List<SyncRunItemResult> GetResults()`。

`ModernSyncRunner` 使用 `ISyncMgrControl` 和 `ISyncMgrSyncResult`。如果现代处理器没有子同步项，类库会自动创建处理器级同步项，并调用 `StartHandlerSync` / `StopHandlerSync`。

#### 同步回调
`SyncCallback` 暴露 Windows XP `ISyncMgrSynchronizeCallback` 方法及 `PrepareCompletedHr`、`SynchronizeCompletedHr`、`ShowPropertiesCompletedHr` 和等待方法，通常由 `SyncRunner` 内部创建。

`ModernSyncCallback` 实现 `ISyncMgrSyncResult`：构造函数 `ModernSyncCallback(string handlerName, Action<string> log)`，字段 `Status`、`Errors`、`Conflicts`，方法 `Result(...)`、`Wait(int timeoutMs)`，通常由 `ModernSyncRunner` 内部创建。

### 4.4 同步历史

- `SyncHistoryEntry`：`TimeLocal`、`HandlerName`、`ItemName`、`ItemId`、`StatusType`、`StatusText`、`Detail`。
- `SyncHistorySession`：`StartedLocal`、`FinishedLocal`、`Source`、`Outcome`、`Summary`、`List<SyncHistoryEntry> Entries`。
- `HistoryFile`：`List<SyncHistorySession> Sessions`（XML 根为 `XpSyncCenterHistory`）。
- `SyncHistoryStore`：`const int MaxSessions = 100`；`GetStoragePath()`、`Load()`、`Append(SyncHistorySession)`、`Clear()`。
- `SyncHistoryBuilder.CreateFromResults(List<SyncRunItemResult> results, string startedLocal, string source)`：由结果创建历史会话和汇总。
- `SyncDisplay.Status(string raw)`：把原始状态文本转换为界面显示文本。

### 4.5 设置

`AppSettings` 字段：

- `bool AutoSyncEnabled`（默认 `false`）
- `int AutoSyncMinutes`（默认 `30`，规范化到 1–1440）
- `bool ScheduledSyncEnabled`（默认 `false`）
- `int ScheduledSyncMinutes`（默认 `30`，规范化到 1–1439）
- `bool ShowBalloon`（默认 `true`）
- `bool MinimizeToTray`（默认 `false`）

`SettingsStore`：`GetStoragePath()` 返回 `%LOCALAPPDATA%\XpSyncCenter\settings.xml`；`Load()` 在文件不存在或损坏时返回默认设置；`Save(AppSettings)` 原子写入并返回是否成功。

### 4.6 外部 mobsync 监视（XP）

`ExternalSyncMonitor.Poll()` 返回 `ExternalSyncState`，描述原生 XP `SyncMgr_HwndDialog` 窗口状态：

- `Found`、`ListControlId`、`WindowClass`、`DialogTitle`、`Headline`、`CurrentItemText`、`CurrentStatusText`、`SummaryText`
- `HasProgress`、`ProgressValue`、`ProgressMin`、`ProgressMax`、`ProgressVisible`、`StopEnabled`
- `Rows`（`ExternalSyncRow`：`Item`、`Status`、`Detail`、`State`）、`Fingerprint`、`LogKey`
- `IsCompletion` 基于窗口结构（列表 ID 1015、隐藏进度条 ID 1000）判断完成，不依赖本地化文本。
- `ToLogLine()` / `ToDetailedText()` 生成可读摘要。
- `ExternalSyncRow.State`（`ExternalSyncRowState`：`Unknown`、`Active`、`Succeeded`、`Warning`、`Error`）由库内 `ExternalSyncStatus.Classify(status, detail)` 统一计算。外部 `mobsync.exe` 只提供本地化 UI 文本，因此行级严重级别只能做集中式 best-effort 分类；进度/完成判断仍基于窗口结构。

轮询示例：

```csharp
while (true)
{
    ExternalSyncState state = ExternalSyncMonitor.Poll();
    if (state.Found)
        Console.WriteLine(state.ToLogLine());
    Thread.Sleep(200);
}
```

### 4.7 属性对话框（XP）

`PropertiesRunner.Show(Guid handlerClsid, string handlerName, Guid itemId, string itemName, IntPtr ownerHwnd, Action<string> log)`

创建旧处理器并通过 `ISyncMgrSynchronize.ShowProperties` 显示指定同步项属性，最多等待 `ShowPropertiesCompleted` 3 秒；`log` 可为空。现代处理器请使用系统 Sync Center 打开属性。

### 4.8 计划同步与任务计划程序

`ScheduledSync.Run(string outputPath = null)`

- 枚举全部处理器与同步项，使用对应后端执行器同步，写入来源为 `计划任务` 的同步历史，并追加日志。
- 成功或没有同步项时返回 `0`；发生未预期异常时返回 `1`。
- 默认日志：`%LOCALAPPDATA%\XpSyncCenter\scheduled-sync.log`。

`TaskSchedulerHelper`

- `ScheduledTaskName = "XpSyncCenter Scheduled Sync"`
- `ScheduledSyncArgument = "--scheduled-sync"`
- `bool Apply(bool enabled, int minutes, string password, out string message)`

`Apply` 通过 `schtasks.exe` 创建或删除计划任务。启用时必须提供非空 Windows 登录密码；密码只传给任务计划程序，不写入 `settings.xml`。任务以当前用户身份运行**当前入口可执行文件**并附带 `--scheduled-sync` 参数。调用类库的其他程序如果希望计划同步工作，必须在自己的入口程序中处理 `--scheduled-sync`（例如调用 `ScheduledSync.Run()`），或者直接使用示例程序。分钟范围会限制在 1–1439。

### 4.9 枚举与低层辅助

`SyncDiscovery`（XP 旧后端）：

- 字段：`UiInitFlags`、`ProbeInitFlags`、`HklmHandlersPath`、`HkcuHandlersPath`
- `List<HandlerRegistration> ReadHandlerRegistrations(Action<string> log)`
- `List<HandlerSnapshot> EnumerateAll(Action<string> log)`

`SyncMgrApi` 提供 HRESULT/标志格式化及常量：`S_OK`、`S_FALSE`、`E_FAIL`、`E_NOINTERFACE`、`E_ACCESSDENIED`、`E_OUTOFMEMORY`、`E_INVALIDARG`、`REGDB_E_CLASSNOTREG`、`S_SYNCMGR_MISSINGITEMS`、`S_SYNCMGR_CANCELITEM`、`S_SYNCMGR_CANCELALL`、`CLSCTX_ALL`；方法 `HrText(int)`、`InitFlagsText(uint)`、`ItemFlagsText(uint)`、`HandlerFlagsText(uint)`、`StatusTypeText(uint)`。

`IconUtil` 提供 `ToBitmap(IntPtr hIcon, int size)`、`TryLoadFromIconLocation(string location)`（16×16）、`TryLoadFromIconLocation(string location, int size)`（在 Windows Vista 及更新系统上，大于 16 时通过 `PrivateExtractIconsW` 请求该像素尺寸，失败时回退到 `ExtractIconEx`；Windows XP 明确保持原有的 `ExtractIconEx` 路径）、`ToBitmapIfNativeSize(IntPtr hIcon, int size)`、`GetFallbackBitmap()`、`GetFallbackBitmap(int size)`。

为高级 COM 互操作公开的接口：`IEnumString`、`IEnumSyncMgrSyncItems`、`ISyncMgrControl`、`ISyncMgrHandler`、`ISyncMgrHandlerCollection`、`ISyncMgrHandlerInfo`、`ISyncMgrSynchronizeCallback`、`ISyncMgrSyncItem`、`ISyncMgrSyncItemContainer`、`ISyncMgrSyncItemInfo`、`ISyncMgrSyncResult`。签名与 Windows SDK 对应。

### 4.10 `SyncTimeFormatter`

用于把 UTC 的上次同步时间格式化为显示文本，调用方无需自己维护相对时间规则。

| 成员 | 说明 |
|---|---|
| `string Format(DateTime utc, Func<string, string> resourceProvider)` | 以当前本地时间 `DateTime.Now` 为参考格式化 UTC 时间戳。 |
| `string Format(DateTime utc, DateTime nowLocal, Func<string, string> resourceProvider)` | 以指定的本地参考时间格式化，便于确定性测试。 |

格式化按以下顺序选择结果：

1. **Windows Shell 友好日期。** 在 Windows 上以 `PDFF_RELATIVEDATE`（并尝试附加 `PDFF_PREFERFRIENDLY`）对 `PKEY_DateModified` 调用 `PSFormatForDisplayAlloc`。只有返回值与 Windows 绝对日期/时间格式不同、包含文字且不包含本地年份时才采用。若 Windows 只返回绝对日期，或 `propsys.dll` 不可用（例如 XP），则进入下一步。
2. **精简资源模板。** 用公开的键常量调用 `resourceProvider`：`JustNowKey`（`TILE_SYNC_TIME_JUSTNOW`）、`MinuteKey` / `MinutesKey`、`HourKey` / `HoursKey`、`YesterdayKey`、`DayKey` / `DaysKey`。小于 1 分钟使用“刚刚”；小于 1 小时使用分钟；同一本地日历日使用小时；前一个日历日使用“昨天”；更早的日期使用天数。分钟/小时的英文单数键是可选的，缺失时回退到复数键。模板缺失、为空或格式错误时进入下一步。
3. **系统区域性绝对时间。** `ToString("g", CultureInfo.CurrentCulture)` 使用当前区域性的短日期/时间格式。

`resourceProvider` 对缺失键可以返回 `null`；提供程序抛出的异常按资源缺失处理。

## 5. 更多使用示例

### 5.1 WinForms 后台同步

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

### 5.2 设置

```csharp
AppSettings settings = SettingsStore.Load();
settings.AutoSyncEnabled = true;
settings.AutoSyncMinutes = 15;
bool ok = SettingsStore.Save(settings);
```

### 5.3 显示 XP 属性对话框

```csharp
PropertiesRunner.Show(
    handler.Clsid,
    handler.Name,
    item.ItemId,
    item.Name,
    ownerHwnd,
    Console.WriteLine);
```

### 5.4 注册系统计划同步

```csharp
string message;
bool ok = TaskSchedulerHelper.Apply(
    enabled: true,
    minutes: 30,
    password: logonPassword,
    message: out message);
Console.WriteLine(message);
```

注意：`Apply` 注册的是当前入口可执行文件。如果调用方不是 `Win32.SyncCenter.Demo.exe`，请在自己的程序中处理 `--scheduled-sync` 参数并调用 `ScheduledSync.Run()`。

## 6. 线程、生命周期与兼容性说明

- `SyncRunner` 和 `PropertiesRunner` 需要 STA 线程；不要在可能阻塞的 UI 线程上直接调用 `Run()`。
- `Log` 事件可能在执行器线程触发；更新 UI 时请切回 UI 线程。
- 64 位 Windows 上应使用 AnyCPU/64 位进程运行现代后端，才能看到 64 位注册表和 COM 处理器。
- XP 需要 .NET Framework 4.0 和传统 Synchronization Manager 组件。
- 现代后端不支持通过 `ISyncMgrSynchronize` 显示属性对话框，请使用系统 Sync Center。
- 为兼容旧版本，设置/历史目录仍为 `%LOCALAPPDATA%\XpSyncCenter`，计划任务名仍为 `XpSyncCenter Scheduled Sync`。
- 类库不依赖 `System.Windows.Forms`，可以在控制台、WinForms、WPF 或服务中使用（注意 STA/COM 要求）。

## 7. 构建与打包

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -FileVersion 1.0.0.0
nuget pack src\Win32.SyncCenter\Win32.SyncCenter.nuspec -Version 1.0.0 -OutputDirectory artifacts
```

仓库说明见 [README.zh-CN.md](../README.zh-CN.md)，英文版开发文档见 [API.md](API.md)。
