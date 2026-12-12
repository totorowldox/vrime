# vrime

A SteamVR overlay keyboard that types Chinese with your own [Rime](https://rime.im) configuration
and sends the result to the VRChat chatbox over OSC.

It loads librime from an installed Weasel (小狼毫), so every schema, dictionary, Lua script and
custom phrase you use on the desktop works the same way in VR.

## Requirements

- Windows 10/11, x64, a Direct3D 11 capable GPU
- [Weasel](https://github.com/rime/weasel) installed, with a working Rime configuration
  (vrime reuses Weasel's `rime.dll`, which bundles the lua/octagram/predict plugins)
- SteamVR
- VRChat with OSC enabled, to send messages
- .NET 10 Desktop Runtime (x64), or the .NET 10 SDK to build

## Usage

1. Start SteamVR first. vrime only attaches to an already running SteamVR; otherwise it stays
   in desktop mode until restarted.
2. Run `vrime.exe`. It registers with SteamVR on the first connected launch (see
   [Starting with SteamVR](#starting-with-steamvr)).
3. Open or close the keyboard by double-pressing the left controller's B (Index), Y (Touch)
   or menu button (Vive), or with "Show overlay" in the desktop window.
4. Point with either controller and pull the trigger to press keys or pick candidates.
5. Press 发送 (or Enter with no composition) to post the message to the VRChat chatbox.

Enable OSC in VRChat (Action Menu → Options → OSC → Enabled). Messages go to `127.0.0.1:9000`.

| Key | Action |
| --- | --- |
| ⇧ | Shift the next character or Tab; tap again to cancel |
| Caps | Toggle uppercase letters on the overlay keyboard; Shift reverses case |
| Tab | Send Tab to Rime (Shift + Tab for reverse navigation where supported) |
| 中 / 英 | Toggle Rime's ascii mode |
| ◀ ▶ | Previous / next candidate page |
| 清空 | Clear the composition and the message |
| 发送 | Send the message (VRChat limits it to 144 characters) |
| 隐藏 | Hide the keyboard |

Bindings can be changed in SteamVR's controller binding settings. Defaults live in
`SteamVR/`.

### Desktop mode

The desktop window mirrors the keyboard. Click it with the mouse or type on the physical
keyboard, which goes through Rime too (tap Shift to toggle ascii mode, as in Weasel). This
works without a headset, which is handy for testing Rime and OSC.

### Starting with SteamVR

When vrime connects to SteamVR, it registers
`SteamVR/vrime.vrmanifest` (app key `vrime`). On the first
registration it also turns on autostart, so SteamVR launches vrime whenever SteamVR starts.
After that the choice is yours: toggle it under SteamVR Settings → Startup / Shutdown →
Choose Startup Overlay Apps. The registration is refreshed on every start, so moving the
build folder only needs one manual start. This also applies to `dotnet run`.

## How it works

- **Rime data.** On startup vrime mirrors your Weasel user directory (`%APPDATA%\Rime`, or the
  `RimeUserDir` set for Weasel) into its own user directory at
  `%USERPROFILE%\AppData\LocalLow\DefaultCompany\vrime\Rime\user`, then deploys it there.
  It cannot share Weasel's directory, because user dictionaries (`*.userdb`) are LevelDB
  databases locked by whichever process opens them first. `build/`, `sync/`, `*.userdb`,
  `installation.yaml`, `user.yaml` and `*.zip` are not mirrored. Files of 16 MB or more are
  hard-linked instead of copied. Logs go to `...\vrime\Rime\logs`.
- **Learned words** stay separate: words learned in vrime do not reach Weasel and vice versa.
- **Overlay.** WPF draws the keyboard into a 1280×640 bitmap on demand. The desktop window
  displays that bitmap directly. On the dispatcher thread, vrime copies changed frames into
  a Direct3D 11 texture on the headset adapter and submits it with `SetOverlayTexture`.
  Controller cursors are separate overlays, so moving them within a key needs no redraw.
- **Text.** WPF uses installed Windows fonts, starting with Segoe UI and Microsoft YaHei UI.
- **Output.** `/chatbox/input` with immediate send, plus `/chatbox/typing` while composing.
  Sends are throttled (1.5 s by default) because VRChat drops messages sent
  too quickly.

## Configuration

Open **Settings** in the desktop toolbar. **Apply** saves changes immediately;
**Cancel** discards edits. **Restore defaults** fills in the original values for review.

- **VRChat OSC:** destination host and UDP port, notification sound and minimum send interval.
  Only use a trusted destination: it receives your messages and typing status.
- **Keyboard in VR:** width, distance, drop, tilt and cursor diameter. Applying placement
  changes repositions a visible keyboard in front of the headset.
- **SteamVR:** change automatic startup while connected. SteamVR stores this preference.

Other settings are stored in `%USERPROFILE%\AppData\LocalLow\DefaultCompany\vrime\settings.json`.

## Building

Run `dotnet build -c Release` and start `bin/Release/net10.0-windows/vrime.exe`.
Keep the executable together with the rest of the output directory.

## Project layout

| Path | Contents |
| --- | --- |
| `Rime/` | librime P/Invoke bindings, engine wrapper, Weasel lookup, config mirror, keysyms |
| `Keyboard/` | Keyboard layout and the WPF bitmap view with pointer hit testing |
| `Overlay/` | OpenVR overlay, controller input, placement |
| `Output/` | VRChat OSC chatbox sender |
| `Program.cs` | Desktop mirror, mouse and physical keyboard input |
| `VrimeController.cs` | Message buffer tying Rime, the views and output together |
| `OpenVR/` | OpenVR v2.15.6 C# bindings and `openvr_api.dll` |
| `SteamVR/` | SteamVR action manifest, default bindings and app manifest |

## Known limitations

- Glyph coverage depends on installed fonts. If Chinese characters appear as boxes, install
  the corresponding supplemental fonts in Windows Optional Features. Missing glyphs do not affect sending.
- The trigger also reaches the VR app underneath; overlay apps cannot claim exclusive input.
- A built player also opens a desktop window, including when SteamVR starts it.

## Third-party

- [OpenVR](https://github.com/ValveSoftware/openvr) © Valve Corporation, BSD 3-Clause
  (`OpenVR/LICENSE`)
- [librime](https://github.com/rime/librime), BSD 3-Clause, loaded from the user's Weasel
  installation and not redistributed
