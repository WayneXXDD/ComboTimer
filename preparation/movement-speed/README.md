# 常駐移速移植準備

這份準備採用使用者提供的 FDR 作為移植基準。需求是 Nexus HUD 內一個獨立開關與單一常駐倍率，設定儲存後，下次載入插件繼續套用。一般區域、副本、戰鬥及附近玩家不再分別設定。

目前準備程式位於 preparation 目錄，未接入正式插件，也未變更版本、發布套件或更新插件庫。根目錄 README 維持原本內容。

## 已確認的計算

來源為 DailyRoutines.Modules.dll 中的 DailyRoutines.Modules.AutoSpeedMultiplier。從方法本體確認：

~~~csharp
float result = original(nativeArgument) * selectedMultiplier;
lastSpeedMultiplier = result;
return result;
~~~

本次將 selectedMultiplier 簡化為單一儲存值。例如 1.00 是原計算值，1.10 是原計算值乘 1.10。iching 的原碼使用 original + value，不能直接沿用其設定數字。

FDR 原有選擇順序為暫時指令、指定區域、副本或一般設定；各設定內再依戰鬥、附近玩家、一般值決定倍率。這層分類不納入目前需求。

## 接入 Nexus 的位置

- Configuration 新增獨立 MovementSpeed 設定物件，含 Enabled 與 Multiplier。原本 Modules 的七個索引及 ObjectScale 設定保留。
- 首次新增設定為關閉及 1.00。使用者調整後依 Nexus 現有儲存流程保存；舊設定缺少此欄位時套用新增欄位的預設值。
- 設定介面增加英文功能名稱 Movement Speed，控制項使用繁體中文，包含啟用、移速倍率、回到 1.00、目前狀態。
- 使用現有 IGameInteropProvider 建立單一倍率掛鉤。原生回呼先呼叫 Original 一次，再交給純計算方法處理。
- 在 framework 執行緒建立、啟停、卸載掛鉤。倍率變更只發布新數值，回呼內不掃描物件表、不建立集合、不產生顯示字串。
- 尚未取得角色時先等待，取得角色後依同一設定繼續套用。這不改變儲存的開關。
- 停用、登出、倍率回到 1.00、衝突及卸載時先停止套用，再移除掛鉤。
- 掛鉤初始化失敗會保持遊戲原計算，記錄狀態並等待明確的重新開啟，避免每幀重試。
- 現階段只改倍率；加速度屬另一個功能，不是實現這項需求的依賴。

準備程式對設定數值採 0.01 至 10.00 範圍，非有限值、零與負值回到 1.00。這是 Nexus 準備方案的輸入規則。原生回傳的零、負值、非有限值與乘算溢位會保留原值。

## 原生接入前要完成的核對

FDR 已按使用者確認視為與當前國際服吻合。接入時仍要確定拆出後的函式與依賴對應正確：

1. FDR 的 SpeedMultiplierCalculateSig 已從字串資源取出，定位字串與 iching 相同，已準備獨立原生轉接程式。實機接入時仍須確認掃描結果指向預期函式。
2. 確認 float(nint) 的參數代表哪個移動資料結構及原函式的呼叫範圍。不要在未核對結構時直接把參數與 LocalPlayer.Address 比較。
3. 核對 FDR 的 IPC 提供者名稱及 AutoSpeedMultiplier 啟用狀態查詢。偵測到重疊模組時顯示原因，避免同時掛鉤造成倍率相乘。未知狀態不能當成已確認關閉。
4. 以 Dalamud API 15 編譯原生接入程式，然後在遊戲內驗證啟用、關閉、跨區、登出重登與插件卸載。
5. 確認其他 Nexus 功能的設定快照及既有回歸檢查仍正常，再準備正式版本。

準備測試執行自行撰寫的純計算與掛鉤生命週期模型；另外編譯獨立原生轉接程式以核對 Dalamud API 15 型別。沒有載入或執行 FDR DLL，也未在遊戲中建立掛鉤。這些檢查不能代替遊戲內驗證。

## 準備檢查

~~~text
dotnet run --project preparation/movement-speed/MovementSpeedChecks.csproj -c Release
~~~

檢查涵蓋倍率運算、原生零值及異常值、設定序列化、重複更新、角色未就緒、衝突、開關、倍率回到 1.00、卸載、初始化失敗、清理失敗與明確重試。

## 來源核對索引

- 研究日期：2026-12-03，Asia/Taipei。
- 提供套件的 manifest 版本：1.1.3.0，DalamudApiLevel 15。
- DailyRoutines.Modules.dll SHA256：0A4DBD1279A0438DF3B8F3F9B5F6EEF83E13D11284614B02BB63C49F8E602827。
- AutoSpeedMultiplier 原生回呼：方法 token 0x06000308，名稱 lO34yyEnTQ，RVA 0x150AC，方法本體長度 41。
- 回呼 IL_001F 為 mul，輸入依序來自 Original 與方法 0x06000309。
- SpeedMultiplierCalculateSig 的靜態初始化以 0x0400058B 的常數組合取得字串表位移 17190；其內容與 iching 完全相同。
- 已準備原生轉接程式於 preparation/movement-speed-native，正式 src 尚未引用。
- 0x06000309 選擇倍率；0x06000314 選擇戰鬥、附近玩家與一般值。
- 0x0600030A 設定或清除暫時倍率；切換區域會清除暫時值。
- 0x0600030C 回傳快取的最終乘算結果，不能未經核對便當成儲存的設定倍率。
- 本倉庫不附帶 FDR 二進位檔、認證邏輯或其他模組。

官方背景說明：[移速 IPC](https://github.com/Dalamud-DailyRoutines/DailyRoutines.Info/blob/master/articles/Development/DailyRoutines.Modules.IPC.md)、[官方名稱及設定變更](https://github.com/Dalamud-DailyRoutines/DailyRoutines.Info/blob/master/articles/Changelog/v1.7.4.0.md)。

## 已取出的掛鉤資料

~~~text
40 57 48 83 EC ?? 48 8B F9 48 8B 49 ?? 48 8B 01 FF 90 ?? ?? ?? ?? 48 85 C0 75
~~~

原生委派為 float(nint)。取出方式為讀取 PE 資源及 IL，對字串表所需的常數運算進行解析；未透過反射載入來源程序集或呼叫來源方法。來源 DLL 只在本機唯讀分析，未上傳至倉庫。

原生轉接程式維持「Original 一次，再乘倍率」的結構。它只有在後續正式接入、開關啟用且生命週期模型允許時才會被建立。當前分支只編譯該程式，不會在遊戲中執行。

同一定位字串只證明兩份程式使用相同的掃描描述；移速演算仍以 FDR 已確認的乘算為準。
