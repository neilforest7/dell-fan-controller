# Dell Fan Control

为 Dell PowerEdge 设置固定风扇转速。应用后即可关闭窗口，无需 Windows 后台服务。支持整机调速、单风扇调速、预设、温度与 RPM 监测。

![Dell Fan Control 1.1.0 离线演示](docs/preview.png)

## 使用条件

Windows x64 单文件应用，用于支持 Dell OEM 风扇指令的 PowerEdge。需要在 iDRAC 启用 IPMI over LAN，并使用有控制权限的账号。

## 固定转速

1. 打开 `dist\DellFanControl.exe`，填写 iDRAC 地址、用户名和密码。默认使用 lanplus。需要查看 RPM 和温度时，点击「连接并读取」。
2. 拖动「全部风扇目标转速」滑块、输入百分比或选择预设。点击「应用全部」，核对目标地址和百分比后确认。单独调速需先读取风扇，点击对应行的「应用」。
3. 等待「iDRAC 已接受命令」。建议刷新传感器，检查实际 RPM 和负载下的温度。关闭窗口后程序退出，控制器继续执行固定设置。写入途中关闭会等命令完成。
4. 要重新启用温控，打开软件，连接同一台 iDRAC，点击「恢复自动调速」。可直接操作，无需先测试连接。

**手动模式影响整机，即使只调整一个风扇。** 百分比是 PWM 目标值，实际 RPM 取决于硬件。滑块不代表从服务器读回的设置。固定值过低可能导致过热，应用退出后没有软件温度保护。服务器或 iDRAC 重启、固件变更后需重新确认控制状态。不同型号对单风扇编号和 OEM 命令的支持可能不同。

下发失败时，程序会尝试恢复整机自动调速。如果提示状态未知，请立即检查 iDRAC 和散热情况，重新执行「恢复自动调速」。

## 本地数据

密码默认不保存。启用保存后，密码通过当前 Windows 用户的 DPAPI 加密。配置位于 `%APPDATA%\DellFanControl\settings.json`，日志位于 `%LOCALAPPDATA%\DellFanControl\logs`。演示模式使用内置 R730xd 快照，隔离真实配置和 IPMI 命令。

## 构建和离线检查

在 Windows x64 安装 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) 或更新版本。在仓库根目录运行 PowerShell。

```powershell
.\build.ps1
.\dist\DellFanControl.exe --demo
```

首次构建会下载 [Dell EMC Fans Controller 1.0.2 发布包](https://github.com/zzccchen/DellEmcFansController/releases/tag/v1.0.2)，校验 SHA-256 后只提取 `ipmitool.exe` 和四个 Cygwin DLL。生成的 `dist\DellFanControl.exe` 包含这些依赖和 .NET 运行时。日常使用直接打开 EXE 即可。

运行 `dotnet run --project checks -c Release` 可离线检查固定转速命令和失败恢复流程。检查使用模拟控制器，无需连接服务器。

## 致谢

感谢 [@zzccchen 的 DellEmcFansController v1.0.2](https://github.com/zzccchen/DellEmcFansController)，尤其是单风扇控制的实现思路和 Windows 工具包。也感谢 [@cw1997 的原始项目](https://github.com/cw1997/dell_fans_controller) 和 [@jiafeng5513 的 v1.0.1](https://github.com/jiafeng5513/dell_fans_controller)。

本项目使用 .NET 8 WinForms 重新实现界面与控制流程。上游控制器采用 Apache-2.0。构建时获取的 [ipmitool](https://github.com/ipmitool/ipmitool)、[Cygwin](https://www.cygwin.com/) 及相关库各自适用其原有许可。本项目与 Dell 无官方关联。

## 许可证

Dell Fan Control 使用 [Apache License 2.0](LICENSE)。第三方依赖与项目来源见 [NOTICE](NOTICE)。
