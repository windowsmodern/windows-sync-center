# Win32.SyncCenter

[English](README.md) | 简体中文

面向 Windows XP（Synchronization Manager）与 Windows Vista–10（Sync Center）的统一同步中心类库。

- 目标框架：.NET Framework 4.0
- 语言：C# 6（VS2015 / MSBuild 14）
- 目标平台：AnyCPU（XP 32 位系统上以 32 位进程运行；64 位 Vista–10 上以 64 位进程运行，便于访问 64 位 Sync Center 注册表与 COM 处理器）
- NuGet 包 ID：`Win32.SyncCenter`
- 仓库同时包含 WinForms 示例/诊断程序（`Win32.SyncCenter.Demo`）。
- 兼容旧版本：设置/历史目录仍为 `%LOCALAPPDATA%\XpSyncCenter`，系统计划任务名仍为 `XpSyncCenter Scheduled Sync`。

## 仓库结构

- `src/Win32.SyncCenter/`：类库（.NET Framework 4.0，C# 6），核心同步 API、COM 互操作、计划同步、历史与设置存储。
- `src/Win32.SyncCenter.Demo/`：WinForms 界面与命令行诊断程序，引用类库。
- `.github/workflows/build.yml`：GitHub Actions 工作流。
- `docs/`：API 文档。
- `docs/API.zh-CN.md` / `docs/API.md`：详细的类库 API 说明与使用示例（中文 / English）。

## 功能

- 枚举注册表 `HKLM/HKCU\...\CurrentVersion\SyncMgr\Handlers` 中注册的同步处理器。
- 通过 COM `ISyncMgrSynchronize` 实例化处理器，读取 `GetHandlerInfo` 与 `EnumSyncMgrItems`：
  - 处理器名、处理器标志、处理器图标
  - 每个同步项的 ItemID、名称、图标、标志、默认勾选状态
  - 上次同步时间 `ftLastUpdate`（仅当处理器设置 `SYNCMGRITEM_LASTUPDATETIME` 时有效）
- 枚举时会尝试 `MANUAL`、`MANUAL|SETTINGS`、`SETTINGS` 三种初始化标志，尽量拿到所有处理器能给出的项。
- 勾选同步项后点击“开始同步”：本程序自己作为 SyncMgr 的主机：
  - `Initialize(MANUAL|MAYBOTHERUSER)` → `EnumSyncMgrItems` → `SetProgressCallback` → `PrepareForSync` → `Synchronize`
  - 实现 `ISyncMgrSynchronizeCallback` 接收进度、状态、错误、完成结果
  - 在 STA 线程等待 `PrepareForSyncCompleted` / `SynchronizeCompleted` 时持续 Pump Win32 消息（`MessagePump.cs`）
  - “停止”通过让 `Progress` 返回 `S_SYNCMGR_CANCELALL` 请求取消
