# <img src="docs/images/logo.svg" width="288" alt="vrime">

[English](README.md) · 简体中文 · [繁體中文](README.zh-TW.md) · [下载发布版](https://github.com/totorowldox/vrime/releases) · [Windows 构建](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

在 VRChat 里用自己熟悉的 [Rime](https://rime.im) 方案打中文。vrime 在 SteamVR 中显示虚拟键盘和候选词，通过 OSC 把消息发送到 VRChat 聊天框。

vrime 使用[小狼毫](https://github.com/rime/weasel)自带的 Rime 引擎。没有头显也可以在桌面窗口用鼠标和实体键盘输入。

![用双拼输入「你好世界」并选择候选词](docs/images/demo.gif)

## 运行环境

- **桌面模式**：Windows 10 或 11（x64），已安装小狼毫，并且能正常输入中文。
- **VR 模式**：SteamVR 和支持 Direct3D 11 的显卡。
- **发送消息**：在 VRChat 中打开 **Action Menu → Options → OSC → Enabled**。

## 安装与启动

从 [GitHub Releases](https://github.com/totorowldox/vrime/releases) 下载 `vrime-vX.Y.Z-win-x64.zip`，完整解压到固定目录，然后运行 `vrime.exe`。压缩包已包含 .NET 运行时，不包含小狼毫。尚未发布的版本可[从源码构建](#从源码构建)。

启动后，vrime 会驻留在 Windows 系统托盘。双击托盘图标打开桌面键盘，右键菜单提供 **桌面键盘**、**设置**和 **退出**。关闭或最小化窗口只会隐藏键盘。再次运行程序会打开已有实例。

SteamVR 和 vrime 的启动顺序不限。SteamVR 退出后，vrime 会留在后台等待重新连接。发布版将 .NET 和 OpenVR 打包到 `vrime.exe` 中，启动时会将原生库解压到 .NET 缓存目录。请将 `SteamVR` 文件夹保留在程序旁边，以便 SteamVR 读取应用清单和手柄绑定。

## 发送第一条消息

1. 等待键盘下方显示当前 Rime 方案名称。
2. 在桌面工具栏点击 **显示浮窗**，或双击左手柄的 **B**（Index）、**Y**（Touch）或**菜单键**（Vive）。再次双击可隐藏键盘。
3. 用任一手柄指向按键，扣动扳机输入。候选栏上方的蓝色文字是尚未上屏的编码。选中候选词后，文字会插入顶部消息区。
4. 点击**发送**。没有正在输入的编码时，也可以按回车发送。

在桌面测试时可以跳过第 2 步。实体键盘输入也会经过 Rime，轻按 Shift 的行为取决于你的方案设置。

![双拼输入、候选栏和消息编辑区](docs/images/keyboard.png)

### 切换方案与选项

点击空格旁的 **Rime**，直接点选方案或选项。选项折叠时，先点选项组展开。可翻页，或按**取消**返回草稿。切换方案前请先完成组词。按钮需要 Rime 的 `switcher/hotkeys` 包含 `F4`、`Control+grave` 或 `Control+Shift+grave`。桌面窗口获得焦点时也可使用已配置的快捷键（通常是 F4 或 Ctrl 加反引号键），按 Esc 退出选单。

识别到对应方案时，键盘会同时显示原按键和大千式注音符号、声调或仓颉／速成字根。未知方案和英文模式默认显示拉丁字母。标注不改变发送给 Rime 的按键。

### 键盘操作

| 按键 | 功能 |
| --- | --- |
| ⇧ | 对下一个字符或 Tab 使用 Shift，再按一次取消 |
| Caps | 锁定大写字母，配合 Shift 临时切换大小写 |
| ← / → | 移动消息光标；组词时由 Rime 处理 |
| Del | 删除光标后的字符 |
| ⌫ | 删除光标前的字符；按住 450 毫秒后连续删除，每次删除时手柄振动一次。松开或移出按键即停止 |
| 复制 / Ctrl+C | 复制整条已上屏的消息，不含尚未确认的编码 |
| 粘贴 / Ctrl+V | 在光标处插入文本，不会自动发送；请先完成组词 |
| Tab | 将 Tab 交给 Rime，部分方案支持 Shift+Tab 反向切换 |
| 中 / 英 | 切换中文和 ASCII 模式 |
| ◀ ▶ | 候选词翻页 |
| 清空 | 清除编码和消息 |
| 发送 | 发送消息，限 144 个字符 |
| 隐藏 | 隐藏 VR 键盘 |

点击消息区即可定位光标。长消息会随光标滚动。实体键盘的 Home 和 End 可跳到消息开头和结尾。移动消息光标前，请先确认或取消当前输入。

只有按下粘贴时才会读取剪贴板。换行和制表符会转换成空格。粘贴后若超过长度限制，原消息会保持不变。

可在 SteamVR 中修改[默认手柄绑定](SteamVR/actions.json)。默认情况下，扳机输入也会传给当前 VR 应用。

如需阻止透传，在 vrime **设置 → SteamVR** 中勾选「指向键盘时阻止扳机输入传给 VR 应用」并应用。另需在 **SteamVR 设置 → 开发者** 中开启 **Enable global input from overlays (Experimental)**。该权限影响所有浮窗，vrime 仅读取它。先指向键盘再扣动扳机；双手独立，移开或隐藏后保持到松开为止。SteamVR 仪表板优先。效果取决于游戏绑定，不保证阻止其他浮窗接收输入。

若旧版自定义绑定无法输入，请切换到默认绑定或在「键盘扳机」中绑定「按键」和「扳机行程」。不要把其他操作绑定到该组。

## 设置

从托盘或桌面工具栏打开 **设置**。点击 **应用** 保存并立即应用，**恢复默认设置** 恢复表单默认值，**取消** 放弃未应用的修改。

| 分组 | 默认值 | 说明 |
| --- | --- | --- |
| 界面 → 语言 | 跟随 Windows | 可选 English、简体中文或繁體中文。应用后立即更新界面和键盘按钮，不影响 Rime 方案或输出文字。 |
| 界面 → 按键标注 | 自动（跟随 Rime 方案） | 可选仅拉丁字母、注音（大千式）或仓颉 / 速成。手动选择对中文模式下的所有方案生效。 |
| 按键反馈 | 按键音：关闭，手柄振动：中 | 两项可分别选择关闭、低、中或高。VR、鼠标和实体键盘输入时通过 Windows 音频输出播放按键音，包括长按退格连续删除。 |
| VRChat OSC | `127.0.0.1:9000`，提示音开启，发送间隔 1.5 秒 | 修改目标主机、UDP 端口、提示音和发送间隔 |
| VR 键盘 | 宽 75 厘米，前方 70 厘米，低于视线 30 厘米，倾角 30°，光标直径 15 毫米 | 应用修改时会根据头显位置重新摆放已显示的键盘 |
| SteamVR | 首次注册时开启自动启动 | 仅在连接 SteamVR 后可修改 |

OSC 默认发往本机。只将目标改为可信主机，因为它会收到输入状态（`/chatbox/typing`）和已发送的消息（`/chatbox/input`）。

<img src="docs/images/settings.png" width="480" alt="OSC、键盘位置和 SteamVR 启动设置">

### 随 SteamVR 启动

首次连接时，vrime 会注册[应用清单](SteamVR/vrime.vrmanifest)并开启自动启动。该偏好由 SteamVR 保存。也可以在 **SteamVR Settings → Startup / Shutdown → Choose Startup Overlay Apps** 中修改。

每次连接都会更新注册路径，包括通过 `dotnet run` 启动时。更换版本或移动目录后，先从托盘退出旧实例，再在 SteamVR 运行时手动启动一次新版本。

## Rime 配置与本地数据

请在小狼毫中修改配置，然后重启 vrime。启动时，vrime 会将 `%APPDATA%\Rime`（或小狼毫设置的 `RimeUserDir`）同步到独立目录再部署，避免两个程序争用用户词库。**两边的学习记录不会互相同步。**

数据保存在 `%LOCALAPPDATA%\vrime\`：

| 路径 | 内容 |
| --- | --- |
| `settings.json` | 语言、OSC 和 VR 键盘设置 |
| `Rime\user\` | 配置镜像、部署结果和 vrime 自己的用户词库 |
| `Rime\logs\` | Rime 日志 |

源目录与镜像目录不能互相嵌套，路径中不能包含符号链接或目录联接。同步时会跳过源目录中的链接。

同步时会跳过 `build/`、`sync/`、`*.userdb`、`installation.yaml`、`user.yaml` 和 `*.zip`。不小于 16 MiB 的文件会优先使用硬链接。请勿直接修改镜像：改动可能在下次启动时被覆盖，也可能通过硬链接影响原文件。

## 常见问题

| 问题 | 排查方法 |
| --- | --- |
| **显示浮窗** 不可用 | 启动 SteamVR，等待几秒，再查看桌面工具栏的连接状态。 |
| 没有中文候选词 | 确认小狼毫可用，切换到「中」，检查键盘下方的状态信息。 |
| VRChat 没有显示消息 | 确认 OSC 已开启、目标地址正确。**已发送** 仅表示已发出 UDP 数据包。 |
| 发送过快 | 消息会保留，等待发送间隔后再次点击发送。 |
| 字符显示为方框 | 在 Windows 可选功能中安装对应的补充字体。缺字不影响发送的文本。 |

## 从源码构建

安装 [.NET 10 SDK（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)，在仓库根目录用 PowerShell 执行：

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

运行 `./scripts/package.ps1` 可在 `bin/releases/` 生成包含运行时的 ZIP。GitHub Actions 会在分支推送和拉取请求时构建并检查压缩包。推送形如 `v0.1.0` 的版本标签会设置程序版本并自动发布 GitHub Release。

## 技术说明

vrime 通过 [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows)（MIT）使用 Direct2D 和 DirectWrite，将键盘直接绘制到 1280×640 的 Direct3D 11 纹理中并提交给 SteamVR。桌面键盘通过 DXGI 显示同一纹理，无需 Unity。左右手柄的光标使用独立的叠加层。

## 许可证

vrime 源代码采用 [Mozilla 公共许可证 2.0（MPL-2.0）](LICENSE)。官方 ZIP 包中的 `SOURCE.txt` 提供对应版本的源码链接。

第三方组件保留各自的许可证。Vortice 和 SharpGen 的许可声明见[第三方声明](THIRD-PARTY-NOTICES.txt)，.NET 运行时的许可证和声明位于 ZIP 包的 `dotnet/` 目录下。

- [OpenVR](https://github.com/ValveSoftware/openvr)：Valve Corporation，BSD 3-Clause，见 [许可证](OpenVR/LICENSE)。
- [librime](https://github.com/rime/librime)：BSD 3-Clause，从本机小狼毫加载，不随程序分发。

另见[项目结构](README.md#project-layout)和[开发路线图](ROADMAP.md)。
