# Nexus HUD

在 Dalamud 搜尋 **Nexus HUD**，用 `/ct` 開啟設定。整合版沿用原本的插件識別及更新網址。

八個功能各有獨立勾選開關及設定頁。

- 連段倒數。Viper PvE 持續追蹤 Honed Steel／Honed Reavers；其他職業使用遊戲通用連段時間，包含升級技能對應與等級同步判定。
- 敵人清單血量。
- 敵人清單中由自己施加的狀態及倒數。
- 目標、暫選目標、焦點及滑鼠目標的距離顯示，可建立多個項目。
- 放大自己施加在目前目標上的狀態圖示。
- DTR FPS 顯示與歷史統計。
- Ping 浮窗、歷史圖及 DTR 顯示。
- Object Scale：依目標名稱、Data ID、Object ID、模型或骨架 ID 縮放畫面模型，同步頭頂姓名／血條高度並可微調。

設定視窗右上角有摺疊／展開按鈕。摺疊後保留標題列，各項功能繼續運作。

## 1.5.2.0

- 修正設定視窗字型範圍遺漏全形標點及部分符號的問題, 補入全形字元、常用標點、箭頭與數學符號。常用標籤改用半形標點, 說明文字縮短, 保留繁體中文與英文功能名稱。
- Object Scale 改成規則表格, 每筆一行顯示啟用、備註、比對方式、比對值、縮放、特效及操作。可搜尋規則, 直接編輯倍率, 使用上下按鈕調整順序。
- 每列的「設定」開啟規則細節與姓名板高度微調。匯入與預覽另開視窗, 不再擠在規則清單上方。
- 刪除按鈕只在按住 Ctrl 時啟用, 且點擊時再次檢查 Ctrl, 避免誤刪。
- 模式清楚區分為「繪圖縮放 + 姓名板換算」與「舊 DR 相容 (重建模型)」: 前者依原生定位等比換算高度, 後者讓遊戲重算。沿用已選模式與所有規則, 未更動縮放處理、匯入資料格式或其他 HUD 功能。
- 編譯及既有檢查驗證程式與打包, 實際遊戲內字型與表格呈現仍需確認。

## 1.5.1.0

- Object Scale 首次載入時，只在目前沒有大小規則的情況下自動讀取 DR 新／舊縮放模組設定。保留備註、比對值、倍率、啟用及特效開關；不匯入半徑，功能開關維持原狀。
- 設定頁可重新讀取 DR 設定，或貼上 DR 的 Base64／JSON 匯出文字。先顯示預覽，再選擇合併或取代，並可復原本次工作階段的上一次手動匯入。已有規則時不自動覆寫。
- 新增可切換的「舊 DR 相容模式（重建模型）」，預設關閉，沿用物件縮放後請求原生重建的流程；姓名板交由遊戲重新計算，不疊加 Nexus 的高度修正。此模式保留原判定半徑，沒有半徑調整功能。
- 原有繪圖縮放及獨立姓名板高度模式保留，可在相同遊戲版本比較。切換、停用或卸載時會還原仍由本功能持有的縮放值；重建後重新取得繪圖物件，不把倍率重複乘上。
- DR 本身的縮放模組需完全停用後再啟用 Nexus Object Scale；DR 的「暫停」仍代表該模組開著。其他七個功能、既有設定及連段規則維持不變。
- 自動檢查涵蓋 DR 格式與編號轉換、停用規則、重複規則、匯入範圍、還原及舊流程縮放不累乘；目前遊戲內重建後的姓名板效果與 FPS 仍需實測。

## 1.5.0.0

