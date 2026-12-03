# Auto Refocus

位於 /ct 的 Automation 分類。新功能預設關閉，使用獨立設定，不改動原本七項 Modules 編號、HUD 外觀、Object Scale 或 Movement Speed 的設定。

在副本中記住你設定的焦點目標。它消失後，同一個物件再次出現時恢復焦點；不會選擇另一個新首領。會保留完整的 64 位元 GameObjectId，已取得的 Data ID 與物件種類也須符合。

手動取消焦點會清除記憶；手動更換焦點會改記新的對象。切換區域、登出、停用或讓出來源模組時清除記憶。停用及卸載不會取消目前仍存在的焦點目標。

DR / FDR 的 AutoRefocus 已啟用時，Nexus 關閉自己的對應功能；來源狀態無法確認時暫停。來源只使用 DailyRoutines.IsModuleEnabled 的公開 IPC 查詢，不修改 DR 設定。這項沒有額外參數需要匯入，切換使用時先關閉來源同名模組再勾選 Nexus。

原生掛鉤使用 API 15 隨附 FFXIVClientStructs 的 TargetSystem.Delegates.SetFocusTargetByObjectId 及其函式位址；原回呼只執行一次，再記錄純量 ID。所有物件讀取、恢復及掛鉤生命週期操作在 framework 執行緒進行。目標查詢及失敗重試以 250ms 為間隔，並抑制自己恢復操作造成的回呼，避免遊戲拒絕焦點時每幀重試。

行為比對來源：使用者提供的 FDR 1.1.3.0 拆解檔 AutoRefocus，以及 [DR 公開 AutoRefocus](https://github.com/Dalamud-DailyRoutines/DailyRoutines.ModulesPublic/blob/main/System/AutoRefocus.cs)。Nexus 自行管理設定、物件身分、手動控制、來源衝突及清理流程。

自動檢查涵蓋目標消失與重現、手動清除／切換、跨區和登出、物件 ID 重用、查詢節流、部分啟用失敗、清理失敗與重試。編譯及自動檢查不等同遊戲內驗證。
