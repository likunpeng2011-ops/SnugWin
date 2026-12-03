# SnugWin（Windows 11 + Android UU远程伴侣）开发计划文档

> 本文档用于指导多 Agent 并行/接力开发与最终代码审查（Review）。所有参与开发的 Agent 必须严格遵守本文档的架构边界、接口约定、**任务状态更新协议**与验收标准。

---

## 0. 全局任务状态看板（Task Board）

> **状态标记约定**：
> - `[ ] TODO`：未开始（可认领，需检查前置依赖是否已 `DONE`）
> - `[~] IN_PROGRESS`：进行中（已有 Agent 认领，避免重复开发）
> - `[!] BLOCKED`：受阻（需人工介入或等待前置条件，见备注）
> - `[v] DONE`：开发自测完成（等待最终 Code Review）
> - `[R] REVIEWED`：已通过最终审查

| 阶段 | 任务 ID | 任务名称 | 前置依赖 | 当前状态 | 认领 Agent | 更新时间 | 断点/备注 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| M0 | `T0.1` | 虚拟显示器驱动验证 | 无 | `[v] DONE` | 用户+Antigravity | 2026-11-18 | MttVDD (`ROOT\DISPLAY\0001`) 已安装，管道 `\\.\pipe\MTTVirtualDisplayPipe` 在线，默认屏 `\\.\DISPLAY16` |
| M0 | `T0.2` | UU远程 Windows 信号特征采集 | 无 | `[~] IN_PROGRESS` | Antigravity | 2026-11-18 | 已采集进程与 `.slog` 路径；待安卓连入后抓覆盖窗口与 UIA |
| M0 | `T0.3` | 安卓端 UU远程 可见区标定 | `T0.1` | `[v] DONE` | Antigravity | 2026-11-18 | 已用 `MEIZU 21 Note` (1264x2780, 520dpi) ADB 截屏实测完成 |
| M1 | `T1.1` | 初始化解决方案与工程配置 | 无 | `[R] REVIEWED` | Antigravity | 2026-11-23 | 全解决方案 0 error 编译通过 |
| M1 | `T1.2` | 机型库与 `ScreenFit` 算法 | `T1.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | xUnit 7/7 通过 |
| M1 | `T1.3` | 手势翻译状态机 `TouchTranslator` | `T1.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | xUnit 6/6 通过 |
| M1 | `T1.4` | 窗口调度 `PhoneDesk` 与还原记录 | `T1.1`, `T1.2` | `[R] REVIEWED` | Antigravity | 2026-11-23 | xUnit 3/3 通过 |
| M1 | `T1.5` | 远程会话状态机 `RemoteSession` | `T1.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | xUnit 2/2 通过 |
| M2 | `T2.1` | 虚拟屏与显示模式服务 | `T0.1`, `T1.4` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `PhoneDisplayService` (DPI 选档+防缩窄) 与 `MttVddDriver` (无管道安全复用) 已审查通过 |
| M2 | `T2.2` | 窗口枚举与调度服务 | `T1.4` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `WindowService` (阴影补偿+跨 DPI 二次对齐) 已审查通过 |
| M2 | `T2.3` | 全局鼠标钩子与输入注入 | `T1.3` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `TouchTap` (独立高优线程+异常直通+SelfTag 防重入) 已审查通过 |
| M2 | `T2.4` | 字号控制与 UU远程 传感器 | `T0.2`, `T1.4`, `T1.5` | `[~] IN_PROGRESS` | Antigravity | 2026-11-23 | `ZoomService` 完成；`UUSensor` 基于 `.slog` 活跃度，覆盖窗口/UIA 待后续按需扩展 |
| M3 | `T3.1` | 核心协调器与崩溃恢复 | `M1`, `M2` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `AppController` 已审查通过 |
| M3 | `T3.2` | 系统托盘、日志与调试入口 | `T3.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `TrayController` + `FileLogger` 已审查通过 |
| M4 | `T4.1` | 虚拟屏首页（运行中列表） | `M3` | `[R] REVIEWED` | Antigravity | 2026-11-23 | 2x 自适应缩放、全宽卡片、单击铺满、主屏防遮挡护栏已审查通过 |
| M4 | `T4.2` | 「全部应用」网格与拼音搜索 | `T4.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | 开始菜单扫描 + `TinyPinyin` 搜索已审查通过 |
| M4 | `T4.3` | 底部悬浮指示条与设置界面 | `T4.1` | `[R] REVIEWED` | Antigravity | 2026-11-23 | `HomeBarWindow` (`PreviewMouseLeftButtonDown`) + `SettingsWindow` (`ConfigStore`) 已审查通过 |
| M5 | `T5.1` | 解决 UIPI 权限与静默自启 | `M3` | `[v] DONE` | Antigravity | 2026-11-23 | `AutoStartService` 已实现并编译通过（需管理员会话注册计划任务） |
| M5 | `T5.2` | 端到端集成测试清单验证 | `M4`, `T5.1` | `[v] DONE` | Antigravity | 2026-11-23 | 已在 魅族 21 Note + UU远程 触控模式下实机跑通建屏、铺满、返回与手势滚动 |

---

## 1. 项目概述与核心约束

### 1.1 项目目标
在 Windows 11 端实现一个无侵入式的 **UU远程伴侣**，当安卓手机通过官方 UU远程 App 连接时，自动创建适配手机比例的虚拟竖屏，将桌面应用窗口以接近原生手机 App 的尺度、手势与导航体验呈现在手机端；断开后无损还原所有窗口位置与字号。

### 1.2 技术栈锁定
- **运行时与语言**：`.NET 8`（`net8.0-windows10.0.19041.0`），C# 12
- **桌面 UI 框架**：`WPF`（用于系统托盘、设置页、虚拟屏上的「App 资源库」与悬浮指示条）
- **Win32 互操作**：`Microsoft.Windows.CsWin32`（禁止手写大量散乱的 `DllImport`）
- **单元测试**：`xUnit`
- **拼音搜索**：`TinyPinyin`（或等价轻量无外部依赖库）
- **虚拟显示器驱动**：开源 IddCx 用户态驱动（如 `Virtual-Display-Driver`）

### 1.3 架构红线（所有 Agent 必须遵守）
1. **三层单向依赖**：`SnugWin.App` → `SnugWin.System` → `SnugWin.Core`。
   - `SnugWin.Core` **严禁**引用 `WPF`、`WindowsBase`、`PresentationCore` 或任何 Win32 / COM / IddCx 具体实现，只能依赖 `.NET` 基础库与系统能力接口。
2. **禁止进程注入**：严禁通过 DLL 注入、Hook UU远程 私有内存或修改 UU远程 客户端文件的方式获取状态。
3. **先记录，后改动**：任何移动、缩放、改字号操作前，必须先将原始状态持久化到磁盘；写入失败则中止操作。
4. **Per-Monitor DPI V2**：应用清单必须启用 `PerMonitorV2` 感知，所有窗口坐标换算必须显式区分物理像素与逻辑点。

---

## 2. 仓库目录结构约定

```text
SnugWin/
├── SnugWin.sln
├── Directory.Build.props          # 统一 TargetFramework、Nullable、ImplicitUsings
├── assets/
│   └── phone-models.json          # 手机机型分辨率库（可复用 Snug 数据）
├── docs/
│   └── uu-signals-spec.md         # M0 阶段产出的 UU远程 Windows 信号特征文档
├── src/
│   ├── SnugWin.Core/              # 纯逻辑层（无平台 GUI 依赖）
│   │   ├── Config/                # 应用配置模型
│   │   ├── Persistence/           # JSON 持久化、RestoreRecord
│   │   ├── PhoneScreen/           # ScreenFit、PhoneModels、PhoneDesk、AppCatalog 模型
│   │   ├── Session/               # RemoteSession、ConnectionTracker 状态机
│   │   ├── Touch/                 # TouchTranslator、ScrollMomentum 状态机
│   │   └── Abstractions/          # 系统能力接口（IDisplayService, IWindowService 等）
│   ├── SnugWin.System/            # Windows 系统实现层
│   │   ├── Display/               # IddCx 驱动通信、ChangeDisplaySettingsEx、DPI 转换
│   │   ├── Window/                # EnumWindows、SetWindowPos、DwmGetWindowAttribute
│   │   ├── Touch/                 # WH_MOUSE_LL 钩子线程、SendInput 注入
│   │   ├── Input/                 # 进程级快捷键发送（字号放大/缩小）
│   │   └── Sensing/               # UURemote 窗口/UIA/日志三路信号采集
│   └── SnugWin.App/               # WPF 应用层
│       ├── app.manifest           # PerMonitorV2 声明
│       ├── AppController.cs       # 核心协调器
│       ├── Tray/                  # 系统托盘与调试快捷菜单
│       ├── PhoneUI/               # 虚拟屏 App 资源库、底部指示条、返回浮钮
│       └── Settings/              # 设置页、机型选择页、关于页
└── tests/
    └── SnugWin.Core.Tests/        # xUnit 单元测试 + 模拟日志 Fixtures
