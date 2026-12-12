# WirelessBatteryBar-Plus

[简体中文](#简体中文) · [English](#english) · [上游项目 / Upstream](https://github.com/MISHELEXUSIAI/WirelessBatteryBar)

在 Windows 任务栏查看无线鼠标、键盘、耳机和手柄的电量。

Monitor wireless mice, keyboards, headsets and controllers from the Windows taskbar.

## 简体中文

**[下载增强版源码 ZIP](https://github.com/JAYxxox/WirelessBatteryBar-Plus/archive/refs/heads/fix/wireless-device-support.zip)** · [浏览增强分支](https://github.com/JAYxxox/WirelessBatteryBar-Plus/tree/fix/wireless-device-support) · [打包与启动](#打包与启动)

本项目基于 [WirelessBatteryBar](https://github.com/MISHELEXUSIAI/WirelessBatteryBar)。`main` 保留上游程序代码。要使用下表中的增强功能，请从 `fix/wireless-device-support` 分支构建。上方 ZIP 包含源码，需先打包才能运行。

| 增强功能 | 支持范围 |
| --- | --- |
| ATK 8K 鼠标接收器 `373B:1278` | 通过 CompX 读取电量百分比。 |
| 飞智八爪鱼 4 | 使用 2.4 GHz 接收器时，切换到 **DInput**（`04B4:2412`）可读取电量。每档 20%，例如第 4 档显示为 **≈80%**。XInput 模式下仅验证了设备识别。 |
| 西伯利亚 S21GS PRO `0D8C:0331` | 可识别接收器，暂时无法读取耳机电量，显示 **—**。 |
| 蓝牙连接过滤 | 默认隐藏已配对但未连接的蓝牙设备。要查看这些设备，请在「外观与提醒」中勾选「显示已配对但未连接的蓝牙设备」。 |

应用在本机读取 HID、蓝牙和 XInput，无需管理员权限。**—** 表示没有可用读数，**≈** 表示估算值。

### 打包与启动

下载并解压上方的增强版源码。在 Windows 10 2004 或更新版本（x64）上安装 .NET 8 SDK 和 PowerShell 7，进入包含 `publish.ps1` 的目录后运行以下命令。首次还原依赖需要访问 NuGet。

脚本会发布自包含单文件并执行设备探测。若首次解包失败，脚本会尝试从工作区预解包到本机临时目录并复测。

```powershell
.\publish.ps1
.\dist\WirelessBatteryBar.exe
```

日常使用可直接双击 `dist\WirelessBatteryBar.exe`，无需安装 .NET 运行时。首次启动需要可写的临时目录来解包原生库。框架依赖版可双击下文的 `WirelessBatteryBar.App.exe`，需要 .NET 8 桌面运行时。两个 EXE 都是无控制台的 Windows 图形程序。开机自启记录当前 EXE 的完整路径，移动程序后请重新勾选。用 `dotnet xxx.dll` 启动会受控制台生命周期影响。

### 使用

启动后默认显示设备图标与电量环。悬停约 220 ms 打开详情，移入卡片可继续查看。单击小组件或托盘图标固定详情，按 Esc 或点击外部关闭。双击设备名后按 Enter 保存别名，展开箭头可查看协议、VID:PID、电压和更新时间。

| 任务栏样式 | 内容 |
| --- | --- |
| Rings | 每个设备一枚电量环，中央为类别图标，充电时带闪电 |
| RingPercent | 紧凑电量环与百分比 |
| Bars | 类别图标与竖向电量条 |
| NestedRings | 多环嵌套，由外向内对应前 4 台设备，悬停查看名称和电量，多余设备显示为 +N |

在经典深色详情卡片顶部点选「多环」「独立」「数值」或「柱状」，即可切换任务栏样式。当前选项会高亮并自动保存。也可右键任务栏小组件或托盘图标，从菜单中选择切换样式。点击详情底部的「设备显示管理」或右键托盘图标进入管理页。关闭某台设备的「显示」后，任务栏、托盘和详情列表同步隐藏它，管理页仍可随时恢复。低电量提醒独立于显示选择。多环嵌套建议保留 3~4 台，其他模式沿用设备数上限。

设置优先写入 `%AppData%\WirelessBatteryBar\settings.json`。若无法写入，尝试保存到程序目录的 `settings.json`。

设置中可调整间距、设备数、轮询间隔和提醒阈值。关闭任务栏小组件可进入仅托盘模式。关闭详情、设置或诊断窗口后程序继续常驻。点击详情卡片底部的「退出」，或右键任务栏小组件、托盘图标选择「退出」即可结束程序。

### 设备与协议

- **Logitech** · 支持 HID++ 长、短报告，扫描接收器槽位 1–6 与直连地址 FF。优先读取 UnifiedBattery，其次 BatteryStatus、电压估算及旧式寄存器。每次交互超时 280 ms，每个槽位首次超时或 I/O 失败会重开会话重试一次。
- **MOONDROP GM01 Pro** · 匹配 35D8:0133 的主端点与兼容端点，检查响应头、在线位和电量范围。
- **蓝牙** · 读取 Windows PnP 电池属性，并查询已连接 BLE 设备的 GATT Battery Service。清理音频端点后缀，通过蓝牙地址和容器标识合并读数。PnP 显示的是 Windows 最近报告的值。增强版会检查连接状态，未连接的设备即使选择显示，也不会显示旧电量。
- **标准 HID 与手柄** · 读取 HID 电量用法、Windows.Gaming.Input 电池报告和 XInput 档位。厂商协议包括 GameSir、8BitDo、飞智和 ROG。无法唯一匹配时保留多个来源。
- **厂商 HID** · 内置[协议矩阵及验证范围](PROTOCOLS.md)，区分主动电量查询与仅监听。覆盖罗技、AULA / Compx、VXE、MCHOSE、Razer、SteelSeries、Corsair、HyperX、Rapoo 等系列的特定硬件 ID。仅监听的设备需要固件或其他软件产生对应报告。
- **其他接收器** · 根据产品信息和同容器的 HID 集合识别。界面显示“协议待适配”。设置可隐藏这类条目。ASUS AURA 0B05:1939 已排除。

2.4G 接收器在线但暂时读不到电量时，显示“休眠中 · 上次读数”，展开详情可查看原采样时间。最近读数保存在 `%AppData%\WirelessBatteryBar\cache.json`，扫描确认接收器拔出后清除。仅采样时间变化时只更新内存，重启后休眠设备的时间以最近一次写盘为准。若用户目录禁止写入，将尝试使用 EXE 同目录的 `cache.json` 并在诊断中提示。分发时只复制 EXE。首次扫描尚无有效历史值时仍显示 **—**。打开详情时如有休眠或未知电量，或距上次扫描已超过 5 秒，会自动刷新。HID++ 读数到达后立即预览，实际耗时取决于硬件响应和重试。

### 自定义 HID 规则

在诊断窗口选择目标端点，点击“复制 JSON 规则模板”。将规则数组保存到 `%AppData%\WirelessBatteryBar\protocols.json`，下次刷新即加载。以下模板默认关闭。

```json
[
  {
    "Enabled": false,
    "Vid": 13784,
    "Pid": 307,
    "Page": 12,
    "Usage": 1,
    "Command": "",
    "Prefix": "",
    "Offset": 0,
    "Name": "自定义设备"
  }
]
```

四个标识字段使用十进制整数，必须同时匹配。仅在掌握该端点已验证的协议后启用。Command 必须为空，包含非空命令的旧规则不会执行。Prefix 使用十六进制字节，可用空格、连字符或冒号分隔，也支持 0x 前缀。仅监听输入报告。Prefix 是必填响应前缀；Offset 是包含报告 ID 在内的零基字节偏移。解析器仅接受 0–100 的百分比。内置 MOONDROP 解析器还会判断耳机在线位，无需为它添加规则。

### 构建、测试与探测

在仓库根目录运行以下命令。分享诊断文件前，请检查设备名称、蓝牙地址和设备路径等信息。

```powershell
$sdk = Join-Path $HOME '.dotnet\dotnet.exe'
if (!(Test-Path $sdk)) { $sdk = 'dotnet' }
& $sdk build WirelessBatteryBar.sln -c Release
& $sdk test WirelessBatteryBar.sln -c Release
$app = '.\src\WirelessBatteryBar.App\bin\Release\net8.0-windows10.0.19041.0\WirelessBatteryBar.App.exe'
& $app --probe-once | ConvertFrom-Json | Format-Table Name, Hardware, BatteryPercent, Protocol
& $app --probe-once --diagnostics | Set-Content -Encoding utf8 diagnostics.json
& $app --render-previews .\dist\previews | Out-Null
& $app
```

`--render-previews <目录>` 使用四台示例设备和真实 WPF 控件生成 192 DPI 的详情与模拟任务栏预览 `overview.png` 和设备管理预览 `device_manager_preview.png`。此命令不扫描硬件，不修改设置，也不启动常驻程序。

`--probe-once` 输出 UTF-8 JSON 并退出，包含真实读数、协议来源与采样时间。附加 `--diagnostics` 可检查各端点的报告长度、匹配结果和超时。测试项目通过 MSBuild 使用 dotnet 宿主运行 xUnit v3，适用于限制父进程访问或命名管道的主机。

[返回顶部](#wirelessbatterybar-plus)

---

## English

**[Download Plus source (ZIP)](https://github.com/JAYxxox/WirelessBatteryBar-Plus/archive/refs/heads/fix/wireless-device-support.zip)** · [Browse the Plus branch](https://github.com/JAYxxox/WirelessBatteryBar-Plus/tree/fix/wireless-device-support) · [Build and launch](#build-and-launch)

This project is a fork of [WirelessBatteryBar](https://github.com/MISHELEXUSIAI/WirelessBatteryBar). The `main` branch retains the upstream application code. Build `fix/wireless-device-support` to use the features below. The ZIP contains source code and requires a build before first use.

| Plus feature | What to expect |
| --- | --- |
| ATK 8K mouse receiver `373B:1278` | Reads the battery percentage over CompX. |
| Flydigi Apex 4 | With the 2.4 GHz receiver, switch to **DInput** (`04B4:2412`) for battery readings in 20% steps. Level 4 appears as **≈80%**. Only device recognition has been verified in XInput mode. |
| XIBERIA S21GS PRO `0D8C:0331` | Detects the receiver. The headset battery level is unavailable and appears as **—**. |
| Bluetooth connection filter | Hides paired but disconnected devices by default. To include them, open Appearance & alerts (外观与提醒) and enable 显示已配对但未连接的蓝牙设备. |

The app reads HID, Bluetooth and XInput data locally without administrator privileges. **—** means no reading is available. **≈** marks an estimate.

### Build and launch

Extract the Plus source ZIP. On Windows 10 version 2004 or later (x64), install the .NET 8 SDK and PowerShell 7. Open PowerShell in the directory containing `publish.ps1` and run the commands below. The first restore needs access to NuGet.

```powershell
.\publish.ps1
.\dist\WirelessBatteryBar.exe
```

The script publishes a self-contained executable and runs a device scan. If initial extraction fails, it tries extracting the native libraries from the workspace into the local temporary directory and repeats the scan.

For daily use, double-click `dist\WirelessBatteryBar.exe`. It includes the runtime and needs a writable temporary directory on first launch. The framework-dependent `WirelessBatteryBar.App.exe` built below requires the .NET 8 Desktop Runtime. Both executables run without a console. Launching a DLL through `dotnet` ties the process to its console.

Startup uses the full executable path. If you move the app, turn startup off and back on.

### Using the app

Hover over the widget for about 220 ms to open the details card. Move onto the card to keep it open. Click the widget or tray icon to pin it. Press Esc or click outside to dismiss it.

Double-click a device name and press Enter to save an alias. Expand a device to see its protocol, VID:PID, voltage when available, and sample time.

| Taskbar style | Display |
| --- | --- |
| Rings (独立) | One ring per device with a category icon and a lightning bolt while charging. |
| RingPercent (数值) | A compact ring with a percentage. |
| Bars (柱状) | A category icon and a vertical battery bar. |
| NestedRings (多环) | Up to four rings, ordered from the outside in. Hover for names and levels. **+N** counts additional devices. |

Select a style at the top of the details card. The app highlights and saves your choice. You can also cycle through styles from the widget or tray context menu. Nested rings work best with three or four devices. Other styles use the configured device limit.

Open Device visibility (设备显示管理) at the bottom of the card or from the tray menu. Turning off 显示 hides a device from the taskbar, tray and details card. You can restore it in the same panel. Low-battery alerts work independently of visibility.

Settings control spacing, the device limit, polling interval and alert threshold. Disable the taskbar widget for tray-only mode. Settings are saved to `%AppData%\WirelessBatteryBar\settings.json`, with a fallback to `settings.json` beside the executable.

Closing the details, settings or diagnostics window leaves the app running. Choose 退出 at the bottom of the card or in the widget or tray context menu to quit.

### Devices and protocols

- **Logitech** supports short and long HID++ reports. The app checks receiver slots 1–6 and direct address FF, trying UnifiedBattery, BatteryStatus, voltage estimates and legacy registers in that order. Each exchange times out after 280 ms. The first timeout or I/O failure per slot triggers one retry in a new session.
- **MOONDROP GM01 Pro** matches primary and compatible endpoints for `35D8:0133` and checks the response header, online flag and battery range.
- **Bluetooth** combines Windows PnP battery properties with the GATT Battery Service on connected BLE devices. The app removes audio endpoint suffixes and matches readings by Bluetooth address and container ID. PnP values reflect the last Windows report. Plus suppresses stale levels for disconnected devices even when you choose to show them.
- **Standard HID and controllers** use HID battery usages, Windows.Gaming.Input reports and XInput levels. Vendor protocols include GameSir, 8BitDo, Flydigi and ROG. Ambiguous matches remain separate.
- **Vendor HID** support depends on the hardware ID. The [protocol matrix (Chinese)](PROTOCOLS.md) covers Logitech, AULA / CompX, VXE, MCHOSE, Razer, SteelSeries, Corsair, HyperX, Rapoo and others. Passive listeners rely on firmware or another application to produce reports.
- **Other receivers** are identified from product information and HID collections in the same container. Settings can hide entries marked 协议待适配 (unsupported protocol). ASUS AURA `0B05:1939` is excluded.

#### Cached readings

If a 2.4 GHz receiver remains present but the device stops responding, the app shows 休眠中 · 上次读数 (sleeping · last reading). Expand the entry to check the sample time. Without an earlier reading, the app shows **—**.

The cache lives in `%AppData%\WirelessBatteryBar\cache.json`. If that location is unwritable, the app tries `cache.json` beside the executable and reports the fallback in diagnostics. A scan that confirms receiver removal clears its entries. Timestamp-only changes stay in memory, so after a restart a sleeping device shows the last saved sample time. Distribute only the executable.

Opening the details card triggers a refresh if a device is asleep, a level is unknown or the last scan was over five seconds ago. HID++ readings appear as they arrive. Response times depend on hardware and retries.

### Custom HID rules

Select an endpoint in diagnostics and click 复制 JSON 规则模板 (Copy JSON rule template). Save the array to `%AppData%\WirelessBatteryBar\protocols.json`. The app reloads it on the next refresh. This example is disabled by default.

```json
[
  {
    "Enabled": false,
    "Vid": 13784,
    "Pid": 307,
    "Page": 12,
    "Usage": 1,
    "Command": "",
    "Prefix": "",
    "Offset": 0,
    "Name": "Custom device"
  }
]
```

Enable a rule only after verifying the endpoint protocol. All four decimal identifiers must match. Rules only listen for input reports. Keep `Command` empty. Older rules with a nonempty command are skipped.

`Prefix` is required. Enter hexadecimal bytes separated by spaces, hyphens or colons. The parser accepts `0x` prefixes. `Offset` is a zero-based byte position that includes the report ID. Only percentages from 0 to 100 are accepted. The built-in MOONDROP parser also checks the headset online flag, so it needs no custom rule.

### Development and diagnostics

Run these commands from the repository root. Before sharing diagnostics, review the file for device names, Bluetooth addresses and device paths.

```powershell
$sdk = Join-Path $HOME '.dotnet\dotnet.exe'
if (!(Test-Path $sdk)) { $sdk = 'dotnet' }
& $sdk build WirelessBatteryBar.sln -c Release
& $sdk test WirelessBatteryBar.sln -c Release
$app = '.\src\WirelessBatteryBar.App\bin\Release\net8.0-windows10.0.19041.0\WirelessBatteryBar.App.exe'
& $app --probe-once | ConvertFrom-Json | Format-Table Name, Hardware, BatteryPercent, Protocol
& $app --probe-once --diagnostics | Set-Content -Encoding utf8 diagnostics.json
& $app --render-previews .\dist\previews | Out-Null
& $app
```

- `--probe-once` writes UTF-8 JSON with device readings, protocols and sample times, then exits. Add `--diagnostics` for endpoint report lengths, matching results and timeouts.
- `--render-previews <directory>` uses four sample devices and the actual WPF controls to render `overview.png` and `device_manager_preview.png` at 192 DPI. It does not scan hardware, change settings or start the background app.
- The test project runs xUnit v3 through MSBuild and the dotnet host to support environments with restricted parent-process or named-pipe access.

[返回顶部 / Back to top](#wirelessbatterybar-plus)