- 新增獨立的 **Object Scale** 功能，預設關閉。用 `/ct` → **Object Scale** 勾選後，從目前目標新增縮放規則。
- 規則由上而下，第一個符合的規則生效。支援名稱、Data ID、Object ID、Model Chara ID、Model Skeleton ID；可編輯、排序、停用或刪除。
- 模型縮放預設 1，支援 0.05–5；頭頂姓名／血條預設跟隨模型比例，可獨立關閉或用世界座標 Y 微調。這不會移動 HUD 的目標血條或敵人清單。
- 可選擇同時縮放特效；模型縮放只寫入繪圖物件，保留遊戲物件 Scale、Height、HitboxRadius、模型資料和鏡頭偏移。
- 透過遊戲物件更新函式的已命名型別化介面，在原生更新完成後套用繪圖縮放，巢狀更新只套用一次。頭頂姓名板使用原生未縮放的相對高度，避免重複乘上比例。
- 每 250ms 探索規則對象，執行期間以物件索引、識別、繪圖指標及模型資料核對生命週期；不再存在或已重建的物件不寫入舊指標。
- 使用 DR 公開的 `DailyRoutines.IsModuleEnabled` 檢查新舊縮放模組；衝突時只關閉 Nexus HUD 的 Object Scale，不會停用其他 DR 模組。無法確認狀態時暫停啟用。
- 停用、切區、過場或卸載時會還原仍由本功能持有的繪圖縮放；不覆寫其他插件後來改過的值。物件變身／重建後重新辨識。
- 新功能沒有自動匯入 DR 的規則；既有 Nexus HUD 七個功能、連段判定、外觀、位置及匯入設定流程維持原樣。
- 雲端檢查涵蓋規則比對、優先順序、縮放不累乘、還原所有權、巢狀更新、血條高度與設定保存；遊戲內模型／姓名板呈現、轉場及 FPS 仍需實測。

## 1.4.7.1

- 圖示與倒數的右上角 X 改成至少 24px 的清楚按鈕：深色底、金色邊框、放大加粗的不透明白色叉號，指向時亮起。
- 倒數框較窄時也完整保留 X 的顯示與點擊範圍。
- 圖示／倒數外框、位置、大小、X／Y 微調與其他設定維持不變。

## 1.4.7.0

- 圖示和倒數在解鎖時都恢復右上角 **X** 鎖定按鈕，保留直接拖曳，不加回黑色標題列。
- 倒數解鎖時使用與圖示相同的淡金色圓角框及 6px 留白，依原生文字的實際尺寸包覆；鎖定後隱藏。框底不遮蓋原生倒數文字。
- `/ct` → **Combo Timer** 新增各自獨立的 **圖示位置 X／Y** 與 **倒數位置微調 X／Y**，可輸入數值或用加減按鈕微調。
- 數值和拖曳共用現有的位置設定：X 增加往右、Y 增加往下；倒數 0、0 是原本 Simple Tweaks 位置。
- 圖示外框樣式、圖示大小、倒數的原生字體／位置／時間及其他功能保持原設定。

## 1.4.6.0

- 圖示和倒數都改為直接拖曳內容區域，移除定位時的黑色標題列、X 按鈕及滑鼠提示。
- 圖示直接以現有共用外框作為拖曳範圍；外框顏色、留白、圓角與圖示大小維持原設定。
- 倒數僅在解鎖定位時顯示細邊框，直接按住數字區域拖曳；鎖定後恢復原本外觀。
- `/ct` → **Combo Timer** 分別解鎖或鎖定圖示／倒數位置，兩者仍各自獨立；重新載入插件會自動鎖定。
- 沿用現有位置、技能判定、倒數時間與其他設定。

## 1.4.5.0

- 連擊圖示加入共用外框：淡金色細邊、半透明深色背景，依目前實際顯示的一個或多個技能自動調整高度。
- `/ct` → **Combo Timer** → **顯示連擊圖示共用外框** 可開關，預設啟用；沒有技能且未解鎖定位時不顯示空框。
- 拖曳定位框包含外框留白；保留原有圖示座標、大小及間距，連段倒數的獨立位置、字體及時間不變。
- 沿用 1.4.4.0 的目前連段階段及實際加成判定，其他功能與原設定不變。

## 1.4.4.0

- Restored the requested **1.4.2-style current-stage display**. Icons show what can be used now according to the current combo stage and actual enhancement/proc state; they do not forecast an additional stage after the current action.
- Multiple currently valid choices remain visible. VPR uses the current stage and existing Honed/venom; DNC uses actual proc statuses. No speculative future proc, charge consumption or mana state is used.
- Removed the after-current forecast implementation/tests and restored the 1.4.2 tracker/status snapshot. The newer fix that requires Viper's venom to match its actual flank/hind branch is retained.
- Settings checkbox is **顯示下一段連擊圖示** under `/ct` → **Combo Timer**.
- Countdown timing/font, original Simple Tweaks default, saved icon/countdown frame coordinates, conflict handling and other modules/settings remain unchanged. The numeric version is higher so Dalamud can update an installed 1.4.3.0 normally.
- See [current-stage behavior and validation](docs/COMBO-ICON-AUDIT.md). Automated tests are not live game verification.

