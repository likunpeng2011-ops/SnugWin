# UU远程（GameViewer）Windows 端信号特征文档

> 本文档对应开发计划 `T0.2` 与 `T0.3`。记录 Windows 11 上网易 UU远程（进程名 `GameViewer` / `GameViewerServer` / `GameViewerService`）的可观测信号，用于无侵入式连接判定。

---

## 1. 已观测到的本机部署与进程信息（2026-11-18 实机检查）

- **安装路径**：`D:\software\uu\GameViewer\`
- **系统服务**：`GameViewerService`（`"D:\software\uu\GameViewer\GameViewerService.exe" --service`）
- **常驻进程**：
  - `GameViewer.exe`（主客户端 / 控制器 UI，使用 WebView2 `EBWebView`）
  - `GameViewerServer.exe`（被控端服务端进程，负责画面采集与推流）
  - `GameViewerHealthd.exe`（守护进程）
- **虚拟显示驱动**：`GameViewer Virtual Display Adapter`（UU远程 自带驱动，**本工具不直接修改或依赖其私有驱动**，虚拟竖屏通过独立开源 IddCx 驱动创建）。
- **日志路径**：
  - `D:\software\uu\GameViewer\log\server\log\streamer_log_controlled_<时间戳>_<PID>.slog`
  - `D:\software\uu\GameViewer\log\server\log\connection_log_controlled_<时间戳>_<PID>.slog`
  - **重要发现**：`.slog` 文件采用二进制加密/自定义格式（文件头 `SLOG`），**无法像 macOS `os_log` 那样直接文本匹配关键字**，但可通过监控 `streamer_log_controlled_*.slog` 文件大小/修改时间活跃度作为辅助活跃信号。

---

## 2. 待实机被控状态补充采集（`T0.2` / `T0.3` 未完成项）

以下内容需在**安卓手机实际连入被控**时使用 `Inspect.exe` 与窗口枚举工具实测补充：

1. **被控悬浮条 / 覆盖窗口特征**：
   - `ClassName`：`<待实测>`
   - `ProcessName`：`GameViewerServer.exe` 或 `GameViewer.exe`
   - 窗口可见性与坐标特征：`<待实测>`
2. **UI Automation（UIA）主窗口控制端列表**：
   - 当主窗口停留在「本机被控中」页面时，UIA 控件树中控制端设备名与设备类型（手机/平板/电脑）的节点路径：`<待实测>`
3. **安卓端可见区域安全边距（`T0.3` 实测完成）**：
   - 测试机型：`MEIZU 21 Note`（`1264×2780` 物理像素，`520 dpi`，约 `389×855 dp`）
   - 实测现象：UU远程 安卓端顶部保留状态栏区域，底部固定显示 4 按钮工具栏（「展示所有窗口」「显示桌面」「键盘」「操作」）。
   - 推算安全边距：当前默认 `1080×1900`（`ratio = 1.759`）在该机型上上下各留有少量黑边；扣除安卓顶部状态栏与底部工具栏后可用比例约为 `1.90`（对应 `uuInset` 约 `58~60 dp`）。