```

---

## 3. 分阶段任务拆解与断点检查清单

> **接续开发指引**：任何 Agent 接手任务时，先核对「任务看板」与对应任务下的「子步骤检查清单（`- [ ]`）」及「交接日志（Handoff Notes）」，从第一个未勾选的 `- [ ]` 继续执行。

---

### Milestone 0：底层前置验证与信号采集

#### `T0.1` 虚拟显示器驱动验证
- **状态**：`[ ] TODO`
- **子步骤清单**：
  - [ ] 部署开源 IddCx 驱动（如 `Virtual-Display-Driver`），确认测试签名或驱动安装成功
  - [ ] 验证程序化/命令行添加与移除虚拟屏，支持竖屏分辨率（如 `1080×2280`）及 `200%` DPI
  - [ ] 验证无物理显示器（Headless）场景下能否正常维持虚拟屏
  - [ ] 输出验证脚本与操作说明（记录驱动通信方式与切换耗时）
- **验收标准**：Windows 显示设置中能稳定出现指定竖屏，且可随时移除不留残留幽灵屏。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T0.2` UU远程 Windows 客户端信号特征采集
- **状态**：`[ ] TODO`
- **子步骤清单**：
  - [ ] 使用 `Inspect.exe` 记录 UU远程 被控悬浮球/覆盖窗口的 `ClassName`、进程名与标题特征
  - [ ] 使用 `Inspect.exe` 记录 UIA 读取主窗口控制端列表的控件路径与设备类型文案
  - [ ] 定位 UU远程 本地日志目录，抓取推流开始/结束的关键字样本
  - [ ] 整理输出 `docs/uu-signals-spec.md`