## 1.4.3.0 (forecast withdrawn in 1.4.4.0)

- Corrected the preview horizon for every supported job: LAST action → CURRENT usable action(s) → the stage AFTER CURRENT. The icon is no longer merely a duplicate of today's hotbar state.
- VPR: while stage 2 is still on the hotbar, an existing matching venom predicts its enhanced stage-3 finisher. With no matching venom and unresolved stage-2 branches, keep the current two choices. Idle without a valid enhancement produces no invented preview.
- All 13 jobs/base classes use the same bounded forecast/fallback rule. Known basic transitions, shared next stages, learned restarts, proc/stack consumption, dance steps, GNB/Reaper gauges and RDM mana/free-enchantment costs are checked.
- Future candidates do not have to be highlighted today. The forecast does not call a live replacement plugin with hypothetical memory. Unrelated highlighted burst actions stay excluded.
- Random future Dancer procs, unknown stack/resource data, and branches with different future outcomes retain current choices rather than guessing.
- Settings label: **顯示下一階連擊預覽** under `/ct` → **Combo Timer**. Existing setting switches, countdown logic/font, independent frame coordinates, conflict handling and the other six modules are preserved.
- See [all-job forecast scope and tests](docs/COMBO-ICON-AUDIT.md). Automated checks do not replace in-game verification.

## 1.4.2.0 (current-stage behavior restored in 1.4.4.0)

- Corrected next-combo semantics: show the immediate continuation of the current chain, rather than scanning all highlighted spells/weaponskills. Unrelated ready burst skills cannot displace the basic combo.
- Audited normal single-target/AoE branches, trait upgrades and level sync for all 13 supported jobs and their related base classes.
- DNC uses actual Symmetry/Flow state before the ordinary combo continuation; future random procs are not guessed. Dance steps follow the current gauge step.
- VPR uses the current basic-combo stage, Honed state and venom to select the next step. Honed does not incorrectly select a starter while a later combo stage is active.
- Started follow-up chains use matching preceding GCD and current ready status/gauge. GCD history only reads the shared recast group; queued commands are not considered executed actions.
- Countdown timing, font, saved positions, independent placement frames, conflict protection and the other six modules are unchanged.
- See [per-job scope and validation](docs/COMBO-ICON-AUDIT.md). Automated chain/state tests and package validation are provided; live game behavior and FPS have not been measured.

## 1.4.1.0 (superseded icon selection)

- All supported jobs use the game's actual UI-highlight check. A potential combo branch is no longer shown solely because its link exists in a table.
- DNC's live green single-target/AoE procs take priority over the blue basic continuation. VPR's existing basic-combo hints require the actual lit state and honor Honed Steel/Reavers; one lit choice produces one icon.
- Highlighted spell/weaponskill continuations are allowed after the ordinary combo timer has ended. The countdown retains its own existing timing/visibility logic.
- Icons and the two placement frames use independent HUD-root coordinates. The icon renderer no longer depends on the countdown node's position, and only one frame can own a drag while both are unlocked.
- Existing saved positions, countdown font, icon toggle, other six modules and original timer rules are retained.
- See [the full per-job audit and validation boundary](docs/COMBO-ICON-AUDIT.md). Build/state-simulation checks do not substitute for live game rendering and drag verification.

## 1.4.0.0

- `/ct` → **Combo Timer** now has separate unlock/lock buttons for **Combo Icons** and **Combo Countdown**. Drag each frame's title bar and press its X to lock it. The settings window can be closed while positioning.
- Positions save automatically after dragging. Editing is session-only: reloads start locked, and locked frames have no input-capturing window.
- Icon placement migrates from the current custom position. The countdown defaults back to the original imported Simple Tweaks position. Each frame has its own reset control.
- Icon visibility, icon size and icon dragging cannot move the countdown. Countdown dragging cannot move the icons. The original font, font size, edge and native text-box alignment are used in both visibility modes.
- When unlocked without an active combo, icons use numbered placement placeholders and the countdown uses an explicit positioning preview. Normal expiration and visibility rules resume when locked.
- Source-plugin conflicts, disabling the combo module and logout stop editing. HUD rebuilds and scale changes rebase the editor frame without writing fake mouse movement into the saved position.
- Other modules and existing combo selection/countdown rules remain unchanged. Live dragging/rendering and FPS require in-game verification.

## 1.3.0.1

