# <img src="docs/images/logo.svg" width="288" alt="vrime">

English · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [Releases](https://github.com/totorowldox/vrime/releases) · [Windows builds](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

vrime is a SteamVR keyboard for typing Chinese in VRChat with your own [Rime](https://rime.im) configuration.

![Typing 你好世界 with Rime and selecting candidates](docs/images/demo.gif)

## Features

- **Rime in VR:** Switch schemas, change input options, and pick candidates without opening the desktop.
- **Adaptive key labels:** See Zhuyin symbols and tones or Cangjie/Quick roots alongside Latin letters.
- **Per-hand trigger blocking:** Type with one controller while the other stays free to interact with the game.
- **Direct chatbox input:** Edit and send messages over OSC without copying and pasting.

## Setup

On Windows 10 or 11 (x64), make sure you can type Chinese with [Weasel (小狼毫)](https://github.com/rime/weasel). The VR overlay also requires SteamVR and a Direct3D 11 GPU.

1. Download the [Windows x64 ZIP](https://github.com/totorowldox/vrime/releases/latest), extract it, and run `vrime.exe`. Keep the `SteamVR` folder next to it.
2. In VRChat, turn on **Action Menu → Options → OSC → Enabled**.
3. Start SteamVR. On the **left controller**, double-press **Y** (Touch), **B** (Index), or **Menu** (Vive) to show or hide the keyboard.
4. Point with either controller and pull the trigger to type. Select a candidate to add it to your message, then press **Send**.

For desktop use, double-click the vrime tray icon and type with your mouse or keyboard. No headset required. The toolbar’s **Show overlay** button also opens the keyboard in VR.

![The draft contains 你好. Rime suggests 世界 for the blue text “shi jie”.](docs/images/keyboard.png)

## Typing notes

- **Enter** sends when you’re not composing. VRChat’s limit is 144 characters.
- Confirm or cancel the blue text before you paste, move the caret, or switch schemas.
- Tap the message to place the caret. Hold **⌫** to delete repeatedly.
- Tap **Rime** beside Space to switch schemas or change input options. If the menu won’t open, check `switcher/hotkeys` for `F4`, `Control+grave`, or `Control+Shift+grave`.
- The keyboard can show Zhuyin symbols or Cangjie/Quick roots alongside Latin letters. Changing the labels doesn’t remap the keys.

### If typing also clicks in the game

1. In vrime’s **Settings → SteamVR**, check **Block trigger input to VR apps over the keyboard** and click **Apply**.
2. In **SteamVR Settings → Developer**, turn on **Enable global input from overlays (Experimental)**. This grants permission to all overlays.

Point at the keyboard before pulling the trigger. vrime blocks only that controller’s trigger until you release it. This depends on the game’s bindings and doesn’t block other overlays.

If a custom binding stops working after an update, restore [vrime’s default bindings](SteamVR/) in SteamVR.

## Settings

Open **Settings** from the tray or desktop toolbar. Key sounds and VRChat’s send notification are separate controls.

<img src="docs/images/settings.png" width="480" alt="vrime settings for key feedback, OSC, keyboard placement and SteamVR">

OSC sends your typing status and submitted messages to `127.0.0.1:9000` by default. Change the destination only to a host you trust.

On first connection, vrime turns on **Start vrime with SteamVR**. If SteamVR starts vrime, they exit together. If you start vrime yourself, it stays in the tray when SteamVR closes. To quit, right-click the tray icon and choose **Exit**.

## Rime configuration

Edit your configuration in Weasel, then restart vrime. It copies your configuration from `%APPDATA%\Rime` (or Weasel’s `RimeUserDir`) but keeps its own dictionary. **Learned words don’t sync.**

Don’t edit `%LOCALAPPDATA%\vrime\Rime\user\` directly. Large files may be hard-linked, so edits can change the originals.

## Build

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0), run these commands in PowerShell from the repository root:

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

Run `./scripts/package.ps1` to create a self-contained ZIP in `bin/releases/`. See the [roadmap](ROADMAP.md) for planned work.

## License

This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.

[License](LICENSE) · [Third-party notices](THIRD-PARTY-NOTICES.txt) · [OpenVR license](OpenVR/LICENSE)

Official ZIPs include a source link in `SOURCE.txt`. vrime loads [librime](https://github.com/rime/librime) from Weasel rather than bundling it.