- “打开系统 Sync Manager”按钮启动 `mobsync.exe` 做对照。
- 右键菜单提供“同步此项 / 同步此处理器”“停止此项 / 停止此处理器”“属性...”；属性对话框通过 `ISyncMgrSynchronize::ShowProperties` 显示。
- 每个同步项使用自己的处理器会话（每项各自 PrepareForSync → Synchronize，按顺序执行），便于单项开始/停止；界面中的“开始同步”也按同步项逐个执行。
- 工具栏“监视外部 SyncMgr”开关启用外部 mobsync 窗口监视；主窗口右侧新增“外部 SyncMgr”标签页，轮询显示其同步进度/状态（包括系统自带 mobsync 发起的同步），并在 mobsync 窗口关闭后保留最近一次完成结果。
- 界面采用“同步中心”式布局：顶部标题条、同步项列表（列：同步项 / 处理器 / 上次同步 / 状态 / 进度，可勾选）、右侧详情与日志，以及“同步项 / 外部 SyncMgr / 同步历史 / 处理器”标签页；同步过程中实时更新当前项状态与进度。
- 同步结果持久化：本程序发起的同步和外部 mobsync 完成结果都会追加到 `%LOCALAPPDATA%\XpSyncCenter\sync-history.xml`（最多保留 100 次同步）；“同步历史”标签页可查看并清空历史。
- 通知区域图标与气泡通知：托盘右键可显示同步中心、同步全部或退出；同步完成/部分失败会弹出气泡通知；可配置关闭窗口时最小化到通知区域。
- “选项”标签页：启用自动同步（仅在程序运行期间生效）、设置自动同步间隔（1–1440 分钟）、气泡通知开关、关闭窗口时最小化到通知区域；设置保存到 `%LOCALAPPDATA%\XpSyncCenter\settings.xml`。
- 自动同步会同步所有已枚举的同步项（不弹确认框），结果同样写入同步历史。
- 系统计划同步：通过 Windows 任务计划程序按间隔运行 `Win32.SyncCenter.Demo.exe --scheduled-sync`，关闭本程序后仍生效。任务名为 `XpSyncCenter Scheduled Sync`；在“选项”页启用或修改间隔时需要填写当前 Windows 登录密码，该密码只传给 `schtasks.exe` 注册任务，不会写入 `settings.xml`。
- 跨系统后端自动选择：Windows XP 使用传统 `ISyncMgrSynchronize` / `Synchronization Manager`；Windows Vista 及以上使用现代 `Sync Center` 的 `ISyncMgrHandler`、`ISyncMgrSyncItemContainer`、`IEnumSyncMgrSyncItems` 枚举处理器与同步项，并通过 `ISyncMgrControl` 发起/停止同步。
- 现代后端枚举 `SyncMgr\Handlers` 与 `SyncMgr\HandlerCollections`（跳过静态 `{00000000-0000-0000-0000-000000000000}` 集合），读取处理器/同步项名称、类型标签、注释、启用/连接状态、上次同步时间、能力/策略等。
- 项目输出 AnyCPU：同一个可执行文件在 XP 上运行旧后端，在 Vista–10 上运行现代后端。
- 命令行 `--probe` 与 `--sync-probe` 同时支持两套后端。
- 命令行诊断扩展：`--sync-probe`、`--cancel-probe`、`--props-probe`、`--watch-external`、`--scheduled-sync`（静默计划同步，可带日志路径）。

## 明确限制

- 通过 `ISyncMgrSynchronize` 回调只能拿到由本程序发起并持有回调的同步。系统自带 mobsync.exe 发起的同步，回调在 mobsync 手里，COM 接口拿不到；可通过轮询 mobsync 的 `SyncMgr_HwndDialog` 窗口读取其进度/状态，但这是 UI 读取，依赖窗口存在与 XP 控件布局；进度与完成判断基于窗口结构，行级严重级别 `ExternalSyncRow.State` 则是库内对本地化状态文本的集中式 best-effort 分类。
- `SYNCMGRITEM` 不包含底层文件夹路径或 PIDL。同步项图标来自处理器；底层文件夹的缩略图需要另用 XP Shell 的 `IExtractImage` / `IExtractIcon` / `SHGetFileInfo` 获取，并且需要具体处理器自己提供路径。
- 现代后端仅从注册表 `DefaultIcon` 加载处理器图标，尚未请求运行时 `SYNCMGR_OBJECTID_Icon` 动态图标，也不填充现代同步项图标。
- 上次同步时间取决于处理器是否提供；XP 没有全局统一的“上次同步时间”存储。
- `SyncTimeFormatter` 按三级回退格式化上次同步时间：先尝试 Windows Shell 友好/相对日期，再使用精简的资源模板，最后回退到当前区域性的绝对日期时间。
- 处理器图标区分规格：`HandlerSnapshot.Icon` 为 16×16，`HandlerSnapshot.Icon32` 在可用时提供原生 32×32 图标。旧后端读取注册的 `DefaultIcon` 与处理器 `HICON`；现代后端读取处理器注册表中的 `DefaultIcon`（例如脱机文件的 `%SystemRoot%\System32\cscui.dll,-1200`），并通过 `PrivateExtractIconsW` 将最高 256×256 的高清版本提取到 `HandlerSnapshot.IconHighRes`，使 UI 在 32 DIP 或 Windows 8.1/10 高 DPI 下缩小时仍然清晰。
- 无法激活的现代处理器仍保留显示名称：优先使用 `SyncMgr\Handlers` 注册表键的默认值，最后才回退到处理器 ID/GUID。
- 停止通过回调返回取消码请求取消；界面单项会话的单项停止使用 `S_SYNCMGR_CANCELALL`。排队中的项会被跳过，进行中的项取决于处理器何时检查取消。

