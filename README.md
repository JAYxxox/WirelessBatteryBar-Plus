# WirelessBatteryBar

在 Windows 任务栏通知区域旁查看无线鼠标、键盘、耳机和手柄的电量。应用在本机读取 HID、蓝牙和 XInput，无需管理员权限。设备不提供百分比时显示 **—**，估算值带 **≈**。

## 打包与启动

在 Windows x64 上安装 .NET 8 SDK 后，在仓库根目录使用 PowerShell 7 运行以下命令。脚本会发布自包含单文件并执行设备探测。若首次解包失败，脚本会尝试从工作区预解包到本机临时目录并复测。

```powershell
.\publish.ps1
.\dist\WirelessBatteryBar.exe
```

日常使用可直接双击 `dist\WirelessBatteryBar.exe`，无需安装 .NET 运行时。首次启动需要可写的临时目录来解包原生库。框架依赖版可双击下文的 `WirelessBatteryBar.App.exe`，需要 .NET 8 桌面运行时。两个 EXE 都是无控制台的 Windows 图形程序。开机自启记录当前 EXE 的完整路径，移动程序后请重新勾选。用 `dotnet xxx.dll` 启动会受控制台生命周期影响。

## 使用

启动后默认显示设备图标与电量环。悬停约 220 ms 打开详情，移入卡片可继续查看。单击小组件或托盘图标固定详情，按 Esc 或点击外部关闭。双击设备名后按 Enter 保存别名，展开箭头可查看协议、VID:PID、电压和更新时间。

| 任务栏样式 | 内容 |
| --- | --- |
| Rings | 每个设备一枚电量环，中央为类别图标，充电时带闪电 |
| RingPercent | 紧凑电量环与百分比 |
| Bars | 类别图标与竖向电量条 |
| NestedRings | 多环嵌套，由外向内对应前 4 台设备，悬停查看名称和电量，多余设备显示为 +N |

在经典深色详情卡片顶部点选「多环」「独立」「数值」或「柱状」，即可切换任务栏样式。当前选项会高亮并自动保存。也可右键任务栏小组件或托盘图标循环切换。点击详情底部的「设备显示管理」或右键托盘图标进入管理页。关闭某台设备的「显示」后，任务栏、托盘和详情列表同步隐藏它，管理页仍可随时恢复。低电量提醒独立于显示选择。多环嵌套建议保留 3~4 台，其他模式沿用设备数上限。

设置优先写入 `%AppData%\WirelessBatteryBar\settings.json`。若无法写入，尝试保存到程序目录的 `settings.json`。

设置中可调整间距、设备数、轮询间隔和提醒阈值。关闭任务栏小组件可进入仅托盘模式。关闭详情、设置或诊断窗口后程序继续常驻。点击详情卡片底部的「退出」，或右键任务栏小组件、托盘图标选择「退出」即可结束程序。

## 设备与协议

- **Logitech** · 支持 HID++ 长、短报告，扫描接收器槽位 1–6 与直连地址 FF。优先读取 UnifiedBattery，其次 BatteryStatus、电压估算及旧式寄存器。每次交互超时 280 ms，每个槽位首次超时或 I/O 失败会重开会话重试一次。
- **MOONDROP GM01 Pro** · 匹配 35D8:0133 的主端点与兼容端点，检查响应头、在线位和电量范围。
- **蓝牙** · 读取 Windows PnP 电池属性，并查询已连接 BLE 设备的 GATT Battery Service。清理音频端点后缀，通过蓝牙地址和容器标识合并读数。PnP 显示的是 Windows 最近报告的值。
- **标准 HID 与手柄** · 读取 Battery Strength 和 Battery System 描述符。XInput 档位、DualSense、DualShock 4 和 Switch Pro 的分档电量显示为估算值。
- **厂商 HID** · 按型号和端点匹配 Razer DeathAdder V2 Pro、SteelSeries Nova Elite、Corsair VOID Elite、HyperX Cloud Alpha 2 / Cloud Core、ASUS ROG Raikiri II 和 Rapoo VT9 Pro。协议参考 [HaloBattery 设备记录](https://github.com/HeyOkay/HaloBattery/blob/main/docs/protocols.md) 与 [Razer 电量报告](https://github.com/xzeldon/razer-battery-report)。这些扩展型号仍需对应实机复核。
- **AULA / Compx 2.4G** · 支持狼蛛 F108（3554:FA09）的 20 字节查询，以及匹配的 3554 / 25A7 接收器的 17 字节查询。17 字节协议已通过模拟帧测试，仍需对应硬件复核。
- **其他接收器** · 根据产品信息和同容器的 HID 集合识别。界面显示“协议待适配”。设置可隐藏这类条目。ASUS AURA 0B05:1939 已排除。

2.4G 接收器在线但暂时读不到电量时，显示“休眠中 · 上次读数”，展开详情可查看原采样时间。最近读数保存在 `%AppData%\WirelessBatteryBar\cache.json`，扫描确认接收器拔出后清除。仅采样时间变化时只更新内存，重启后休眠设备的时间以最近一次写盘为准。若用户目录禁止写入，将尝试使用 EXE 同目录的 `cache.json` 并在诊断中提示。分发时只复制 EXE。首次扫描尚无有效历史值时仍显示 **—**。打开详情时如有休眠或未知电量，或距上次扫描已超过 5 秒，会自动刷新。HID++ 读数到达后立即预览，实际耗时取决于硬件响应和重试。

## 自定义 HID 规则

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

四个标识字段使用十进制整数，必须同时匹配。仅在掌握该端点已验证的协议后启用。Command 和 Prefix 使用十六进制字节，可用空格、连字符或冒号分隔，也支持 0x 前缀。空 Command 表示只监听输入报告。Prefix 是必填响应前缀；Offset 是包含报告 ID 在内的零基字节偏移。解析器仅接受 0–100 的百分比。内置 MOONDROP 解析器还会判断耳机在线位，无需为它添加规则。

## 构建、测试与探测

需要 Windows 10 2004 或更新版本，以及 .NET 8 SDK。首次还原需要访问 NuGet。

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