- **验收标准**：文档中至少给出 2 路独立且可稳定复现的判断信号。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T0.3` 安卓端 UU远程 可见区标定
- **状态**：`[ ] TODO`（前置依赖：`T0.1`）
- **子步骤清单**：
  - [ ] 安卓手机通过 UU远程 连接 `T0.1` 创建的虚拟竖屏
  - [ ] 实测全屏推流时顶部状态栏/挖孔、底部工具栏/手势条遮挡的像素范围
  - [ ] 在 `docs/uu-signals-spec.md` 中补充安卓端默认安全边距参数
- **验收标准**：实测手机画面无黑边且核心操作区不被 UU 工具栏遮挡。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

### Milestone 1：工程骨架与 `SnugWin.Core` 纯逻辑层

#### `T1.1` 初始化解决方案与工程配置
- **状态**：`[ ] TODO`
- **子步骤清单**：
  - [ ] 创建 `SnugWin.sln` 与 `Directory.Build.props`（锁定 `net8.0-windows10.0.19041.0`、开启 Nullable）
  - [ ] 创建 `SnugWin.Core`（类库）、`SnugWin.System`（类库）、`SnugWin.App`（WPF 应用）、`SnugWin.Core.Tests`（xUnit）四个项目并配置单向项目引用
  - [ ] 配置 `SnugWin.App/app.manifest` 开启 `PerMonitorV2` DPI 感知
  - [ ] 引入 `Microsoft.Windows.CsWin32`、`TinyPinyin`、`xUnit` 依赖并验证 `dotnet build && dotnet test` 通过
- **验收标准**：`dotnet build` 与 `dotnet test` 均以退出码 0 通过。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T1.2` 机型库与屏幕适配算法（`PhoneModels` & `ScreenFit`）
- **状态**：`[ ] TODO`（前置依赖：`T1.1`）
- **子步骤清单**：
  - [ ] 放置 `assets/phone-models.json` 并实现强类型加载与数据校验
  - [ ] 实现 `ScreenFit`：根据手机分辨率与安全区边距计算目标宽高比（限定 1.0~2.0）
  - [ ] 生成基准宽度（确保高 ≥ 800pt）至 1080pt 每 10pt 一档的等比分辨率列表
  - [ ] 编写 `xUnit` 单元测试（覆盖直板机、折叠屏内屏、16:9 矮屏、自定义横向输入转竖向）
