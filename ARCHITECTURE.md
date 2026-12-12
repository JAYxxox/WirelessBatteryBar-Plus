# WirelessBatteryBar — Architecture & Implementation Specification

## 1. Project Overview
**WirelessBatteryBar** is a lightweight, native Windows 10/11 desktop utility (C# / WPF / .NET 8) that displays real-time battery levels for **2.4GHz wireless receiver devices** (mice, keyboards, headsets, gamepads) and **Bluetooth devices** directly on the **right side of the Windows taskbar** (adjacent to the notification area chevron `^`), with a modern Fluent Dark hover preview and click-to-pin detail flyout.

### Environment & Toolchain (Verified on Host)
- **OS**: Windows 10 Pro x64 (Build 19045)
- **.NET 8 SDK**: `%USERPROFILE%\.dotnet\dotnet.exe` (`8.0.428`) or system `dotnet`
- **Target Framework**:
  - Core library: `net8.0-windows10.0.19041.0`
  - WPF App: `net8.0-windows10.0.19041.0` (`UseWPF=true`, `UseWindowsForms=true` for `NotifyIcon` companion tray support)
  - Unit Tests: `net8.0-windows10.0.19041.0` (xUnit)

---

## 2. Repository Layout
```text
WirelessBatteryBar/
├── ARCHITECTURE.md
├── README.md
├── WirelessBatteryBar.sln
├── .gitignore
├── src/
│   ├── WirelessBatteryBar.Core/
│   │   ├── Models/
│   │   │   ├── DeviceBatteryInfo.cs
│   │   │   ├── DeviceCategory.cs
│   │   │   ├── ConnectionType.cs
│   │   │   ├── ChargingState.cs
│   │   │   ├── AppSettings.cs
│   │   │   └── HidDiagnosticEntry.cs
│   │   ├── Native/
│   │   │   ├── HidNative.cs          # SetupAPI + hid.dll + Overlapped Read/Write + HidP_GetCaps/ValueCaps
│   │   │   ├── PnpBatteryNative.cs   # SetupDiGetDevicePropertyW (DEVPKEY_Bluetooth_Battery)
│   │   │   └── XInputNative.cs       # XInput1_4.dll XInputGetBatteryInformation
│   │   ├── Protocols/
│   │   │   ├── IDeviceBatteryProvider.cs
│   │   │   ├── BluetoothBatteryProvider.cs      # PnP DEVPKEY_Bluetooth_Battery + WinRT BLE GATT 0x180F/0x2A19
│   │   │   ├── LogitechHidppProvider.cs         # Logitech HID++ 2.0 (0x1004/0x1000/0x1001/0x0005/0x0003) & 1.0 fallback
│   │   │   ├── MoondropHeadsetProvider.cs       # Moondrop GM01 Pro (35D8:0133) 0x4B 0x80 0x27 0x00 protocol
│   │   │   ├── StandardHidBatteryProvider.cs    # Generic HID Usage Page 0x06/0x20 & 0x84/0x85 Battery Strength
│   │   │   ├── GamepadBatteryProvider.cs        # WGI + XInput 2.4G + DualSense/DS4 + Switch Pro HID
│   │   │   ├── VendorHidProviders.cs            # Razer (1532), SteelSeries (1038), Corsair (1B1C), HyperX (0951/03F0), ASUS ROG (0B05), Rapoo (24AE)
│   │   │   ├── CustomRuleProtocolProvider.cs    # User-extensible JSON rules (%AppData%\WirelessBatteryBar\protocols.json)
│   │   │   └── Generic24GDiscoveryProvider.cs   # Safe discovery of connected 2.4G receivers without public battery protocol (e.g., Compx 3554:FA09)
│   │   └── Services/
│   │       ├── BatteryMonitorService.cs         # Orchestrates all providers concurrently, deduplicates, caches, notifies UI
│   │       ├── DeviceNameFormatter.cs           # Category inference + user custom aliases
│   │       └── SettingsStore.cs                 # JSON settings persistence + Startup registry helper
│   └── WirelessBatteryBar.App/
│       ├── App.xaml / App.xaml.cs               # Single-instance mutex, tray icon, taskbar dock + flyout coordinator
│       ├── Native/
│       │   └── TaskbarInterop.cs                # Shell_TrayWnd / TrayNotifyWnd rect tracking, fullscreen detection, WS_EX_NOACTIVATE/TOOLWINDOW
│       ├── Controls/
│       │   └── BatteryRingControl.xaml/.cs      # Crisp vector arc ring + centered device icon + charging badge
│       ├── Views/
│       │   ├── TaskbarWidgetWindow.xaml/.cs     # Borderless taskbar-right overlay (Rings / RingPercent / Bars)
│       │   ├── DeviceFlyoutWindow.xaml/.cs      # Fluent Dark hover preview & click-to-pin detailed device cards
│       │   ├── DiagnosticsWindow.xaml/.cs       # Live HID/BT diagnostic inspector & custom rule helper
│       │   └── SettingsWindow.xaml/.cs          # Display mode, tray-only toggle, polling interval, low battery alert, autostart
│       ├── Services/
│       │   ├── TrayIconRenderer.cs              # Dynamic high-DPI NotifyIcon ring icon renderer (proper DestroyIcon cleanup!)
│       │   └── ThemePalette.cs                  # Fluent Dark colors & battery level color ramp
│       └── Assets/
│           └── DeviceIcons.xaml                 # Clean vector Path geometries (Mouse, Keyboard, Headset, Gamepad, Earbuds, Generic, Bolt)
└── tests/
    └── WirelessBatteryBar.Tests/
        ├── LogitechHidppParserTests.cs
        ├── MoondropParserTests.cs
        ├── VendorProtocolParserTests.cs
        ├── BluetoothDeduplicationTests.cs
        ├── CustomRuleEngineTests.cs
        └── BatteryMonitorServiceTests.cs
```

---

## 3. Verified Live Hardware Protocols (Host-Tested)
The following devices are physically connected on the host machine and MUST be accurately detected and displayed out-of-the-box:

1. **Logitech Lightspeed 2.4G Receiver (`VID 0x046D`, `PID 0xC543` — `PRO 2 LIGHTSPEED`)**
   - Interface: `UsagePage = 0xFF00`, `Usage = 0x0002`, `InputReportByteLength = 20`, `OutputReportByteLength = 20` (Long HID++ 2.0 Report ID `0x11`). Also support Short (`0x10`, len 7) for HID++ 1.0 fallback.
   - Scan receiver device indices `1..6` and `0xFF` (direct USB/wired mode).
   - Step A: Ping / GetProtocolVersion: `[0x11, devIdx, 0x00, 0x1A, 0x00, 0x00, 0xAA, 0...]` -> Verify response `[0x11, devIdx, 0x00, 0x1A, maj, min, 0xAA, ...]`.
   - Step B: Resolve feature indices via IRoot `getFeature` (`[0x11, devIdx, 0x00, 0x0A, hi, lo, 0...]` -> `resp[4]`):
     - `0x0005` (`DeviceName`): fn 0 = name length (`resp[4]`), fn 1 with offset = chunks of 16 UTF-8 bytes; fn 2 = `getDeviceType` (0=Keyboard, 3=Mouse, 8=Headset, etc.).
     - `0x1004` (`UnifiedBattery`): fn 1 (`[0x11, devIdx, fIdx, 0x1A, 0...]`) -> `resp[4]` = state of charge (`0..100`), `resp[5]` = battery level flags, `resp[6]` = charging status (`0=discharging`, `1=recharging`, `2=almost full`, `3=full`, `4=slow recharge`).
     - Fallback `0x1000` (`BatteryStatus`): fn 0 -> `resp[4]` = percentage, `resp[6]` = charging status.
     - Fallback `0x1001` (`BatteryVoltage`): fn 0 -> `(resp[4] << 8) | resp[5]` millivolts -> LiPo curve to percentage; `resp[6]` bit 7 = charging.
   - Verified host output: `PRO 2 LIGHTSPEED` -> `51%` discharging.

2. **MOONDROP GM01 Pro 2.4G Headset (`VID 0x35D8`, `PID 0x0133`)**
   - Primary endpoint (host-verified): `UsagePage = 0x000C`, `Usage = 0x0001`, `InputReportByteLength = 64`, `OutputReportByteLength = 64` (also try `UsagePage = 0xFF02`, `Usage = 0x0002` len 64/65 as fallback for other firmware revisions).
   - Query packet (64 bytes): `[0x4B, 0x80, 0x27, 0x00, 0x00, ...]`
   - Verified host response: `4B 80 27 06 00 00 00 00 01 32 00 00 ...`
     - Header check: `resp[0] == 0x4B && resp[1] == 0x80 && resp[2] == 0x27 && resp[3] >= 0x06`
     - `online = resp[8] != 0` (when 0, headset may be powered off/out of range)
     - `percentage = resp[9]` (`0..100`, e.g., `0x32 = 50%`)
   - Category: `DeviceCategory.Headset`, Connection: `2.4G`.

3. **Bluetooth Devices (e.g., `Redmi Buds 6 青春版`)**
   - Fast Win32 PnP scan: `SetupDiGetClassDevs(NULL, NULL, NULL, DIGCF_PRESENT | DIGCF_ALLCLASSES)` -> query `DEVPKEY_Bluetooth_Battery` (`GUID {104EA319-6EE2-4701-BD47-8DDBF425BBE5}`, `pid = 2`).
   - Verified host output: `Redmi Buds 6 青春版 Hands-Free AG` -> `80%` (clean suffix `" Hands-Free AG"` / `" Hands-Free"` / `" Avrcp Transport"` for display!).
   - Supplement with WinRT BLE GATT Battery Service (`0x180F` / `0x2A19`) for paired & connected BLE devices (mice/keyboards/gamepads/earbuds), deduplicating against PnP entries by Bluetooth address / normalized device name + container ID.

4. **Compx / Generic 2.4G Receivers (`VID 0x3554`, `PID 0xFA09`, etc.)**
   - **Safety Rule**: Never blindly send unverified write commands to unknown vendor HID endpoints!
   - Detect connected 2.4G receivers (whose HID product string contains `"2.4G"` / `"Wireless Receiver"` / `"Dongle"` or match known 2.4G receiver VIDs not already handled by a specific battery provider), infer category (Keyboard/Mouse/Headset/Gamepad) from sibling HID interfaces (`UP 0x01/U 0x06` keyboard, `UP 0x01/U 0x02` mouse, `UP 0x0B` headset, `UP 0x01/U 0x05` gamepad), and display them cleanly with `BatteryPercent = null` and status `"已连接（2.4G 协议待适配）"` unless a user rule in `protocols.json` matches.

5. **Additional Built-In 2.4G Providers (Broad Compatibility)**
   - **Standard HID Battery Page** (`UsagePage 0x06 / Usage 0x20` Battery Strength, `UsagePage 0x84/0x85`): Read via `HidD_GetFeature` / `HidP_GetUsageValue` without destructive writes.
   - **Gamepad Provider**:
     - XInput 1.4 (`XInputGetBatteryInformation` for slots 0..3 -> Empty/Low/Medium/Full mapped to 10%/35%/70%/100% with `IsApproximate = true`, wired vs wireless detection).
     - PlayStation DualSense (`054C:0CE6`, `054C:0DF2`) & DualShock 4 (`054C:05C4`, `054C:09CC`) HID input report battery byte parsing.
   - **Major 2.4G Vendor Providers** (strictly matched by VID + verified PID/UsagePage + read-only query frames with timeouts):
     - Razer (`VID 0x1532`) 90-byte feature report (`class 0x07, cmd 0x80` battery `0..255 -> 0..100%`, `cmd 0x84` charging)
     - SteelSeries (`VID 0x1038`) wireless headsets & mice
     - Corsair (`VID 0x1B1C`) Slipstream / wireless headsets
     - HyperX (`VID 0x0951`, `VID 0x03F0`) wireless headsets
     - ASUS ROG (`VID 0x0B05`) wireless mouse/headset receivers (exclude `PID 0x1939` motherboard AURA LED Controller!)
     - Rapoo (`VID 0x24AE`) 2.4G mice/keyboards
   - **Custom Rule Engine (`%AppData%\WirelessBatteryBar\protocols.json`)**: Passive input reports only. Nonempty commands are rejected. See [protocol matrix](PROTOCOLS.md) for built-in read queries and hardware evidence.

---

## 4. UI / UX Design Specification

### 4.1 Taskbar Right-Side Widget (`TaskbarWidgetWindow`)
- **Positioning**: Directly left of Windows 10/11 taskbar notification area (`TrayNotifyWnd` inside `Shell_TrayWnd`), vertically centered inside the taskbar height (`~40px` on 100% DPI). Supports bottom/top/left/right taskbar edge awareness (primarily optimized for horizontal bottom taskbar as in user's screenshot).
- **Window Flags**: `WindowStyle=None`, `AllowsTransparency=True`, `Background=Transparent`, `ShowInTaskbar=False`, `Topmost=True`, Win32 `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`.
- **Smart Visibility**:
  - Automatically hides when a foreground fullscreen app/game covers the primary monitor.
  - Dynamically re-anchors on DPI change, resolution change, taskbar resize, or tray chevron width change (e.g., when tray icons appear/disappear).
  - Optional horizontal offset fine-tuning slider in Settings (default `6px` gap left of `TrayNotifyWnd`) so users can fine-tune exact placement if they run other taskbar widgets.
- **Display Modes**:
  1. `Rings` (Default): Row of crisp 24×24px circular progress rings with centered minimal monochrome device glyph (Mouse / Keyboard / Headset / Gamepad / Earbuds) + tiny charging bolt accent. Up to `MaxTaskbarDevices` (default 5) rings, plus a compact `+N` pill if more devices exist.
  2. `RingPercent`: Compact 18×18px ring + bold tabular percentage (`51%`) per device.
  3. `Bars`: Compact vertical pill bars with tiny category glyph.
- **Companion System Tray (`NotifyIcon`)**:
  - Always available (or user can choose "Tray Only" mode to hide the taskbar overlay).
  - Renders a live dynamic multi-ring high-DPI tray icon reflecting the lowest/primary wireless device battery.
  - Properly destroys previous `HICON` handles via `DestroyIcon` to guarantee zero GDI handle leaks!

### 4.2 Hover Preview & Click Flyout (`DeviceFlyoutWindow`)
- **Hover Behavior**: Hovering over `TaskbarWidgetWindow` for `220ms` smoothly opens `DeviceFlyoutWindow` anchored right above the taskbar widget (clamped strictly inside monitor `WorkingArea`). Moving pointer into the flyout keeps it open; leaving both widget and flyout closes it after `320ms`.
- **Click Behavior**: Clicking `TaskbarWidgetWindow` (or left-clicking the Tray icon) pins the flyout open until the user clicks outside, presses `Esc`, or clicks the widget again.
- **Visual Style**: Modern Windows Fluent Dark (`#E8181A20` translucent dark card with subtle `#28FFFFFF` 1px border, `12px` corner radius, crisp typography, smooth animated width/arc transitions):
  - **Header**: App name + live badge (`3 台设备在线`), Refresh button, Quick Display Mode cycle button (`环形 / 数值 / 柱状`), Diagnostics icon button, Settings icon button.
  - **Device Cards**:
    - Left: 38×38px circular battery ring + centered device icon.
    - Middle: Device name (double-click or inline edit icon to set custom alias!), subtitle with connection pill (`2.4G · HID++`, `2.4G · 耳机`, `蓝牙`, `XInput`) + state pill (`充电中` / `低电量` / `已连接`).
    - Right: Large tabular percentage (`51%`) or `—` when protocol unknown + subtle expand chevron showing `VID:PID`, protocol name, voltage/raw info, last updated time.
    - Bottom of card: Slim 3px smooth battery progress bar with color ramp.
  - **Empty / Scanning State**: Clean status indicator while initial scan runs or when no wireless devices are connected.
  - **Footer**: Last updated time (`刚刚刷新`) + quick toggles for Startup & Low-Battery Alert.

### 4.3 Diagnostics & Settings
- **DiagnosticsWindow**: Read-only table of all detected 2.4G/HID/Bluetooth endpoints (VID, PID, UsagePage, Usage, In/Out/Feature lengths, Product string, Matched Provider, Battery/Status, Copy JSON template button for adding custom rules to `protocols.json`).
- **SettingsWindow**:
  - Display mode (`Rings` / `RingPercent` / `Bars`) + Show Taskbar Widget toggle + Show System Tray Icon toggle
  - Taskbar right-side horizontal offset adjustment (`px`) + Max visible rings
  - Poll interval (`15s` / `30s` / `60s` / `120s`, default `30s`)
  - Low-battery notification threshold (`15%` / `20%` / `25%`, default `20%`, notify once per discharge cycle)
  - Show generic 2.4G receivers with unknown battery protocol (default `true`, can be toggled off to hide `—` devices)
  - Launch at Windows startup (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`)

---

## 5. Engineering & Verification Gates
1. **Clean Build**: `dotnet build WirelessBatteryBar.sln -c Release` succeeds with **0 errors** and clean warnings.
2. **Unit Tests**: `dotnet test WirelessBatteryBar.sln` passes 100% of protocol parser, deduplication, custom rule engine, and monitor service tests.
3. **Live Host Verification**: Add a headless CLI probe flag (`--probe-once`) to `WirelessBatteryBar.App` (or a console dump mode) so we can verify real hardware readouts directly on this machine (`PRO 2 LIGHTSPEED`, `MOONDROP GM01 Pro`, `Redmi Buds 6 青春版`, `Compx 3554:FA09`) and also launch the live WPF taskbar UI to verify zero crashes/leaks!
4. **Security & Resource Safety**:
   - No admin privilege required.
   - No network access / telemetry.
   - Strict handle disposal (`SafeHandle`, `DestroyIcon`, `SetupDiDestroyDeviceInfoList`, `HidD_FreePreparsedData`).
   - Strict HID read-only safety (never write arbitrary bytes to unknown devices).
   - Safe startup registry value quoting (`"C:\...\WirelessBatteryBar.App.exe"`).
