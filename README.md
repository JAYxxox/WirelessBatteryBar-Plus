# WirelessBatteryBar

在 Windows 任务栏通知区域旁查看无线鼠标、键盘、耳机和手柄的电量。应用在本机读取 HID、蓝牙和 XInput，无需管理员权限。设备不提供百分比时显示 **—**，估算值带 **≈**。

## 使用

启动后默认显示设备图标与电量环。悬停约 220 ms 打开详情，移入卡片可继续查看。单击小组件或托盘图标固定详情，按 Esc 或点击外部关闭。双击设备名后按 Enter 保存别名，展开箭头可查看协议、VID:PID、电压和更新时间。

| 任务栏样式 | 内容 |
| --- | --- |
| Rings | 每个设备一枚电量环，中央为类别图标，充电时带闪电 |
| RingPercent | 紧凑电量环与百分比 |
| Bars | 类别图标与竖向电量条 |

设置中可调整间距、设备数、轮询间隔和提醒阈值。关闭任务栏小组件可进入仅托盘模式。右键任务栏小组件或托盘图标可打开设置、诊断或退出。

## 设备与协议

- **Logitech** · 支持 HID++ 长、短报告，扫描接收器槽位 1–6 与直连地址 FF。优先读取 UnifiedBattery，其次 BatteryStatus、电压估算及旧式寄存器。接收器在线时，休眠或关机的鼠标可能没有读数。
- **MOONDROP GM01 Pro** · 匹配 35D8:0133 的主端点与兼容端点，检查响应头、在线位和电量范围。
- **蓝牙** · 读取 Windows PnP 电池属性，并查询已连接 BLE 设备的 GATT Battery Service。清理音频端点后缀，通过蓝牙地址和容器标识合并读数。PnP 显示的是 Windows 最近报告的值。
- **标准 HID 与手柄** · 读取 Battery Strength 和 Battery System 描述符。XInput 档位、DualSense、DualShock 4 和 Switch Pro 的分档电量显示为估算值。
- **厂商 HID** · 按型号和端点匹配 Razer DeathAdder V2 Pro、SteelSeries Nova Elite、Corsair VOID Elite、HyperX Cloud Alpha 2 / Cloud Core、ASUS ROG Raikiri II 和 Rapoo VT9 Pro。协议参考 [HaloBattery 设备记录](https://github.com/HeyOkay/HaloBattery/blob/main/docs/protocols.md) 与 [Razer 电量报告](https://github.com/xzeldon/razer-battery-report)。这些扩展型号仍需对应实机复核。
- **其他接收器** · 例如 Compx 3554:FA09，仅根据产品信息和同容器的 HID 集合识别。界面显示“协议待适配”。设置可隐藏这类条目。ASUS AURA 0B05:1939 已排除。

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
$sdk = 'C:\Users\shenx\.dotnet\dotnet.exe'
& $sdk build WirelessBatteryBar.sln -c Release
& $sdk test WirelessBatteryBar.sln
$app = '.\src\WirelessBatteryBar.App\bin\Release\net8.0-windows10.0.19041.0\WirelessBatteryBar.App.exe'
& $app --probe-once | ConvertFrom-Json | Format-Table Name, Hardware, BatteryPercent, Protocol
& $app --probe-once --diagnostics | Set-Content -Encoding utf8 diagnostics.json
& $app
```

`--probe-once` 输出 UTF-8 JSON 并退出，包含真实读数、协议来源与采样时间。附加 `--diagnostics` 可检查各端点的报告长度、匹配结果和超时。测试项目通过 MSBuild 使用 dotnet 宿主运行 xUnit v3，适用于限制父进程访问或命名管道的主机。
