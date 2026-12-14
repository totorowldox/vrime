# <img src="docs/images/logo.svg" width="288" alt="vrime">

[English](README.md) · [简体中文](README.zh-CN.md) · 繁體中文 · [下載正式版](https://github.com/totorowldox/vrime/releases) · [Windows 建置](https://github.com/totorowldox/vrime/actions/workflows/windows.yml)

vrime 是一款 SteamVR 鍵盤，讓你在 VRChat 裡用自己的 [Rime](https://rime.im) 輸入方案打中文。

![用雙拼輸入「你好世界」並選字](docs/images/demo.gif)

## 功能特色

- **在 VR 裡用 Rime**：切換方案、調整輸入選項、選字都不必回到桌面。
- **按鍵標示隨方案切換**：拉丁字母旁自動顯示注音符號和聲調，或倉頡、速成字根。
- **左右手獨立攔截扳機輸入**：一手打字，另一手仍能操作遊戲。
- **直接傳送到 VRChat 聊天框**：在鍵盤上編輯訊息，透過 OSC 傳送，不必複製貼上。

## 開始使用

請先確認[小狼毫](https://github.com/rime/weasel)能在 Windows 10 或 11（x64）上正常輸入中文。VR 模式另需 SteamVR 和支援 Direct3D 11 的顯示卡。

1. 下載 [Windows x64 壓縮檔](https://github.com/totorowldox/vrime/releases/latest)，完整解壓縮後執行 `vrime.exe`。保留同一目錄下的 `SteamVR` 資料夾。
2. 在 VRChat 中開啟 **Action Menu → Options → OSC → Enabled**。
3. 啟動 SteamVR。按兩下**左手控制器**的 **Y**（Touch）、**B**（Index）或**選單鍵**（Vive）即可顯示或隱藏鍵盤。
4. 用任一控制器指向按鍵，扣下扳機輸入。選好候選字後，按**傳送**。

沒有頭戴式顯示器也可以用。按兩下通知區域的 vrime 圖示，用滑鼠或實體鍵盤輸入。桌面工具列的「顯示浮動鍵盤」也能開啟 VR 鍵盤。

![訊息欄已輸入「你好」，藍色組字內容 shi jie 的第一個候選詞是「世界」](docs/images/keyboard.png)

## 輸入技巧

- VRChat 每則訊息最多 144 個字元。沒有正在組字時，按 Enter 也能傳送。
- 移動游標、貼上或切換方案前，先確認或取消藍色的組字內容。
- 點選訊息欄可移動游標，按住 **⌫** 可連續刪除。
- 按空白鍵旁的 **Rime** 切換方案或調整選項。若無法開啟選單，請檢查 `switcher/hotkeys` 是否包含 `F4`、`Control+grave` 或 `Control+Shift+grave`。
- 鍵盤可在拉丁字母旁顯示注音符號或倉頡、速成字根。變更標示不會改變傳給 Rime 的按鍵。

### 打字時誤觸遊戲裡的按鈕？

1. vrime **設定 → SteamVR**：勾選「指向鍵盤時阻止扳機輸入傳給 VR 應用程式」，再按**套用**。
2. **SteamVR 設定 → 開發人員**：啟用 **Enable global input from overlays (Experimental)**。這會授予所有浮動視窗全域輸入權限。

先指向鍵盤再扣下扳機。只有這支控制器的扳機輸入會被攔截，直到放開為止。效果取決於遊戲的按鍵配置，不影響其他浮動視窗。

若更新後自訂配置失效，可在 SteamVR 中還原 [vrime 的預設配置](SteamVR/)。

## 設定

從通知區域或桌面工具列開啟**設定**。按鍵音和 VRChat 的傳送提示音可分別設定。

<img src="docs/images/settings.png" width="480" alt="按鍵回饋、OSC、鍵盤位置和 SteamVR 設定">

首次連線時，vrime 會啟用「隨 SteamVR 啟動」。自動啟動時，vrime 隨 SteamVR 一起結束；手動啟動時，vrime 會留在通知區域等待重新連線。要關閉程式，請在通知區域的圖示上按右鍵，選擇「結束」。

OSC 預設將輸入狀態和已傳送的訊息送往本機 `127.0.0.1:9000`。如需更改目標，請只填入可信任的位址。

## Rime 設定

在小狼毫修改設定後，重新啟動 vrime。vrime 會從 `%APPDATA%\Rime`（或小狼毫指定的 `RimeUserDir`）複製設定，但使用獨立的使用者詞庫。**兩邊學到的詞彙不會同步。**

請勿直接修改 `%LOCALAPPDATA%\vrime\Rime\user\` 下的副本。大型檔案可能使用硬連結，修改副本會影響原始檔案。

## 從原始碼建置

安裝 [.NET 10 SDK（Windows x64）](https://dotnet.microsoft.com/download/dotnet/10.0)，在專案根目錄用 PowerShell 執行：

```powershell
dotnet build -c Release
dotnet run --project Tests/Vrime.Tests.csproj -c Release
.\bin\Release\net10.0-windows\vrime.exe
```

`./scripts/package.ps1` 會在 `bin/releases/` 產生內建執行階段的 ZIP。

## 授權條款

vrime 原始碼採用 [MPL-2.0](LICENSE)，官方 ZIP 中的 `SOURCE.txt` 附有對應原始碼連結。第三方授權請見[第三方聲明](THIRD-PARTY-NOTICES.txt)；ZIP 內 `dotnet/` 資料夾有 .NET 執行階段的授權。

- [OpenVR](https://github.com/ValveSoftware/openvr)：Valve，BSD 3-Clause，見[授權條款](OpenVR/LICENSE)
- [librime](https://github.com/rime/librime)：BSD 3-Clause，由本機的小狼毫載入，不隨程式散布

另見[開發計畫](ROADMAP.md)。
