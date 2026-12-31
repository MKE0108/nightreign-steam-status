# 黑夜君臨 Steam 狀態

在 Steam 好友名單顯示《艾爾登法環：黑夜君臨》的遠征日數與當日經過時間。支援 Windows 10／11、Steam 桌面用戶端。

- **[下載分鐘顯示預覽版（單一 EXE）](https://github.com/MKE0108/nightreign-steam-status/releases/download/v1.1.0-preview.3/NightreignSteamStatus.exe)**
- [下載最新穩定版](https://github.com/MKE0108/nightreign-steam-status/releases/latest/download/NightreignSteamStatus.exe)

## 三步開始

1. 保持 Steam 登入，雙擊 `NightreignSteamStatus.exe`，按「**首次設定／修復**」。從舊版升級也需要做一次。
2. 留著工具視窗，從 Steam 左上角選「**退出**」，等工具寫入時間顯示捷徑。接著重新開啟 Steam。工具會在登入原帳號後開始追蹤。
3. 照常開啟《黑夜君臨》。以後直接雙擊同一個 EXE，按「**開始追蹤**」。系統匣圖示可手動選擇日數、清除顯示或結束追蹤。

首次設定、修復或移除時，工具會等你正常退出 Steam，並在寫入前備份捷徑檔案。

## 好友名單顯示方式

- 例：`黑夜君臨・第一日・6 分鐘`、`黑夜君臨・最終日・3 分鐘`。
- 偵測到 `DAY I / II / III` 時，從當日 0 分鐘開始計時。滿 60 分鐘顯示「60+ 分鐘」。
- 自動辨識需要遊戲在前景，且日數標題可見。畫面被蓋住、重新連線跳過標題，或正在結果畫面時，也可以從系統匣手動選擇日數或清除顯示。
- 工具會用 Windows 內建 OCR 讀取一小塊本機畫面。若 Windows 沒有可用的 OCR 語言，請從語言設定安裝英文或繁體中文的文字辨識功能。
- 預覽版會把 183 個計時捷徑放進 Steam 的「檢視 → 隱藏的遊戲」。每分鐘切換時，工具先結束上一個輔助程序。好友是否收到遊戲啟動通知由他們的 Steam 設定決定。實際遠征中的好友名單更新和焦點行為仍待驗證。
- 移除或回到穩定版前，先在系統匣選「結束追蹤」，再用預覽版按「移除 Steam 設定」。

## English quick start

Download the single EXE on Windows 10 or 11. While signed in to Steam, open the app and select **首次設定／修復** (Set up / repair), including when upgrading. Keep the app open, exit Steam through its own menu, then reopen Steam when instructed. On future sessions, open the EXE and choose **開始追蹤** (Start tracking). The tray can select a day manually, clear the status or stop the tracker.

The timer resets when a new day banner is recognized. Steam uses a non-Steam shortcut title to display the day and elapsed whole minutes, up to a display of 60+. Automatic detection requires the game to be in the foreground. Live minute updates and foreground behavior are pending verification. Before rolling back, use **移除 Steam 設定** (Remove Steam setup) in the preview app to remove its shortcuts.

## 原始碼

開發者可用 Windows SDK 和 .NET Framework 4.x 編譯器執行 `build.ps1`。輸出為 `build/NightreignSteamStatus.exe`，腳本也會執行捷徑與 OCR 檢查。發行包不含開發環境或測試畫面。

日數標題測試參考 [Nightreign Overlay Helper](https://github.com/NeuraXmy/nightreign-overlay-helper)。