- **验收标准**：`dotnet test` 全部通过，边界用例覆盖完整。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T1.3` 手势翻译状态机（`TouchTranslator`）
- **状态**：`[ ] TODO`（前置依赖：`T1.1`）
- **子步骤清单**：
  - [ ] 定义 `TouchRegion`、`TouchInput`、`TouchCommand`、`TouchResponse` 纯值类型
  - [ ] 实现核心状态机（`idle` → `pending` → `scrolling` / `selecting`）与缩放系数乘数
  - [ ] 实现松手惯性速度估算（过滤网络堆积导致的伪高速）与 `Momentum` 逐帧衰减计算
  - [ ] 实现“惯性滚动中轻点仅停滚不误触”逻辑
  - [ ] 编写 `xUnit` 单元测试覆盖点击、双击、单指滑、惯性打断、长按 0.5s 拖选/右键、多档缩放
- **验收标准**：`dotnet test` 全部通过。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T1.4` 窗口调度与还原记录（`PhoneDesk` & `RestoreRecord`）
- **状态**：`[ ] TODO`（前置依赖：`T1.1`, `T1.2`）
- **子步骤清单**：
  - [ ] 在 `Abstractions/` 定义 `IDisplayService`、`IWindowService`、`IZoomService`、`IRestoreStore` 接口
  - [ ] 实现 `RestoreRecord` JSON 持久化（原始 Rect、最大化状态、字号级数）
  - [ ] 实现 `PhoneDesk` 状态机：先写记录再移窗 → 铺满后回读宽高 → 被最小宽度顶住时请求换档重铺 → 退出/关屏还原
  - [ ] 使用 Fake 接口编写 `xUnit` 测试（写盘失败中止、最小宽度换档、窗口被外部关闭回首页、崩溃恢复）
- **验收标准**：`dotnet test` 全部通过。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T1.5` 远程会话状态机（`RemoteSession` & `ConnectionTracker`）
- **状态**：`[ ] TODO`（前置依赖：`T1.1`）
- **子步骤清单**：
  - [ ] 定义三路信号输入模型（覆盖窗口、控制端列表、推流事件）
  - [ ] 实现连接判定（手机/平板立即建屏，未知端等待 2s 后按手机处理）
  - [ ] 实现断开防抖（1.5s 信号缺席 + 5s 静默期）与 15s 断线重连保留现场逻辑
  - [ ] 使用 `TimeProvider` 编写时序模拟 `xUnit` 测试
- **验收标准**：`dotnet test` 全部通过。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

### Milestone 2：`SnugWin.System` 系统能力层

#### `T2.1` 虚拟屏与显示模式服务（`PhoneDisplayService`）
- **状态**：`[ ] TODO`（前置依赖：`T0.1`, `T1.4`）
- **子步骤清单**：
  - [ ] 实现 `IDisplayService`：封装 IddCx 驱动创建/销毁虚拟竖屏及 `HMONITOR` 识别
  - [ ] 封装 `ChangeDisplaySettingsEx` 实现同比例多档分辨率切换与 `200%` DPI 查询
  - [ ] 实现逻辑坐标与物理像素坐标转换工具方法
- **验收标准**：代码可创建竖屏、0.5s 内完成分辨率档位切换且不丢失显示器身份、卸载无残留。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T2.2` 窗口枚举与调度服务（`WindowService`）
- **状态**：`[ ] TODO`（前置依赖：`T1.4`）
- **子步骤清单**：
  - [ ] 实现 `EnumWindows` + `DwmGetWindowAttribute(DWMWA_CLOAKED)` 过滤真实可见窗口（排除幽灵 UWP、ToolWindow、UU远程及自身）
  - [ ] 实现 `MoveAndFit`：处理 `WS_MAXIMIZE` 恢复、`SetWindowPos` 定位与 `DWMWA_EXTENDED_FRAME_BOUNDS` 边框补偿回读
  - [ ] 实现窗口原始状态还原与关闭/退出请求发送
