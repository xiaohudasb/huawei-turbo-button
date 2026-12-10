# 华为高能模式任务栏按钮

在 Windows 11 任务栏上放一个单色闪电按钮，点一下切换华为笔记本的“高能模式”。不用打开华为电脑管家，也不用记快捷键。

> **非官方项目，与华为无关。** 它调用的是固件里未公开的 ACPI WMI 接口，只在 HUAWEI YTF 系列 + Windows 11 上验证过。不同机型、BIOS 版本可能不工作，使用风险自负。

## 功能

- **任务栏原生观感**：按钮作为 Explorer 任务栏的子窗口存在，不是悬浮在桌面上的置顶窗口。
- **三种状态**：实心闪电 = 已开启，空心闪电 = 已关闭，红色 = 切换失败（通常是没接电源或电量低于 21%）。
- **跟随主题**：浅色任务栏用深色图标，深色任务栏用浅色图标。
- **可拖动**：左右拖动调整位置，松开后记住；会自动避开任务栏上的其他小工具。
- **悬浮模式**：把按钮拖离任务栏，变成 74px 悬浮球；拖回任务栏会自动吸附。
- **托盘入口**：托盘里也有同样的图标，任务栏按钮隐藏后可以从托盘恢复。
- **桌面快捷方式**：附带一个无状态的“高能模式开关”快捷方式，可固定到任务栏作为备用开关。
- **纯本地**：无网络请求、无遥测、无账号。

## 环境要求

| 项目 | 要求 |
| --- | --- |
| 系统 | Windows 10 / 11（仅在 Windows 11 验证） |
| 硬件 | 华为笔记本，固件暴露 `root\wmi:OemWMIMethod` 且包含 `HWMI_0` 实例 |
| 运行时 | .NET Framework 4.x（Windows 自带） |
| 权限 | 安装和切换都需要管理员权限 |
| 电源 | 华为固件要求接通电源，且电量 ≥ 21% |

目前只在 **HUAWEI YTF 系列、Windows 11** 上做过实机验证。其他华为机型可能可用，也可能完全无效；非华为机型不要尝试。

## 安装

### 方式一：下载 Release

