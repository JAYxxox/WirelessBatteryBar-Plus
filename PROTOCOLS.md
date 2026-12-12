# 2.4G 电量协议与验证范围

[ProtocolMatrix.cs](src/WirelessBatteryBar.Core/Protocols/ProtocolMatrix.cs) 是编译进 Core 的强类型规则表。统计单位为不同的 VID:PID。一个接收器可能配套多款产品，同一产品也可能有不同的线缆与接收器 ID。

| 路径 | VID:PID 数量 | 使用条件 |
| --- | ---: | --- |
| 内置电量查询 | 72 | 接口号（复合端点严格匹配，非复合单接口仅限只读监听或显式建行变体）、Usage Page、Usage 和三种 Windows 报告长度必须全部匹配。打开句柄后再次核对硬件标识与能力，并用 [HidP_InitializeReportForID](https://learn.microsoft.com/windows-hardware/drivers/ddi/hidpi/nf-hidpi-hidp_initializereportforid) 在本地验证请求报告 ID。 |
| 仅监听输入或读取现有 Feature | 83 | 不发送输出报告或 SET_FEATURE。固件不主动推送、厂商程序未查询或报告未通过校验时可能没有读数。 |
| Windows 通用读取 | 不按 PID 统计 | 使用系统蓝牙接口、WGI、XInput 和 [HIDP_VALUE_CAPS](https://learn.microsoft.com/windows-hardware/drivers/ddi/hidpi/ns-hidpi-_hidp_value_caps)。 |

## 验证和证据

本次 Windows 探测读到 046D:C543、3554:FA09、35D8:0133 和 Redmi 蓝牙电量。3537:103E 使用此前实机帧回放。其余条目的协议来自下列资料。部分上游只记录了通信方向的报告大小，表中对其他方向设置了严格的匹配条件。新固件或其他接口布局可能不匹配。未经对应硬件复测，不能按规则条数推算可用型号数量。

- Logitech、AULA、MOONDROP 和 GameSir 延用本项目的设备记录。HID++ 在严格匹配 `FF00`（MI_02 或单接口，7/20B）和 `FF43`（`C09A`/`C094` 20B）的条件下覆盖 Unifying / Bolt / Lightspeed 接收器系列（`C52B`、`C548`、`C543`、`C547`、`C53F`、`C539` 等）。参见 [SAPJoy 说明](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/gamesir_sapjoy.md)。100E、1050 只监听。
- [CompX 17 字节](https://github.com/HeyOkay/HaloBattery/issues/87) 适配特定 VXE、VGN、Pulsar、Dark Project 设备。按实际百分比解析。[Redragon M915](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/docs/areson.md) 使用十档值，必须在同一容器找到唯一的 FF01 输入集合，才向 FF02 发送 Feature。20 字节协议区分本机 AULA 与 [MCHOSE](https://github.com/HeyOkay/HaloBattery/issues/378) 请求。另有 [K87 V3、A7 V3 / K5 Ultra 与 R9](https://github.com/HeyOkay/HaloBattery/issues/618) 校验帧。
- [Razer 电量协议](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/razer.cpp) 校验事务号、命令与 XOR。主动 Feature 仅限 [00AB、0296](https://github.com/HeyOkay/HaloBattery/issues/106) 与 [02C9](https://github.com/HeyOkay/HaloBattery/issues/703) 的指定端点。其他鼠标、HyperPolling 和耳机只读已有报告，可能陈旧。不会轮试事务号。
- [SteelSeries](https://github.com/krisgfx9/Wireless-Device-Battery-Monitor/blob/main/src/drivers/steelseries.cpp) 区分 Nova、Aerox、Prime 和 Rival。[Corsair](https://github.com/HeyOkay/HaloBattery/issues/204) 区分 Slipstream、Bragi 与 VOID。只读电量属性，不切换软件模式，不进行唤醒写入。需要握手的固件可能不回应。
- [HyperX、Rapoo、Darmoshark 与 ROG](https://github.com/HeyOkay/HaloBattery/blob/main/docs/protocols.md) 采用各自的数值、状态与电压校验。Rapoo 只监听，Darmoshark 仅读取已有状态。主板 AURA 0B05:1939 排除。
- [8BitDo 2069](https://github.com/HeyOkay/HaloBattery/issues/553) 只用厂商集合并校验目标、长度和 CRC16。[飞智 Vader 5 Pro](https://github.com/libsdl-org/SDL/blob/main/src/joystick/hidapi/SDL_hidapi_flydigi.c) 先读架构再判断连接状态，按五档估算。WGI 按控制器 ID 去重，仅唯一硬件配对时合并 HID。XInput 无可靠跨接口标识，仅在单槽与唯一 WGI Gamepad 时尝试合并，多手柄可能仍有重复条目。

## 扩展规则

新增 PID 时在对应家族的表项中记录接口与报告长度，并补充来源、正常回复、错误接口及畸形帧测试。Windows 报告长度包含报告 ID，未编号的报文也包含前导零。禁止按品牌、名称或 VID 单独授权写入。自定义 protocols.json 仅能监听，旧规则必须清空 Command。使用 --probe-once --diagnostics 对照实际设备。分享日志前删除容器标识和设备路径。
