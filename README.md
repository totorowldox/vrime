# <img src="docs/images/logo.svg" width="288" alt="vrime">

English · [简体中文](README.zh-CN.md) · [繁體中文](README.zh-TW.md) · [Releases](https://github.com/totorowldox/vrime/releases) · [Windows builds](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

Type Chinese in VRChat with your own [Rime](https://rime.im) setup. vrime puts a keyboard
in SteamVR, shows candidates as you type, and sends your message to the VRChat chatbox over OSC.

vrime uses the Rime engine installed with [Weasel (小狼毫)](https://github.com/rime/weasel).
You can also use the desktop window with a mouse and physical keyboard, without a headset.

![Typing 你好世界 with Rime and selecting candidates](docs/images/demo.gif)

## Requirements

- **Desktop:** Windows 10 or 11 (x64) and a working Weasel configuration.
- **VR overlay:** SteamVR and a Direct3D 11-capable GPU.
- **Chatbox:** VRChat with OSC enabled under **Action Menu → Options → OSC → Enabled**.

## Install and run

Download `vrime-vX.Y.Z-win-x64.zip` from [GitHub Releases](https://github.com/totorowldox/vrime/releases),
extract the entire archive to a permanent folder, and run `vrime.exe`. The portable ZIP includes
the .NET runtime, not Weasel. For unreleased builds, see [Build from source](#build-from-source).

vrime starts in the Windows notification area. Double-click its tray icon to open the
desktop keyboard, or right-click for **Desktop keyboard**, **Settings**, and **Exit**.
Closing or minimizing the window hides it. Launching vrime again opens the existing instance.

You can start SteamVR before or after vrime. When you start vrime yourself, it waits in the
background and reconnects when SteamVR restarts. When SteamVR starts vrime, vrime exits with
SteamVR so Steam can finish stopping it. The release bundles .NET and OpenVR into `vrime.exe`. Keep the
`SteamVR` folder beside it so SteamVR can read the manifests and controller bindings.

## Send your first message

1. Wait for your Rime schema name to appear below the keyboard.
2. Select **Show overlay** in the desktop toolbar, or double-press the left controller's
   **B** (Index), **Y** (Touch), or **Menu** (Vive) button. The same shortcut hides it.
3. Point with either controller and pull the trigger. The blue text above the candidates
   is still being composed. Select a candidate to add it to the message at the top.
4. Press **Send** to send the message. **Enter** also sends when Rime has no active composition.

For a desktop test, skip step 2 and click the keys or type in the focused window.
The physical keyboard also goes through Rime, including any configured Shift-tap shortcut.

![Keyboard with candidate buttons, editing controls and a Shuangpin composition](docs/images/keyboard.png)

### Switch schemas and options

Tap **Rime** beside Space to open Rime’s own menu. Point at a schema or option,
page with **Previous** and **Next**, or choose **Cancel** to return to your draft.
If options are grouped, select the group to expand it. Finish composing before
changing schemas. The button needs `F4`, `Control+grave` or `Control+Shift+grave`
in Rime’s `switcher/hotkeys`. In the focused desktop window, you can also use
your configured shortcuts (normally F4 or Ctrl + the backtick key) and Esc.

Standard Zhuyin symbols and tones or Cangjie/Quick roots appear alongside the
original keys on recognized schemas. Unknown schemas and English mode use
Latin keys. Labels never change the keystrokes sent to Rime.

### Keyboard controls

| Key | Action |
| --- | --- |
| ⇧ | Shift the next character or Tab; tap again to cancel |
| Caps | Toggle uppercase letters on the overlay keyboard; Shift reverses case |
| ← / → | Move the message caret by one character. During composition, Rime handles navigation. |
| Del | Delete the character after the caret. |
| ⌫ | Delete once, or hold for 450 ms to repeat. The controller vibrates for each deletion. Release or move off the key to stop. |
| Copy / Ctrl+C | Copy the committed message, excluding the current composition. |
| Paste / Ctrl+V | Insert clipboard text at the caret without sending. Finish composing first. |
| Tab | Send Tab to Rime (Shift + Tab for reverse navigation where supported) |
| 中 / 英 | Switch between Chinese and ASCII input |
| ◀ ▶ | Previous / next candidate page |
| Clear | Clear the composition and the message |
| Send | Send the message (VRChat limits it to 144 characters) |
| Hide | Hide the keyboard |

Change controller bindings in SteamVR. The [default bindings](SteamVR/actions.json) cover
Valve Index, Oculus Touch, and Vive controllers. By default, trigger presses also reach the VR app underneath.

To block them, turn on **Settings → SteamVR → Block trigger input to VR apps over the keyboard**
and select **Apply**. In **SteamVR Settings → Developer**, enable **Enable global input from overlays
(Experimental)**. This permission applies to all overlays; vrime only reads it. Without permission,
trigger presses still pass through. Point before pulling: each hand takes priority independently
and keeps it until release, even after pressing Hide. The SteamVR dashboard takes precedence.
Blocking depends on the game's input bindings and does not isolate other overlays.

If an older custom binding stops typing, select vrime's default binding or bind **Press key** and
**Trigger travel** in **Keyboard trigger**. Keep unrelated inputs out of this priority set.

Tap the message to place the caret. New text and selected candidates go there. Long messages
scroll to follow the caret. On a physical keyboard, Home and End jump to the start and end.
Finish or cancel the current Rime composition before moving the message caret.

Paste replaces line breaks and tabs with spaces. If the result would exceed the 144-character
limit, vrime leaves your message unchanged. Clipboard text is read only when you paste.

## Settings

Open **Settings** from the tray or desktop toolbar. **Apply** saves your changes. **Restore defaults**
lets you review the defaults before applying them. **Cancel** discards unapplied edits.

| Section | Defaults | What changes |
| --- | --- | --- |
| Interface → Language | Follow Windows | Choose English, 简体中文 or 繁體中文. Apply updates the interface and keyboard controls without changing Rime input or output. |
| Interface → Key labels | Automatic (Rime schema) | Override with Latin only, Zhuyin (Standard) or Cangjie / Quick. The override applies across schemas in Chinese mode. |
| Key feedback | Key sound: Off, controller vibration: Medium | Choose Off, Low, Medium or High independently. Clicks play on the Windows audio output for VR, mouse and physical keyboard input, including repeated Backspace. |
| VRChat OSC | `127.0.0.1:9000`, sound on, 1.5 s between sends | Destination, notification sound, and send interval |
| Keyboard in VR | 75 cm wide, 70 cm ahead, 30 cm below eye level, 30° tilt, 15 mm cursor | Applying changes repositions a visible keyboard relative to your headset |
| SteamVR | Autostart on first registration | Start vrime with SteamVR; available only when connected |

The default OSC destination is your own computer. Only change it to a host you trust:
vrime sends typing status to `/chatbox/typing` and submitted messages to `/chatbox/input`.

<img src="docs/images/settings.png" width="480" alt="Desktop settings for OSC, keyboard placement and SteamVR startup">

### Starting with SteamVR

On the first connected launch, vrime registers [its app manifest](SteamVR/vrime.vrmanifest)
and enables autostart. SteamVR stores that preference. You can change it in vrime or under
**SteamVR Settings → Startup / Shutdown → Choose Startup Overlay Apps**.

Each connection refreshes the registered path, including when using `dotnet run`. To switch
builds, exit the running instance from the tray and launch your preferred copy with SteamVR running.

## Rime configuration and local data

Edit your configuration in Weasel, then restart vrime. On startup, vrime mirrors
`%APPDATA%\Rime` (or Weasel's custom `RimeUserDir`) and deploys it to a separate directory.
This avoids conflicts with Weasel's open user dictionaries. **Learned words do not sync**
between the two apps.

Under `%LOCALAPPDATA%\vrime\`:

| Path | Contents |
| --- | --- |
| `settings.json` | Language, OSC and overlay preferences saved by vrime |
| `Rime\user\` | Mirrored configuration, build output, and vrime's own learned words |
| `Rime\logs\` | Rime diagnostics |

The mirror excludes `build/`, `sync/`, `*.userdb`, `installation.yaml`, `user.yaml`, and
`*.zip`. Use separate, non-nested directories without symlinks or junctions in either root
path. Linked entries inside the source are skipped. Files of 16 MiB or more are hard-linked
when possible. Don't edit the mirror: changes can affect the original through a hard link.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| **Show overlay** is disabled | Start SteamVR, allow a few seconds for connection, and check the desktop toolbar for errors. |
| No Chinese candidates | Check that Weasel works on the desktop, switch from **英** to **中**, and check the status below the keys. |
| The chatbox stays empty | Enable OSC in VRChat and check the destination. A **Sent** status means vrime sent a UDP packet, not that VRChat displayed it. |
| A message is throttled | Wait for the send interval and press **Send** again. The message stays in the editor. |
| Characters appear as boxes | Install the appropriate supplemental fonts in Windows Optional Features. Missing glyphs do not change the text sent. |

## Build from source

Install the [.NET 10 SDK for Windows x64](https://dotnet.microsoft.com/download/dotnet/10.0).
From the repository root in PowerShell:

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

Run `./scripts/package.ps1` to produce a self-contained ZIP in `bin/releases/`. The single-file
executable extracts its native libraries to the .NET bundle cache at launch.
GitHub Actions builds and checks this package on branch pushes and pull requests.
Pushing a release tag such as `v0.1.0` sets the executable version and publishes the ZIP
as a GitHub Release. Only push a version tag when you intend to publish.

## Implementation

- **Overlay.** Direct2D draws the keyboard into a 1280×640 Direct3D 11 texture on the headset
  adapter using [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows) (MIT). SteamVR
  receives that texture directly. The optional desktop window presents it through DXGI.
  Controller cursors are separate overlays, so moving them within a key needs no redraw.
- **Text.** DirectWrite handles font fallback, wrapping, caret placement and hit testing.

## Project layout

| Path | Contents |
| --- | --- |
| `Rime/` | librime P/Invoke bindings, engine wrapper, Weasel lookup, config mirror, keysyms |
| `Core/`, `Application/` | Message editing, input routing, chat session and settings coordination |
| `Keyboard/` | Key layout, pointer interaction and shared keyboard drawing |
| `Overlay/` | SteamVR connection, controller input and overlay presentation |
| `Output/` | VRChat chatbox policy and OSC transport |
| `Program.cs`, `Desktop/` | App lifetime, tray, desktop keyboard, settings dialog and physical input |
| `Settings.cs` | Preferences, validation and persistence |
| `Tests/` | Dependency-free behavior tests; no headset, Weasel or VRChat needed |
| `OpenVR/` | OpenVR v2.15.6 C# bindings and `openvr_api.dll` |
| `SteamVR/` | SteamVR action manifest, default bindings and app manifest |

See the [roadmap](ROADMAP.md) for planned work.

## License

This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.

See [LICENSE](LICENSE) for the full text. Each official ZIP includes `SOURCE.txt`
with a link to the corresponding source code.

## Third-party

See [third-party notices](THIRD-PARTY-NOTICES.txt) for Vortice and SharpGen.
The ZIP includes the .NET runtime licenses and notices under `dotnet/`.

- [OpenVR](https://github.com/ValveSoftware/openvr) © Valve Corporation, BSD 3-Clause
  (`OpenVR/LICENSE`)
- [librime](https://github.com/rime/librime), BSD 3-Clause, loaded from the user's Weasel
  installation and not redistributed