- Plugin installer name and settings window title are now **Nexus HUD**. The **Combo Timer** module name and `/ct` command remain.
- Existing configuration, window placement, module switches and update identity are retained. Installing the update requires no settings migration or reinstallation.
- Next-combo icons retain their independent **顯示下一段連擊圖示** checkbox under `/ct` → **Combo Timer**. Turning it off restores the legacy countdown layout.

## 1.3.0.0

- Next-step skill icons are shown in a vertical column. A single choice sits immediately above the countdown; two choices occupy two rows; three Samurai branches extend upward. The countdown stays at the same position.
- The original native-font countdown moves below the icon column, to the left of its former position. Existing font, color, decimal and warning/progress settings are retained.
- The new layout is enabled on update. Use `/ct` → **Combo Timer** to adjust the column offset, icon size, icon gap or countdown gap. Turning off **顯示下一段連擊圖示** restores the previous countdown layout.
- Native timed combos are supported for PLD, WAR, DRK, GNB, DRG, NIN, SAM, RPR, MCH, DNC, RDM and BST, plus VPR's basic single-target/area combos. Related base classes follow their game job-category assignments. This is a combo continuation display, not a full rotation solver.
- VPR's countdown continues tracking Honed Steel / Honed Reavers, including above 60 seconds. Its skill choices track the current basic combo step separately and do not shorten that status timer.
- Action metadata is cached at load. Per-frame selection reads the existing native combo state, uses small fixed arrays and resolves only candidate upgrade families. Rotation-plugin adjustments cannot replace a combo option with an unrelated action.
- Current Global game-data checks cover transformed actions marked non-hotbar, both branches, all three Samurai choices, upgraded actions, level sync, job filtering, invalid replacements and fixed countdown placement. In-game icon placement and FPS require live verification.
- Other six integrated modules, original countdown rules, conflict handling and settings import sources are unchanged.

## 1.2.0.2

- Use ImGui's native collapsed state instead of shrinking an expanded window, so rounded-window minimum-height rules cannot leave a black content strip beneath the titlebar.
- The native collapse button is placed on the right beside the native close button. This window's button-placement style is immediately restored afterward, so other plugin windows are unaffected.
- Native titlebar double-click folding, saved expanded dimensions and existing settings are preserved.

## 1.2.0.1

- Enemy-list HP binds native rendering components to logical row entity IDs rather than assuming both orders match. Actual HP uses the general entity-ID object index and retains the 100 ms sampling interval.
- Percentage decimals now require a real current/maximum HP ratio. When a corresponding object is unavailable, the native integer bar is shown without a misleading decimal suffix; settings explain the fallback.
- The right titlebar arrow is `▶` when folded and `▼` when expanded. Folding keeps only a full-width titlebar, hides the content and scrollbar, and expanding restores the saved window size.
- An expand click no longer overwrites the expanded dimensions with the folded height. Previously corrupted tiny window heights recover automatically, while existing module positions, fonts, colors and switches are retained.
- Automated checks cover reversed native row order, a single enemy in the last render node, unavailable HP and repeated collapse/expand cycles. Live game rendering still requires in-game verification.

## 1.2.0.0

- A1: Distance uses a single color mode. Existing combined flags migrate to the previously effective mode, preserving current appearance.
- A2: Ping distinguishes waiting, success, timeout and failure. Initial waiting uses a neutral color; each backend has a two-second deadline and at most one pending call, so an unresponsive OS call cannot create a retry backlog.
- A3: Original settings can be previewed and imported per module. A preview is immutable, preserves module switches and newer options, and only selected modules can be restored using the session's last-import undo.
- A4: Personal status scaling keeps the original count-and-leading-icons rule. Live nodes and HUD generations are checked, original positions/scales are restored, and unchanged geometry is not repeatedly written.
- A5: Individual display failures are isolated and retried with a cooldown. Status layouts/icons, distance text, ping text and graph arrays are cached where their inputs have not changed. FPS stays in the same DTR entry with its existing one-second sampling.
- C1: Optional countdown warning colors and a progress bar. Both default OFF. Existing standard combo logic, Viper status IDs and native presentation remain unchanged.
- C2: Actual enemy HP ratios, selectable 0/1/2 decimal percentage precision, HP number modes and optional low-HP color. Existing position, font scaling, padding and colors remain intact. Precision defaults to 0 and low-HP color defaults OFF. If actual HP is unavailable, percentage falls back to the native bar and HP number modes show unavailable values.
- No new HUD editor, extra debuff slots/filtering, distance item management, FPS graph or configurable ping frequency was added in this release.

