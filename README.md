# SnugWin

Windows 下的手机远控虚拟工作区伴侣，专为 [CrossDesk](https://github.com/kunkundi/crossdesk) 移动端远程操控桌面软件而设计。

当你在手机上通过 CrossDesk 远控 Windows 电脑时，桌面软件的宽屏比例和鼠标交互并不适合竖屏操作。SnugWin 会在系统左侧隔离区维护一块按手机比例适配的虚拟显示器，并自动将选定的桌面应用铺满该屏幕、同步调整字号与子窗口位置，让 PC 软件在手机上接近原生竖屏体验。

## 核心能力

- **隔离式虚拟手机屏**：基于 Virtual Display Driver (MttVDD) 挂载虚拟显示器，固定放置在主屏左侧隔离坐标（`X = -width, Y = 0`），避免多屏异构 DPI 场景下副屏输入法候选框坐标溢出落入虚拟屏。
- **固定物理分辨率**：建屏时按目标手机型号一次性选定稳定清晰的竖屏档位，运行期不反复切换物理分辨率，避免触发 CrossDesk DXGI 采集重建与屏闪。
- **App 资源库首页**：常驻于虚拟第 3 屏，支持拼音/首字母搜索「运行中」窗口与「全部应用」，单击即可将应用铺满手机屏；最小化或关闭当前应用后自动回到资源库首页。
- **事件驱动同步**：基于 Win32 `SetWinEventHook` 与 `FileSystemWatcher` 监听窗口变化与 CrossDesk 会话状态，替代高频轮询；支持同进程子窗口/弹窗自动拉回手机屏、窗口误拖歪自动吸附回位，以及按进程记忆字号级数。
- **一键放回主屏**：托盘右键菜单提供「将当前应用放回主屏」（兼容手动拖入虚拟屏的窗口）、「回到 App 资源库」与「切换键盘半屏避让」。

## 环境要求

1. Windows 10 / Windows 11（x64）
2. 已安装并启用虚拟显示器驱动 **Virtual Display Driver (MttVDD)**，且 `C:\VirtualDisplayDriver\vdd_settings.xml` 中 `monitors/count >= 1`（推荐从 [Virtual-Display-Driver](https://github.com/VirtualDrivers/Virtual-Display-Driver) 获取官方安装包）
3. 安装 **.NET 8.0 Desktop Runtime**（源码编译需 .NET 8.0 SDK）
4. 配合 **CrossDesk** 使用（手机端建议使用「绝对鼠标」模式以获得准确坐标点击）

## 构建与运行

```bash
git clone git@github.com:likunpeng2011-ops/SnugWin.git
cd SnugWin

# 运行单元测试
dotnet test SnugWin.sln

# 发布 Release 版本
dotnet publish src/SnugWin.App/SnugWin.App.csproj -c Release -r win-x64 --no-self-contained -o publish/SnugWin
```

如需操作管理员权限窗口（如任务管理器、高权限终端），可在托盘右键打开设置并勾选「开机以最高权限静默自启」，或以管理员身份运行 `SnugWin.App.exe`。

## 致谢（Acknowledgments）

本项目的设计思路与核心状态机实现主要源于以下开源项目，特此致谢：

- **[zephyr4123/snug](https://github.com/zephyr4123/snug)**：SnugWin 的核心设计理念、屏幕比例适配与窗口生命周期管理均参考并移植自该 macOS 项目。
- **[aoyamashou/UUyc-companion](https://github.com/aoyamashou/UUyc-companion)**：`snug` 项目的上游灵感来源。

## 开源协议

本项目基于 [MIT License](LICENSE) 开源。
