# Nexus HUD after-current combo forecast — 1.4.3.0

## Correct display horizon

The user's three Viper screenshots establish the required horizon: predict what comes AFTER the skill currently available on the hotbar. Version 1.4.2.0 identified the current usable stage correctly in many cases, but displayed that same stage. That is a useful current-action indicator, not the requested forecast.

The runtime now follows LAST → CURRENT → AFTER CURRENT:

1. Establish finite currently usable chain actions using native combo, actual proc/status/gauge, job and level.
2. Forecast one stage after each possible current action using bounded per-job transitions. This calculation is local and does not execute an action or modify game state.
3. If current branches produce the same future choices, show that shared future. If they diverge, rely on unknown data or need a new random roll, retain the currently known choices.
4. A future action is not required to glow today. Live replacement/highlight functions are never queried as though a hypothetical future context already existed.

This is a combo-stage preview, not a full rotation optimizer or an emulator of every optional Combo-plugin override. Ranged substitutions, unrelated cooldown priorities, weaving and a player's discretionary choice are not projected. Actual current replacements are constrained to the relevant immediate step. No Combo configuration file is read or changed.

## Viper screenshot acceptance cases

| Observation | Current action(s) | Preview |
| --- | --- | --- |
| Idle, no valid Honed/basic-chain state | No established current chain | No invented icon |
| Starter already used; both stage-2 keys glow; no matching third-stage venom | Hunter's Sting / Swiftskin's Sting | Keep these two current choices |
| Starter already used; Flankstung Venom is present | Hunter's Sting | Flanksting Strike, before Hunter's Sting is pressed |
| Same with Flanksbane Venom | Hunter's Sting | Flanksbane Fang |
| Same with Hindstung Venom | Swiftskin's Sting | Hindsting Strike |
| Same with Hindsbane Venom | Swiftskin's Sting | Hindsbane Fang |
| AoE stage 2 plus Grimhunter's / Grimskin's Venom | Hunter's Bite / Swiftskin's Bite | Jagged Maw / Bloodied Maw |
| Current finisher has a known Honed follow-up | The enhanced finisher | The corresponding next starter |

VPR remains within the requested basic ST/AoE scope. Reawaken excludes basic hints; Vice/Reawaken burst chains are not newly added.

## All-job forecast audit

| Job | Checked AFTER-CURRENT behavior |
| --- | --- |
| PLD / GLA | Riot Blade → learned Halone/Royal; Royal → Atonement where learned; Atonement → Supplication → Sepulchre; Confiteor blade stages; AoE/restart; resume a parked basic chain |
| WAR / MRD | Maim → both real finishers; either finisher shares Heavy Swing; AoE restart; Ruination returns to a parked basic step |
| DRK | Syphon → Souleater → restart; AoE; started Delirium follow-ups and chain completion without repeating the finishing burst stage |
| GNB | Brutal → Solid → restart; AoE; Savage Claw → Wicked Talon and Noble Blood → Lion Heart; completed gauge chain resumes basic context |
| DRG / LNC | Distinguish unresolved Lance/Spiral branches from known future Heavens/Chaotic, Fang/Wheeling/Drakesbane; learned Raiden/Draconian restart; AoE |
| NIN / ROG | Gust → two real finishers; both finishers share Spinning; AoE restart; unrelated Raiju/ninjutsu readiness excluded |
| SAM | Divergent Jinpu/Shifu/Yukikaze paths stay unresolved; known Gekko/Kasha/restarts and AoE; Meikyo stack consumption; Kaeshi completion resumes basic context |
| RPR | Basic/AoE; Soul Reaver/Executioner stack consumption and enhanced alternation; Reaping alternation/Lemure consumption/Communio. Unknown stack count or optional post-Communio behavior retains current choice |
| MCH | Heated/unheated basic progression and restart; Overheated stack consumption; last stack/Excavator resume parked basic context. Unknown stacks are not treated as zero |
| DNC | Consume the current Symmetry/Flow proc before forecasting the remaining proc or basic continuation; future random proc rolls are unknown; dance gauge supplies the following step/finish |
| RDM | Subtract the current enchantment's mana/free-charge cost before selecting the next enchantment; enchanted finisher → Verflare/Verholy; both lead to shared Scorch → Resolution; actual Moulinet stage. Unknown future resource/restart decisions retain current choices |
| VPR | All three screenshots, four ST venoms, both AoE venoms, starter/finisher horizon, Honed, unresolved choices and level sync |
| BST | Axeblade Bite → Shieldsplitter → Smash Axe; job/level filters |

MNK forms and jobs outside the existing timed-combo set are not newly introduced.

## Runtime and existing settings

There is no speculative game-memory write, queued action execution, action hook or network interception. Snapshot additions read only a few already available status parameters, Dancer step bytes and RDM gauge fields. Current-state changes refresh immediately; otherwise the existing 50 ms cache remains.

The forecast uses bounded stack spans and cached metadata. It does not scan every highlighted action or simulate a full rotation. Repeated-update tests cover both forecast and uncertainty paths for all 13 jobs without managed allocations.

The countdown, original Simple Tweaks default, font/size, independent draggable frames, saved positions, plugin/config identity, command, source-plugin conflict handling and six other modules are unchanged. The settings text explains the after-current horizon and uncertainty fallback.

## Evidence and validation boundary

The same runtime forecast has explicit LAST/CURRENT/AFTER expectations for all 13 jobs and GLA/MRD/LNC/ROG. Tests reproduce the screenshots with stage-2 hotbar actions highlighted and stage-3 forecast actions deliberately unlit. Other tests cover common/divergent branch futures, state immutability, proc/stack consumption, mana boundaries, learned upgrades, level sync, expired/idle contexts, hostile replacements, output bounds and allocations.

Existing native-rule, migration, HP, ping, independent-frame, source-conflict and replacement-data checks remain. The package is built against Dalamud API 15 and validated before publication. These are automated code/state tests; actual game rendering, inputs and FPS have not been measured.

Primary references:

- [Pinned Global Action/ReplaceAction/Trait metadata](https://github.com/xivapi/ffxiv-datamining/tree/5d45773d35a859bf2ea25c20616554cb508bc5ae/csv/en).
- [User's Combo job rules at inspected revision](https://github.com/WayneXXDD/Combo/tree/1bb79e3251a7ef9bec75eaf838b8a091c29f9043/XIVComboExpanded/Combos).
- [FFXIVClientStructs ActionManager](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/ActionManager.cs).
- [Job gauge layouts](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/Gauge/JobGauges.cs).
- Status mechanics cross-checked against corresponding [WrathCombo job helpers](https://github.com/PunishXIV/WrathCombo/tree/main/WrathCombo/Combos/PvE). Forecast logic is independently implemented.

- [Official Red Mage action costs and Mana Stack mechanics](https://na.finalfantasyxiv.com/jobguide/redmage/).
- [Official Machinist Overheated stack mechanics](https://na.finalfantasyxiv.com/jobguide/machinist/).