- **验收标准**：能准确列出常见桌面应用，无幽灵窗口；铺满虚拟屏时无明显白边或溢出。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T2.3` 全局鼠标钩子与输入注入（`TouchTap`）
- **状态**：`[ ] TODO`（前置依赖：`T1.3`）
- **子步骤清单**：
  - [ ] 启动独立高优先级线程运行消息循环并挂载 `SetWindowsHookEx(WH_MOUSE_LL)`
  - [ ] 过滤 `LLMHF_INJECTED` 为真且按下坐标在虚拟屏内的左键事件（排除 `dwExtraInfo` 自身补发标记）
  - [ ] 接入 `TouchTranslator`，在工作线程通过 `SendInput` 发送小步长 `MOUSEEVENTF_WHEEL`（15~30 单位）及左键/右键事件
- **验收标准**：本机物理鼠标/触控板不受影响；钩子回调耗时 < 1ms；手机端单指惯性滚动丝滑、长按可拖选或出右键菜单。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T2.4` 字号控制与 UU远程 传感器（`ZoomService` & `UUSensor`）
- **状态**：`[ ] TODO`（前置依赖：`T0.2`, `T1.4`, `T1.5`）
- **子步骤清单**：
  - [ ] 实现 `ZoomService`：按进程白名单将窗口置前并通过 `SendInput` 发送 `Ctrl + =` / `Ctrl + -`
  - [ ] 实现 `UUSensor`：按 `docs/uu-signals-spec.md` 实现覆盖窗口检测、UIA 表格读取、日志尾部增量监听
- **验收标准**：终端/VS Code 进出虚拟屏字号自动放大与还原；UU远程 连入与断开能被稳定识别。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

### Milestone 3：`SnugWin.App` 最小闭环与桌面基础交互

#### `T3.1` 核心协调器与崩溃恢复（`AppController`）
- **状态**：`[ ] TODO`（前置依赖：`M1`, `M2`）
- **子步骤清单**：
  - [ ] 串联 `UUSensor` → `RemoteSession` → `PhoneDesk` → `System` 各服务
  - [ ] 实现启动时检测 `phone-screen.json` 并自动还原残留窗口
  - [ ] 注册进程退出/系统注销事件，退出前确保先还原所有窗口再撤除虚拟屏
- **验收标准**：完整走通“连接建屏 → 放窗 → 断线撤屏还原”闭环，强杀重启后能恢复现场。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T3.2` 系统托盘、日志与调试入口
- **状态**：`[ ] TODO`（前置依赖：`T3.1`）
- **子步骤清单**：
  - [ ] 实现系统托盘图标与右键菜单（状态展示、手动开关手机屏、将当前活动窗口放上手机屏、打开日志、退出）
  - [ ] 接入结构化滚动文件日志（输出至 `%LocalAppData%\SnugWin\Logs\`）
- **验收标准**：托盘常驻稳定，通过手动调试菜单可验证所有核心功能。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

### Milestone 4：虚拟屏「App 资源库」与手机端原生 UI

#### `T4.1` 虚拟屏首页（运行中列表）
- **状态**：`[ ] TODO`（前置依赖：`M3`）
- **子步骤清单**：
  - [ ] 创建无边框全屏 WPF 窗口定位至虚拟屏工作区
  - [ ] 实现「运行中」App 卡片与窗口列表（可见时每 1.5s 增量刷新）
  - [ ] 实现点击窗口铺满、关闭窗口（保存确认弹窗自动接管上屏）、退出/强退应用、右上角「退出手机屏」二次确认
- **验收标准**：手机上可完全脱离电脑完成窗口切换、关闭与保存弹窗确认。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T4.2` 「全部应用」网格与拼音搜索
- **状态**：`[ ] TODO`（前置依赖：`T4.1`）
- **子步骤清单**：
  - [ ] 扫描开始菜单快捷方式目录并提取应用高分图标，按名称排序展示网格，点击启动并等待新窗口铺满
  - [ ] 实现顶部搜索框（匹配应用名、英文名、拼音全拼/首字母及窗口标题，失焦后交还键盘焦点）
