# vrime roadmap

## Priority 1 — Prepare for release

### Background app

- [x] Keep one instance per Windows session. A second manual launch opens the existing desktop keyboard.
- [x] Start in the notification area. Offer Desktop keyboard, Settings, and Exit without requiring a persistent window.
- [x] Wait for SteamVR, attach when it starts, and return to waiting when it exits.
- [x] Verify the full lifecycle on a headset, including controller input after a SteamVR restart.

### Distribution and onboarding

- [x] Package a portable Windows x64 ZIP and automate GitHub Releases for version tags.
- [x] Add a branded application icon and version information.
- [x] Add screenshots and a short demonstration GIF to the README.
- [x] Write a Simplified Chinese README.

## Priority 2 — Improve typing in VR

- [x] Repeat Backspace while held, with an initial delay to prevent accidental deletions.
- [x] Edit committed messages in place, including cursor positioning.
- [ ] Select the active Rime schema from the keyboard.
- [ ] Make key sounds and controller haptics configurable.
- [x] Copy and paste text on explicit request.
- [ ] Add a panel for emoji and frequently used phrases.
- [ ] Let users grab and reposition the keyboard in VR.

## Priority 3 — Reliability and maintenance

- [ ] Automate tests for modifiers, OSC packet encoding, and settings persistence.
- [ ] Exercise recovery from SteamVR crashes, interrupted connections, and repeated restarts.
- [ ] Show actionable diagnostics when Rime deployment fails.
- [ ] Test desktop windows across mixed-DPI and multi-monitor setups.
- [x] Add Windows builds to GitHub Actions.
- [ ] Choose a project license and document third-party notices for distribution.