## 打开与构建

用 VS2015 直接打开 `Win32.SyncCenter.sln`，配置选 Release / Any CPU 后生成。

也可以使用 PowerShell 构建脚本（支持 `-FileVersion`）：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Configuration Release -FileVersion 1.0.0.0
```

或直接命令行调用 MSBuild 14：

```
"C:\Program Files (x86)\MSBuild\14.0\Bin\MSBuild.exe" Win32.SyncCenter.sln /p:Configuration=Release /p:Platform="Any CPU"
```

输出：

- 类库：`src\Win32.SyncCenter\bin\Release\Win32.SyncCenter.dll`
- 示例/诊断程序：`src\Win32.SyncCenter.Demo\bin\Release\Win32.SyncCenter.Demo.exe`（连同 `Win32.SyncCenter.Demo.exe.config`，运行目录需要同时存在 `Win32.SyncCenter.dll`）
- 项目为 AnyCPU；XP 机器需要安装 .NET Framework 4.0，Vista–10 需要系统同步中心组件。

## 类库主要公开 API

完整参数说明、字段说明和使用示例见 [开发文档（中文）](docs/API.zh-CN.md) / [Developer Guide (English)](docs/API.md)。

- `SyncCenter`：`Backend`、`IsModern`/`IsLegacy`、`BackendName`、`EnumerateAll(log)`、`OpenSystemUI(log)`
- `HandlerSnapshot` / `ItemSnapshot` / `HandlerRegistration`：处理器与同步项快照
- `SyncJob` / `SyncRunner` / `ModernSyncRunner`：同步执行、进度与结果；`SyncRunItemResult` / `ProgressSnapshot` 提供结构化 `Status` / `Severity`
- `SyncHistoryStore` / `SyncHistoryBuilder` / `SyncHistorySession` / `SyncHistoryEntry`：同步历史
- `SettingsStore` / `AppSettings`：设置持久化
- `SyncStatus` / `SyncRunStatus` / `SyncSeverity`：与本地化无关的状态/严重级别映射
- `SyncTimeFormatter`：上次同步时间格式化（Windows 友好日期 → 资源模板相对时间 → 系统区域性绝对时间）
- `ExternalSyncMonitor` / `ExternalSyncState` / `ExternalSyncRowState`：外部 mobsync 窗口监视
- `ScheduledSync` / `TaskSchedulerHelper`：静默计划同步与任务计划注册
- `PropertiesRunner`：XP 属性对话框

## 代码结构

- `src/Win32.SyncCenter/`（类库）：`SyncMgrInterop.cs`、`SyncDiscovery.cs`、`SyncRunner.cs`、`SyncHistory.cs`、`Settings.cs`、`PropertiesRunner.cs`、`ExternalSyncMonitor.cs`、`MessagePump.cs`、`SyncCenter.cs`、`ScheduledSync.cs`、`TaskSchedulerHelper.cs`、`SyncMgrModernInterop.cs`、`ModernSyncCenter.cs`、`ModernSyncRunner.cs`、`Models.cs`、`SyncStatus.cs`、`SyncTimeFormatter.cs`、`IconUtil.cs`、`Properties/AssemblyInfo.cs`
- `src/Win32.SyncCenter.Demo/`（示例/诊断）：`MainForm.cs`、`Program.cs`、`Probe.cs`、`SyncProbe.cs`、`CancelProbe.cs`、`PropertiesProbe.cs`、`ExternalWatchProbe.cs`、`App.config`、`app.manifest`
- `docs/`：API 文档
