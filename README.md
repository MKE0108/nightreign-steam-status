# 黑夜君臨 Steam 狀態

在 Steam 好友名單顯示《艾爾登法環：黑夜君臨》本局已經打了幾分鐘。支援 Windows 10／11 與 Steam 桌面用戶端。

**[下載 Windows 免安裝版](https://github.com/MKE0108/nightreign-steam-status/releases/latest/download/NightreignSteamStatus.exe)**

## 三步開始

1. 保持 Steam 登入，雙擊 `NightreignSteamStatus.exe`，按「**首次設定／修復**」。從舊版升級時，先在系統匣結束舊版追蹤。
2. 保留工具視窗，從 Steam 左上角選「**退出**」。等工具寫入設定，再重新開啟 Steam；程式會在原帳號上開始追蹤。
3. 照常開啟《黑夜君臨》。之後直接雙擊同一個 EXE，按「**開始追蹤**」。系統匣可手動從 0 分鐘開始、清除狀態或結束追蹤。

首次設定或修復會等你正常退出 Steam，並在寫入前備份設定檔。

## 計時方式

- 遊戲在前景時，工具用 Windows 內建 OCR 辨識畫面上的 `DAY I`，顯示「黑夜君臨・遊戲內（0 分鐘）」。只有新一局的 `DAY I` 會重新計時。
- 計時到 60 分鐘會清除狀態。辨識到結果畫面或返回標題畫面、關閉遊戲，或手動清除時，也會停止顯示。
- 工具每分鐘切換一個非 Steam 捷徑。60 個捷徑放在 Steam 的「檢視 → 隱藏的遊戲」。首次設定會替換這個工具舊版的日數捷徑。
- 若畫面蓋住開始標題，或 Windows 缺少可用的 OCR 語言，可以從系統匣手動開始。可在 Windows 語言設定安裝英文或繁體中文的文字辨識功能。
- 好友是否收到遊戲啟動通知由他們的 Steam 設定決定。

## 一鍵移除

在工具視窗按「**一鍵移除**」。工具會停止背景追蹤，備份 Steam 設定，再移除自己新增的捷徑和對應的隱藏清單項目。Steam 開著時，工具會在遊戲結束後正常退出並重新開啟 Steam；帳號登入資料不會被清除。

## English quick start

Download the portable EXE. While signed in to Steam, select **首次設定／修復** (Set up / repair). Keep the tool open, exit Steam from its menu, and reopen it once setup finishes. On later sessions, select **開始追蹤** (Start tracking). If upgrading, stop the previous tracker from the tray before running setup.

The tracker starts a new expedition timer when it recognizes `DAY I`. Another distinct `DAY I` restarts it. The status clears at 60 minutes or when the game closes. The tray also supports manual start and reset. The tracker uses hidden non-Steam shortcuts for display.

## 原始碼

開發者可用 Windows SDK 和 .NET Framework 4.x 編譯器執行 `build.ps1`。輸出為 `build/NightreignSteamStatus.exe`，腳本也會執行捷徑與 OCR 檢查。發行包不含開發環境或測試畫面。

日數標題測試參考 [Nightreign Overlay Helper](https://github.com/NeuraXmy/nightreign-overlay-helper)。
