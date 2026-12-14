# <img src="docs/images/logo.svg" width="288" alt="vrime">

[English](README.md) · [简体中文](README.zh-CN.md) · 繁體中文 · [下載正式版](https://github.com/totorowldox/vrime/releases) · [Windows 建置](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

在 VRChat 裡用自己熟悉的 [Rime](https://rime.im) 輸入方案打字。vrime 在 SteamVR 中顯示虛擬鍵盤和候選字，透過 OSC 將訊息傳送到 VRChat 聊天框。

vrime 使用[小狼毫](https://github.com/rime/weasel)隨附的 Rime 引擎。沒有頭戴式顯示器也可以在桌面視窗用滑鼠和實體鍵盤輸入。

![用雙拼輸入「你好世界」並選字](docs/images/demo.gif)

## 系統需求

- **桌面模式**：Windows 10 或 11（x64），已安裝小狼毫且能正常輸入中文。
- **VR 模式**：SteamVR 和支援 Direct3D 11 的顯示卡。
- **傳送訊息**：在 VRChat 中開啟 **Action Menu → Options → OSC → Enabled**。

## 安裝與啟動

從 [GitHub Releases](https://github.com/totorowldox/vrime/releases) 下載 `vrime-vX.Y.Z-win-x64.zip`，完整解壓縮到固定的資料夾，再執行 `vrime.exe`。壓縮檔內含 .NET 執行階段，不含小狼毫。請將 `SteamVR` 資料夾保留在執行檔旁，讓 SteamVR 能讀取應用程式資訊與控制器設定。

啟動後，按兩下 Windows 通知區域的 vrime 圖示即可開啟桌面鍵盤。按右鍵可選擇 **桌面鍵盤**、**設定** 或 **結束**。關閉或最小化視窗只會隱藏鍵盤。再次執行程式會開啟現有的視窗。

手動啟動 vrime 時，無論先開哪個程式都可以。SteamVR 關閉後，vrime 會在背景等待重新連線。若由 SteamVR 自動啟動，vrime 則會隨 SteamVR 一起結束。

## 切換介面語言

從通知區域或桌面工具列開啟 **設定 → 介面 → 語言**（英文介面為 **Settings → Interface → Language**）。預設為 **跟隨 Windows**，也可以直接選擇 **English**、**简体中文** 或 **繁體中文**。按 **套用** 即可切換，不必重新啟動。

這項設定只影響介面、鍵盤按鈕和狀態提示，不會轉換已輸入的文字或變更 Rime 輸入方案。要切換輸出的繁簡體，請使用 Rime 方案本身的設定。

## 傳送第一則訊息

1. 等待鍵盤下方顯示目前的 Rime 方案名稱。
2. 在桌面工具列按 **顯示浮動鍵盤**，或按兩下左手控制器的 **B**（Index）、**Y**（Touch）或**選單鍵**（Vive）。再按兩下即可隱藏。
3. 用任一控制器指向按鍵，扣下扳機輸入。候選列上方的藍字是尚未確認的輸入內容。點選候選字後，文字會插入上方的訊息欄。
4. 按 **傳送**。沒有正在組字時，也可以按 Enter 傳送。

在桌面測試時可略過第 2 步。實體鍵盤的輸入也會交給 Rime 處理，包括輕按 Shift 的快捷鍵。可在 SteamVR 中調整[控制器按鍵配置](SteamVR/actions.json)。預設情況下，扳機輸入也會傳給目前的 VR 應用程式。

若要阻止傳遞，在 vrime **設定 → SteamVR** 勾選「指向鍵盤時阻止扳機輸入傳給 VR 應用程式」並套用。另需在 **SteamVR 設定 → 開發人員** 啟用 **Enable global input from overlays (Experimental)**。此權限影響所有浮動視窗，vrime 僅讀取它。先指向鍵盤再扣下扳機；雙手獨立，移開或隱藏後保持到放開為止。SteamVR 儀表板優先。效果取決於遊戲按鍵配置，無法保證阻止其他浮動視窗接收輸入。

若舊版自訂配置無法輸入，請切換至預設配置，或在 **Keyboard trigger** 設定 **Press key** 和 **Trigger travel**。請勿在該組設定其他操作。

![雙拼輸入、候選列和訊息編輯區](docs/images/keyboard.png)

### 切換方案與選項

按空白鍵旁的 **Rime**，直接點選方案或選項。若選項已收合，先點選群組展開。可以翻頁，或按**取消**回到草稿。切換方案前請先完成組字。按鈕需要 Rime 的 `switcher/hotkeys` 包含 `F4`、`Control+grave` 或 `Control+Shift+grave`。桌面視窗取得焦點時也能使用已設定的快捷鍵（通常是 F4 或 Ctrl 加反引號鍵），按 Esc 關閉選單。

辨識出對應方案時，鍵盤會同時顯示原按鍵和大千式注音符號、聲調或倉頡／速成字根。未知方案和英文模式預設顯示拉丁字母。標示不會改變傳給 Rime 的按鍵。

### 鍵盤操作

| 按鍵 | 功能 |
| --- | --- |
| ⇧ | 對下一個字元或 Tab 使用 Shift，再按一次取消 |
| Caps | 鎖定大寫，搭配 Shift 暫時切換大小寫 |
| ← / → | 移動訊息游標；組字時由 Rime 處理 |
| Del | 刪除游標後的字元 |
| ⌫ | 刪除游標前的字元；按住 450 毫秒後連續刪除，每次刪除時控制器震動一次。放開或移出按鍵即停止 |
| 複製 / Ctrl+C | 複製整則訊息，不含尚未確認的輸入內容 |
| 貼上 / Ctrl+V | 在游標處插入文字，不會自動傳送；請先完成組字 |
| Tab | 將 Tab 交給 Rime，部分方案支援 Shift+Tab 反向切換 |
| 中 / 英 | 切換中文和 ASCII 模式 |
| ◀ ▶ | 切換候選頁 |
| 清除 | 清除組字內容和訊息 |
| 傳送 | 傳送訊息，限 144 個字元 |
| 隱藏 | 隱藏 VR 鍵盤 |

點選訊息欄即可移動游標。長訊息會隨游標捲動。實體鍵盤的 Home 和 End 可跳到開頭和結尾。移動游標前，請先確認或取消組字。

只有按下貼上時才會讀取剪貼簿。換行和定位字元會轉成空格。若貼上後超過長度限制，原訊息會保持不變。

## 設定

按 **套用** 儲存變更。**還原預設值** 會先重設表單，按 **取消** 即可放棄尚未套用的變更。

| 項目 | 預設值 | 說明 |
| --- | --- | --- |
| 介面 → 按鍵標示 | 自動（依 Rime 方案） | 可選僅拉丁字母、注音（大千式）或倉頡 / 速成。手動選擇適用於中文模式下的所有方案。 |
| 按鍵回饋 | 按鍵音：關閉，控制器震動：中 | 兩項可分別選擇關閉、低、中或高。VR、滑鼠和實體鍵盤輸入時透過 Windows 音訊輸出播放按鍵音，包括按住退格連續刪除。 |
| VRChat OSC | `127.0.0.1:9000`，提示音開啟，傳送間隔 1.5 秒 | 設定目標位址、UDP 連接埠、提示音和傳送間隔 |
| VR 鍵盤 | 寬 75 公分，前方 70 公分，低於視線 30 公分，傾角 30°，游標直徑 15 公釐 | 變更位置或尺寸時，會依頭戴式顯示器的位置重新擺放鍵盤 |
| SteamVR | 首次註冊時開啟自動啟動 | 連線至 SteamVR 後才能變更 |

OSC 預設傳送到本機。請只指定可信任的主機，因為該主機會收到輸入狀態（`/chatbox/typing`）和已傳送的訊息（`/chatbox/input`）。

首次連線時，vrime 會註冊[應用程式資訊清單](SteamVR/vrime.vrmanifest)。自動啟動偏好由 SteamVR 儲存，也可在 **SteamVR Settings → Startup / Shutdown → Choose Startup Overlay Apps** 中變更。移動程式後，請先結束舊版，再於 SteamVR 執行時手動啟動新位置的程式。

## Rime 設定與本機資料

請在小狼毫修改設定，再重新啟動 vrime。啟動時，vrime 會將 `%APPDATA%\Rime`（或自訂的 `RimeUserDir`）同步到獨立資料夾後再部署，以免兩個程式同時使用同一個使用者詞庫。**兩邊的學習記錄不會互相同步。**

資料儲存在 `%LOCALAPPDATA%\vrime\`：

| 路徑 | 內容 |
| --- | --- |
| `settings.json` | 語言、OSC 和 VR 鍵盤設定 |
| `Rime\user\` | 設定副本、部署結果和 vrime 的使用者詞庫 |
| `Rime\logs\` | Rime 記錄檔 |

來源與副本目錄不能互相巢狀，路徑中不能包含符號連結或目錄接合點。同步時會略過來源目錄中的連結。

同步時會略過 `build/`、`sync/`、`*.userdb`、`installation.yaml`、`user.yaml` 和 `*.zip`。大小達 16 MiB 的檔案會優先使用硬連結。請勿直接修改副本，否則變更可能在下次啟動時被覆寫，或透過硬連結影響原始檔案。

## 常見問題

| 問題 | 排查方式 |
| --- | --- |
| 無法按 **顯示浮動鍵盤** | 啟動 SteamVR，稍候幾秒，再查看桌面工具列的連線狀態。 |
| 沒有中文候選字 | 確認小狼毫可正常使用，切換到「中」，查看鍵盤下方的狀態。 |
| VRChat 沒有顯示訊息 | 確認已開啟 OSC 且目標位址正確。**已傳送** 只代表已送出 UDP 封包。 |
| 傳送太快 | 訊息會保留，等候傳送間隔後再按 **傳送**。 |
| 字元顯示為方框 | 在 Windows 選用功能中安裝對應的補充字型。缺字不影響傳送的文字。 |

## 從原始碼建置

安裝 [.NET 10 SDK（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)，在專案根目錄用 PowerShell 執行：

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

執行 `./scripts/package.ps1` 可在 `bin/releases/` 產生包含執行階段的 ZIP。GitHub Actions 會在推送分支和提出合併請求時建置並檢查套件。推送 `v0.1.0` 這類版本標籤會自動發佈 GitHub Release。

## 授權條款

vrime 原始碼採用 [Mozilla 公眾授權條款 2.0（MPL-2.0）](LICENSE)。官方 ZIP 的 `SOURCE.txt` 提供對應版本的原始碼連結。

Vortice 和 SharpGen 的授權資訊請見[第三方聲明](THIRD-PARTY-NOTICES.txt)。.NET 執行階段的授權條款和聲明位於 ZIP 的 `dotnet/` 資料夾。[OpenVR](https://github.com/ValveSoftware/openvr) 採用 [BSD 3-Clause](OpenVR/LICENSE)；[librime](https://github.com/rime/librime) 採用 BSD 3-Clause，由本機的小狼毫載入，不隨程式散布。

另見[專案結構](README.md#project-layout)和[開發計畫](ROADMAP.md)。
