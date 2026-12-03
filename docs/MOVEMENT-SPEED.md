# Movement Speed

Movement Speed 位於 Combat 分類，提供獨立開關、預設倍率與戰鬥中倍率。初次新增為關閉，兩種倍率都是 1.00，不會更改其他 Nexus 設定。

## 倍率及優先順序

- 1.00 保留遊戲原本的速度計算。
- 自動模式在戰鬥中選擇戰鬥倍率，其他時間選擇預設倍率。
- 巨集臨時指定的倍率優先於兩種設定。
- 臨時倍率在切換區域、登出、卸載插件，或執行 auto / off 時清除。
- 疾跑等遊戲原本的計算仍由原函式處理，再乘上選定倍率。坐騎及飛行的實際適用範圍須實機核對。

## 巨集指令

~~~text
/ctspeed 1
/ctspeed 1.10
/ctspeed auto
/ctspeed on
/ctspeed off
/ctspeed toggle
/ctspeed status
~~~

數字是臨時倍率，不覆蓋已儲存的預設及戰鬥倍率。數字指令及 auto 會開啟功能；1 代表臨時使用原本速度，0 或 reset 等同 auto。有效倍率為 0.01 至 10.00，使用小數點。

登出重登會繼續沿用已儲存的開關與兩種設定，臨時指令不儲存。

## 分類

| 分類 | 功能 |
|---|---|
| Combat | Combo Timer、Object Scale、Movement Speed |
| UI | EnemyListHP、EnemyListDebuffs、BigPlayerDebuffs、Distance |
| System | FPS Plugin、PingPlugin |
| Automation | 預留 |

分類只改變排列，原本七項 Modules 編號及各功能位置、顏色和大小設定保留。

## 衝突與掛鉤生命週期

DR 或 FDR 的 AutoSpeedMultiplier 啟用時，Nexus 關閉自己的移速功能。無法確認來源狀態時暫停套用；同時載入兩個共用相同 IPC 的來源也會暫停。來源狀態在插件變更及啟用前檢查，並以 500ms 間隔更新；這個輪詢有檢測延遲。

原生回呼只呼叫 Original 一次，再乘倍率，不掃描物件表、不讀設定檔、不呼叫 IPC、不產生顯示字串。開關及卸載由 framework 執行緒處理。倍率回到 1.00 時解除 Nexus 的掛鉤。

來源參考為使用者提供的 FDR 1.1.3.0 中 AutoSpeedMultiplier，DLL SHA256 為 0A4DBD1279A0438DF3B8F3F9B5F6EEF83E13D11284614B02BB63C49F8E602827。委派 float(nint)、乘算方法及定位字串皆由靜態分析核對；新程式自行管理設定、指令及掛鉤生命週期，不附帶來源 DLL 或認證程式。

自動檢查涵蓋兩種情境、指令解析、臨時值優先及清除、原生異常值、衝突狀態和掛鉤失敗復原。Dalamud API 15 編譯及既有 HUD 回歸檢查不等同遊戲內測試。
