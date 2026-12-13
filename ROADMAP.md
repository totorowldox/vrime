# vrime roadmap

## Priority 1 — Make the keyboard match the active Rime schema

### Keyboard and controller input

- [ ] Let users switch Rime schemas without leaving VR.
- [ ] Show standard Zhuyin (大千式) symbols and tone marks or Cangjie (倉頡) and Quick (速成) roots for recognized schemas. Keep the keys sent to Rime unchanged.
- [ ] Offer dual labels or Latin-only keys. Show Latin keys in English mode and fall back to QWERTY for unknown schemas.
- [ ] Make key sounds and controller haptics configurable.
- [ ] Investigate how to keep trigger presses on the keyboard from also activating controls in the VR app underneath.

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
- [x] Add a Traditional Chinese interface and README.
- [x] Choose a project license and document third-party notices for distribution.

## Priority 2 — Improve typing in VR

### Rime controls and vocabulary

- [ ] Add Shuangpin hints for Xiaohe (小鹤), Natural Code (自然码), and Microsoft (微软) layouts.
- [ ] Let users customize key labels and assign a layout to any schema.
- [ ] Show the active schema’s own switches in VR, such as character variants and punctuation modes.
- [ ] Investigate opt-in vocabulary sync through Rime’s supported tools while keeping the desktop and VR databases separate.

### Editing and navigation

- [x] Repeat Backspace while held, with an initial delay to prevent accidental deletions.
- [x] Edit committed messages in place, including cursor positioning.
- [x] Copy and paste text on explicit request.
- [ ] Let users navigate candidates, change pages, and confirm a selection with controller buttons or a thumbstick.
- [ ] Let users grab and reposition the keyboard in VR.

## Priority 3 — Typing hints and VRChat conversations

- [ ] Highlight relevant keys as a syllable develops, such as Shuangpin finals or Zhuyin tones, without blocking other input.
- [ ] Explore optional Wubi (五笔) and Jyutping (粵拼) key hints.
- [ ] Offer a VR-only dictionary for names, world titles, and community slang.
- [ ] Add a panel for emoji, kaomoji, and frequently used phrases.
- [ ] Keep drafts when the keyboard is hidden and let users explicitly resend recent messages.
- [ ] Offer live chatbox preview for committed text only, off by default.
- [ ] Make composing, editing, and sending practical with one controller.

## Reliability and maintenance

- [ ] Automate tests for modifiers, OSC packet encoding, and settings persistence.
- [ ] Exercise recovery from SteamVR crashes, interrupted connections, and repeated restarts.
- [ ] Show actionable diagnostics when Rime deployment fails.
- [ ] Test desktop windows across mixed-DPI and multi-monitor setups.
- [x] Add Windows builds to GitHub Actions.