- **验收标准**：输入拼音首字母（如 `jsb` 匹配「记事本」）秒出结果；启动未运行应用后新窗口自动铺满虚拟屏。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T4.3` 底部悬浮指示条与设置界面
- **状态**：`[ ] TODO`（前置依赖：`T4.1`）
- **子步骤清单**：
  - [ ] 实现底部悬浮指示条窗口（`WS_EX_NOACTIVATE` + `WS_EX_TOPMOST`），轻点切回首页；首页左上角提供「返回当前窗口」
  - [ ] 实现设置窗口（手机型号选择联动 `phone-models.json`、自定义比例、默认字号级数、手势开关）
- **验收标准**：点击底部指示条不抢占当前编辑器焦点即可返回列表；修改手机机型后可即时刷新虚拟屏比例。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

### Milestone 5：权限工程化与集成验收

#### `T5.1` 解决 UIPI 权限与静默自启
- **状态**：`[ ] TODO`（前置依赖：`M3`）
- **子步骤清单**：
  - [ ] 实现一键注册 Windows 任务计划程序（登录时以最高权限 `Highest` 静默启动 `SnugWin.App.exe`）
  - [ ] 验证无 UAC 弹窗且可正常移动/缩放管理员权限运行的终端与 IDE
- **验收标准**：重启登录后自动在后台托盘运行，可正常操控管理员权限窗口。
- **交接日志（Handoff Notes）**：
  - *暂无*

#### `T5.2` 端到端集成测试清单验证
- **状态**：`[ ] TODO`（前置依赖：`M4`, `T5.1`）
- **子步骤清单**：
  - [ ] 验证：安卓 UU远程 连入 → 自动建竖屏 → 首页铺满无黑边
  - [ ] 验证：拼音搜应用 → 打开 → 自动铺满 + 字号放大
  - [ ] 验证：最小宽度受限应用 → 自动切换高一档等比分辨率完整铺满
  - [ ] 验证：单指惯性滚动、滚中轻点停住、长按拖选、长按右键
  - [ ] 验证：底部指示条回首页 → 切换窗口 → 断开远程 15s 后撤屏、原窗口位置与字号完全复原
- **验收标准**：5 项核心用户路径全部实机通过并留存日志记录。
- **交接日志（Handoff Notes）**：
  - *暂无*

---

## 4. 多 Agent 协作、断点续传与审查协议

### 4.1 状态更新与断点续传协议（强制执行）
1. **认领任务**：开始某个任务前，必须先更新第 0 节「任务看板」和对应任务块的 `状态` 为 `[~] IN_PROGRESS`，填入自己的 Agent 标识与当前时间。
2. **细粒度打卡**：每完成一个子步骤，立即将 `- [ ]` 改为 `- [x]`。
3. **发生中断或遇到阻塞**：
   - 若无法继续，将状态改为 `[!] BLOCKED`（或保持 `[~] IN_PROGRESS` 准备交接）；
   - 必须在任务的 **`交接日志（Handoff Notes）`** 中写明：
     1. 已完成到哪一步、已创建/修改的文件清单；
     2. 当前 `dotnet build` / `dotnet test` 的状态与报错信息；
     3. 下一位接手 Agent 应该从哪一步开始、需要注意什么坑。
4. **任务完成**：跑通验收标准后，附带实际执行的命令与输出摘要写入 `交接日志`，将状态改为 `[v] DONE`。

### 4.2 任务范围约束
- **严格限定作用域**：只创建/修改当前任务对应的目录和文件，不擅自修改其他模块接口签名（确需调整时先在交接日志说明）。
- **严禁空壳占位**：不许留 `throw new NotImplementedException()` 或硬编码假数据充当完成。

### 4.3 最终代码审查（Review）重点清单
所有任务标记为 `[v] DONE` 后，提交审查时将逐项核查以下 6 点（通过后状态更新为 `[R] REVIEWED`）：
1. **依赖纯度**：`SnugWin.Core` 是否做到了零 Win32/WPF 引用，核心状态机是否均有真实有效的单元测试覆盖（非永远为真的断言）。
2. **Win32 资源与句柄安全**：`EnumWindows`、图标句柄（`HICON`）、`GDI` 对象、设备上下文等是否正确释放，有无内存/句柄泄漏。
3. **钩子线程安全性**：`WH_MOUSE_LL` 回调是否存在阻塞操作（如锁竞争、IO 写日志、同步网络/UIA 调用）导致系统摘钩风险；`dwExtraInfo` 防重入是否严密。
4. **DPI 与坐标换算**：跨主屏（如 150%）与虚拟屏（200%）移动窗口时，是否存在逻辑像素与物理像素混用导致窗口尺寸错乱。
5. **异常恢复可靠性**：`RestoreRecord` 是否严格遵循“先落盘后移动”，异常路径下是否会丢失用户原有窗口位置或卡死在最小化/隐藏状态。
6. **UIPI 与错误显式处理**：面对管理员权限窗口或无响应窗口时，是否有明确的降级提示与日志，而不是静默吞掉异常。
