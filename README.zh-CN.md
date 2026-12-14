# <img src="docs/images/logo.svg" width="288" alt="vrime">

[English](README.md) · 简体中文 · [繁體中文](README.zh-TW.md) · [下载发布版](https://github.com/totorowldox/vrime/releases) · [Windows 构建](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

vrime 是一款 SteamVR 键盘，让你在 VRChat 里用自己的 [Rime](https://rime.im) 方案打中文。

![用双拼输入「你好世界」并选择候选词](docs/images/demo.gif)

## 功能特色

- **在 VR 里用 Rime**：切换方案、调整输入选项、选词都不用回到桌面。
- **按键标注跟随方案**：拉丁字母旁自动显示注音符号和声调，或仓颉、速成字根。
- **按手柄拦截扳机输入**：一只手打字，另一只手仍能操作游戏。
- **直发 VRChat 聊天框**：在键盘上编辑消息，通过 OSC 发送，不用复制粘贴。

## 开始使用

请先确认[小狼毫](https://github.com/rime/weasel)能在 Windows 10 或 11（x64）上正常输入中文。VR 模式另需 SteamVR 和支持 Direct3D 11 的显卡。

1. 下载 [Windows x64 压缩包](https://github.com/totorowldox/vrime/releases/latest)，完整解压后运行 `vrime.exe`。保留同目录下的 `SteamVR` 文件夹。
2. 在 VRChat 中打开 **Action Menu → Options → OSC → Enabled**。
3. 启动 SteamVR。双击**左手柄**的 **Y**（Touch）、**B**（Index）或**菜单键**（Vive）即可显示或隐藏键盘。
4. 用任一手柄指向按键，扣动扳机输入。选好候选词后，点**发送**。

没有头显也可以用。双击系统托盘里的 vrime 图标，用鼠标或实体键盘输入。桌面工具栏的「显示浮窗」也能调出 VR 键盘。

![消息区已输入「你好」，蓝色编码 shi jie 的首选词是「世界」](docs/images/keyboard.png)

## 输入技巧

- VRChat 每条消息最多 144 个字符。没有待确认的编码时，按回车也能发送。
- 移动光标、粘贴或切换方案前，先确认或取消蓝色的编码。
- 点击消息区可定位光标，按住 **⌫** 可连续删除。
- 点空格旁的 **Rime** 切换方案或调整选项。如果打不开菜单，请检查 `switcher/hotkeys` 是否包含 `F4`、`Control+grave` 或 `Control+Shift+grave`。
- 键盘可在拉丁字母旁显示注音符号或仓颉、速成字根。更改标注不会改变发给 Rime 的按键。

### 打字时误触游戏里的按钮？

1. vrime **设置 → SteamVR**：勾选「指向键盘时阻止扳机输入传给 VR 应用」，然后点**应用**。
2. **SteamVR 设置 → 开发者**：开启 **Enable global input from overlays (Experimental)**。这会授予所有浮窗全局输入权限。

先指向键盘再扣扳机。只有这只手柄的扳机输入会被拦截，直到松开为止。效果取决于游戏的按键绑定，不影响其他浮窗。

如果更新后自定义绑定失效，可在 SteamVR 中恢复 [vrime 的默认绑定](SteamVR/)。

## 设置

从托盘或桌面工具栏打开**设置**。按键音和 VRChat 的发送提示音可分别设置。

<img src="docs/images/settings.png" width="480" alt="按键反馈、OSC、键盘位置和 SteamVR 设置">

首次连接时，vrime 会开启「随 SteamVR 启动」。自动启动时，vrime 随 SteamVR 一起退出；手动启动时，vrime 会留在托盘等待重连。要完全退出，右键点击托盘图标，选择「退出」。

OSC 默认将输入状态和已发送的消息发往本机 `127.0.0.1:9000`。如需更改目标，请只填写可信地址。

## Rime 配置

在小狼毫里修改配置后，重启 vrime。vrime 会从 `%APPDATA%\Rime`（或小狼毫指定的 `RimeUserDir`）复制配置，但使用独立的用户词库。**两边学到的词不会同步。**

不要直接修改 `%LOCALAPPDATA%\vrime\Rime\user\` 下的副本。大文件可能使用硬链接，修改副本会影响原文件。

## 从源码构建

安装 [.NET 10 SDK（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)，在仓库根目录用 PowerShell 执行：

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

`./scripts/package.ps1` 会在 `bin/releases/` 生成自带运行时的 ZIP。

## 许可证

vrime 源代码采用 [MPL-2.0](LICENSE)，官方 ZIP 中的 `SOURCE.txt` 附有对应源码链接。第三方许可见[第三方声明](THIRD-PARTY-NOTICES.txt)；ZIP 内 `dotnet/` 目录有 .NET 运行时的许可。

- [OpenVR](https://github.com/ValveSoftware/openvr)：Valve，BSD 3-Clause，见[许可证](OpenVR/LICENSE)
- [librime](https://github.com/rime/librime)：BSD 3-Clause，从本机小狼毫加载，不随程序分发

另见[开发路线图](ROADMAP.md)。