Use `/ct` → **Combo Timer** for the new warning/progress controls, or **EnemyListHP** for percentage precision.
The import dialog previews differences before applying them; undo affects only the imported modules and is kept for the current plugin session.

In-game native HUD placement, merge/split target-status layouts, disabling/reloading, cutscenes and FPS still require live verification. CI checks correctness and packaging; it does not measure game FPS.

## 1.1.0.3

- Automatically uncheck and save any integrated module whose original plugin is loaded. A blocked module cannot be switched on from settings.
- SimpleTweaks is checked specifically for its Combo Timer feature; its other tweaks do not disable the integrated timer.
- Plugin load/unload events trigger a refresh on the next framework update. A one-second fallback check also detects changes to SimpleTweaks' settings, re-reading its file only when changed.
- After resolving a conflict, manually enable the desired integrated module. Existing positions, sizes and colors are preserved.

## 1.1.0.2

- Open settings with `/ct`.
- Added an original cyan-and-gold countdown/combo icon for the plugin installer.
- Restored PingPlugin's original Noto Sans CJK Medium font handling, language glyphs and global UI scaling. A configured size of 17 now follows Dalamud's scale instead of being forced to 17 screen pixels. Existing positions, colors and configured font size are preserved.

## 1.1.0.1

- Settings navigation uses the original English feature/plugin names.
- EnemyListDebuffs no longer writes its width-measurement sample into a displayed timer. Empty groups stay hidden, and countdown font spacing matches the original plugin.
- PingPlugin falls back to the current data center's lobby address when the Windows TCP table cannot identify the game server, as in the original PingPlugin. Settings identify fallback measurements because a proxy can make their latency differ from the actual game connection.
- A failed ping method no longer discards a successful result from the other method. An average with no samples displays `-- ms`.

## Existing settings

第一次從舊版 Combo Timer 升級時，自動讀取 EnmityHp、EnemyListDebuffs、Distance、BigPlayerDebuffs、FPSPlugin、PingPlugin 的設定，保留原有 Combo Timer 外觀。位置、大小、顏色、對齊、圖示尺寸及顯示條件會轉入整合版。Ping 浮窗實際拖曳後的位置會一併從 Dalamud 的介面位置檔讀取。

匯入完成後，設定保存在整合版的設定檔。左下角的「匯入原設定」可重新讀取。

當 EnmityHp、EnemyListDebuffs、Distance、BigPlayerDebuffs、FPSPlugin 或 PingPlugin 仍載入時，整合版會自動取消對應功能的勾選並儲存，設定頁也會顯示原因。SimpleTweaks 只在其 Combo Timer 功能啟用時影響整合版連段倒數，其他 tweaks 可繼續使用。若無法確認 SimpleTweaks 的開關，連段倒數會先停用，避免同時寫入原生介面。

衝突期間無法重新勾選。停用原插件或 SimpleTweaks 的 Combo Timer 後，請手動開啟要使用的整合功能。位置、大小及顏色設定仍會保留。

首次匯入時，找到原設定檔的功能會依原本開關啟用。其餘功能可在整合設定中勾選。

## Verification

The regression runner covers the existing combo rules, Viper refresh durations, legacy JSON metadata, Distance backing-field/collection formats, position and color round trips, saved Ping window positions, ping aggregation, independent backend failures, cancellation, server-port filtering, data-center fallback, loaded-plugin conflicts and SimpleTweaks Combo Timer state changes. The plugin builds against Dalamud API 15.

The current user's six source settings were checked locally against the imported models. In-game native HUD placement, resize behavior and network measurements require live game verification.

## Source and license

The original combo timer HUD and non-Viper logic are adapted from [Caraxi/SimpleTweaksPlugin](https://github.com/Caraxi/SimpleTweaksPlugin/blob/d6a27f1acf7eb0da4a89459fe23960a9ded769fb/Tweaks/UiAdjustment/ComboTimer.cs), with credit to Caraxi and the Simple Tweaks contributors.

Enemy status layout and Distance-compatible anchoring follow their MIT-licensed upstreams. Server detection and ping aggregation are adapted from PingPlugin. Required notices are included in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

The combined plugin is distributed under the [GNU Affero General Public License v3.0](LICENSE). Corresponding source is available in this repository.
