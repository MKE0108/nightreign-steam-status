# 黑夜君臨 Steam 狀態

在 Steam 好友名單顯示《艾爾登法環：黑夜君臨》的遠征階段。支援 Windows 10／11、Steam 桌面用戶端。

**[下載 Windows 版（單一 EXE）](https://github.com/MKE0108/nightreign-steam-status/releases/latest/download/NightreignSteamStatus.exe)**

## 三步開始

1. 保持 Steam 登入，雙擊 `NightreignSteamStatus.exe`，按「**首次設定／修復**」。
2. 留著工具視窗，從 Steam 左上角選「**退出**」，讓工具新增五個階段捷徑。接著重新開啟 Steam。工具會在登入原帳號後開始追蹤。
3. 照常開啟《黑夜君臨》。以後直接雙擊同一個 EXE，按「**開始追蹤**」。系統匣圖示可手動切換階段、清除顯示或結束追蹤。

只在首次設定、修復或移除時需要正常退出 Steam。工具會等待你操作，並在寫入前備份原本的捷徑檔案。

## 顯示方式

- 第一日、第二日、最終日由畫面上的 `DAY I / II / III` 辨識。
- 第一夜與第二夜由當日開始時間估算，會在好友名單標記「估」。
- Steam 會把階段顯示為正在執行的非 Steam 捷徑。工具在本機分析遊戲畫面中央的一小塊，不儲存或上傳畫面。
- 辨識需要遊戲在前景，且日數標題可見。若地圖蓋住標題、特殊比例改變介面位置，或重新連線跳過標題，可用系統匣手動切換。
- 工具會使用 Windows 內建的 OCR。Windows 若沒有可用的 OCR 語言，請透過 Windows 語言設定安裝英文或繁體中文的文字辨識功能。
- 移除時先在系統匣選「結束追蹤」，再從工具按「移除 Steam 設定」。只移除這個工具建立的捷徑。

## English quick start

Download the single EXE on Windows 10 or 11. While signed in to Steam, open the app and select **首次設定／修復** (Set up / repair). Keep it open, exit Steam through its own menu, then reopen Steam when instructed. On future sessions, open the EXE and choose **開始追蹤** (Start tracking). The tray menu supports manual phases, clearing the status and stopping the tracker.

Day banners are read locally using Windows OCR. Night timings are estimates. Steam displays the selected stage as a non-Steam shortcut. The game needs to be in the foreground for automatic recognition.

## 原始碼

開發者可用 Windows SDK 和 .NET Framework 4.x 編譯器執行 `build.ps1`。輸出為 `build/NightreignSteamStatus.exe`，腳本也會執行捷徑與 OCR 檢查。發行包不包含開發環境或測試畫面。

日數標題測試參考 [Nightreign Overlay Helper](https://github.com/NeuraXmy/nightreign-overlay-helper)。