下载 [最新 Release](https://github.com/xiaohudasb/huawei-turbo-button/releases/latest) 压缩包，解压后右键打开 PowerShell（管理员），执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

### 方式二：从源码安装

```powershell
git clone https://github.com/xiaohudasb/huawei-turbo-button.git
cd huawei-turbo-button
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

安装器会：

1. 如果找不到编译好的 exe，自动调用 `build.ps1` 编译；
2. 把程序复制到 `C:\ProgramData\HuaweiTurbo`；
3. 注册两个计划任务（登录自启 + 无窗口切换）；
4. 在桌面和开始菜单创建“高能模式开关”快捷方式；
5. 启动任务栏按钮。

可选参数：

```powershell
# 只安装，不立即启动
powershell -ExecutionPolicy Bypass -File .\install.ps1 -NoStart

# 卸载（移除计划任务、快捷方式和程序目录）
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall

# 卸载并清除按钮位置、日志等用户配置
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall -Purge
```

## 使用

- **左键单击**：切换高能模式。
- **按住左键拖动**：调整任务栏位置；拖离任务栏进入悬浮模式。
- **右键单击**：开启/关闭、刷新状态、悬浮/停靠、隐藏按钮、退出。
- **托盘图标左键**：同样可以切换。
- **桌面快捷方式**：点击后约 1 秒切换一次，不显示状态。

命令行切换（需要管理员权限）：

```powershell
.\HuaweiTurboButton.exe --toggle
```

退出码：`0` 成功，`2` 固件拒绝，`3` 接口错误，`4` 权限不足。

切换失败时按钮变红并弹出提示：

- `切换失败：请接通电源（电量需≥21%）`：固件拒绝了设置；
- `权限不足：需要管理员权限`：计划任务没有以最高权限运行；
- `切换失败：硬件接口无响应`：WMI 接口不可用或机型不兼容。

## 从源码构建

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

输出：

```text
dist/
├── HuaweiTurboButton.exe
├── HuaweiTurbo.ico
└── IconGen.exe
```

构建使用 Windows 自带的 .NET Framework 4.x `csc.exe`，不需要安装 Visual Studio 或 .NET SDK。

## 工作原理

### 1. 高能模式开关

不是 Windows 电源计划，也不是调用华为电脑管家 CLI，而是直接访问华为 ACPI WMI：

- WMI 类：`root\wmi:OemWMIMethod`
- 实例：通常为 `ACPI\PNP0C14\HWMI_0`
- 方法：`OemWMIfun`

读取状态：

```text
输入 64 字节：04 0E 00 00 ...
连续调用两次，u8Output[1] == 1 表示开启
```

设置状态：

```text
关闭：04 0F 00 00 ...
开启：04 0F 01 00 ...
同样连续调用两次
```

访问该 WMI 类需要管理员权限，所以程序由“最高权限”的计划任务启动，日常点击不会弹 UAC。

### 2. 任务栏按钮

Windows 11 不允许第三方程序注册真正的任务栏图标按钮。这里的做法是：

- 把 WinForms 窗口改成 `Shell_TrayWnd` 的 layered 子窗口；
- 用 `UpdateLayeredWindow` 绘制透明背景和单色闪电；
- 放在 `TrayNotifyWnd` 左侧，并枚举任务栏上的其他小窗口来避让；
- 用 UI Automation 找到中国版任务栏的天气按钮；
- Explorer 重启后自动挂到新的任务栏上。

### 3. 计划任务

| 任务名 | 作用 |
| --- | --- |
| `HuaweiTurboButton` | 登录后延迟 8 秒启动任务栏按钮 |
| `HuaweiTurboToggle` | 无窗口切换一次高能模式，供快捷方式调用 |

两个任务都以当前用户运行，但使用最高权限。

## 安装位置

```text
C:\ProgramData\HuaweiTurbo\
├── HuaweiTurboButton.exe
└── HuaweiTurbo.ico
```

用户配置和日志：

```text
%LOCALAPPDATA%\HuaweiTurbo\
├── dock.txt      # 是否停靠在任务栏（1/0）
├── dockx.txt     # 停靠时的横向位置
├── pos.txt       # 悬浮模式的位置
└── button.log    # 运行日志
```

## 安全说明

- 程序不联网，不收集任何数据。
- 安装到 `C:\ProgramData\HuaweiTurbo`，普通用户不能修改 exe。
- `HuaweiTurboToggle` 计划任务只授予当前用户“读取/执行”权限，不向所有用户开放。
- 切换操作只调用固定的 WMI 方法，不执行外部命令。
- 卸载时删除计划任务、快捷方式和程序目录；`-Purge` 额外删除用户配置。

## 已知限制

- **依赖未公开接口**：华为固件升级或更换机型后可能失效。
- **只支持底部任务栏**：任务栏在屏幕顶部时会自动退化为悬浮模式。
- **天气按钮避让依赖 UI Automation**：非中国版 Windows 可能找不到 `WidgetsButton`，此时使用保守留白。
- **Windows 11 任务栏实现变化**：大版本更新后可能需要重新适配。
- **多用户**：计划任务按安装时的用户注册；其他用户需要各自安装。

## 卸载

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1 -Uninstall
```

如果安装目录已被删除，也可以手动清理：

```powershell
Unregister-ScheduledTask -TaskName HuaweiTurboButton -Confirm:$false
Unregister-ScheduledTask -TaskName HuaweiTurboToggle -Confirm:$false
Remove-Item -Recurse -Force "$env:ProgramData\HuaweiTurbo"
Remove-Item -Recurse -Force "$env:LOCALAPPDATA\HuaweiTurbo"
```

## English

A taskbar button for Windows 11 that toggles Huawei laptops' high-performance ("高能") mode through the firmware's ACPI WMI interface. It is a child window of Explorer's taskbar, so it behaves like a native tray icon: click to toggle, drag to reposition, or drag off the taskbar to use it as a floating button.

This is an unofficial project, not affiliated with Huawei. It relies on an undocumented WMI method and has only been tested on a HUAWEI YTF-series laptop running Windows 11. It requires administrator privileges and, per Huawei firmware, AC power with battery level ≥ 21%.

Build with `build.ps1` (uses the .NET Framework 4.x compiler bundled with Windows), install with `install.ps1`, and uninstall with `install.ps1 -Uninstall`. No network access, no telemetry. MIT licensed.

## License

[MIT](LICENSE)