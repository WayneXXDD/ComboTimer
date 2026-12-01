# Nexus HUD live combo-icon audit — 1.4.1.0

The former version checked the potential ActionCombo graph. That was insufficient evidence that an action was actually highlighted in the game. Runtime suggestions now require `ActionManager.IsActionHighlighted(ActionType.Action, id)`, documented by FFXIVClientStructs as the game's UI “ants” check.

Action category, effective level, job membership and non-PvP state filter the probe set. Current Global ReplaceAction metadata supplies learned trait upgrades and permitted action transformations; unrelated rotation-plugin replacements are rejected. New combo/status changes refresh immediately; resource/gauge-only changes are polled at most every 50 ms. The existing countdown rules remain separate from icon availability.

| Job | Audited cases |
| --- | --- |
| PLD / GLA | Riot Blade/Royal Authority and AoE branches; highlighted Atonement/Supplication/Sepulchre and blade-spell continuations; learned upgrades |
| WAR / MRD | Storm's Path/Eye, AoE continuation; Inner Beast/Fell Cleave and Steel Cyclone/Decimate learned upgrades; highlighted ready-state weaponskills |
| DRK | Syphon/Souleater and AoE continuation; actual highlighted Delirium/other weaponskill replacements |
| GNB | Basic/AoE combo; native highlighted Savage Claw/Wicked Talon and Reign/Noble Blood/Lion Heart without depending on the basic combo timer |
| DRG / LNC | Both branches, Raiden/Draconian and high-level upgrades, Fang and Claw/Wheeling/Drakesbane; only live-lit choices |
| NIN / ROG | Aeolian/Armor Crush and AoE branches; ready weaponskills filtered by native highlight and effective level |
| SAM | One/two/three lit basic branches, Fuko/Gyofu, Meikyo/conditional weaponskills and permitted transformations |
| RPR | Basic/AoE combo, highlighted Gibbet/Gallows, Executioner upgrades and Enshroud weaponskills |
| MCH | Heated combo upgrades, Hot Shot/Air Anchor, Heat Blast/Blazing Shot and actual highlighted followups; obsolete upgraded icons are excluded |
| DNC | Single-target/AoE procs take priority over the blue basic continuation; one/two real procs; procs survive the end of the basic timer; stale basic icons are hidden during dancing |
| RDM | Enchanted variants, Verflare/Verholy, Scorch/Resolution and Moulinet continuations; native highlighted spells/weaponskills work independently of the ordinary timer |
| VPR | Existing basic single-target/AoE scope; only native-lit choices; Honed Steel/Reavers restrict starters; no unconditional pair; later steps, level sync and Reawaken exclusion |
| BST | Axeblade basic links and native highlighted weaponskill/spell continuations; level/job filtering |

Related base classes follow their game category assignments. Unrelated jobs are excluded. The renderer displays highlighted weaponskills/spells; it is not a cooldown or burst-optimization engine.

## Independent placement

Icons and both editor rectangles now transform from the stable HUD root and their own saved coordinates. The countdown node's changing or stale screen coordinates are no longer an input to icon rendering. A shared drag owner admits the initial mouse press to one frame only; the other frame is immovable until release. Neither saved location, countdown font nor source-plugin conflict policy is changed by this update.

## Evidence and validation boundary

- Pinned Global Action / ClassJobCategory / ReplaceAction data: [xivapi/ffxiv-datamining](https://github.com/xivapi/ffxiv-datamining/tree/5d45773d35a859bf2ea25c20616554cb508bc5ae/csv/en).
- Native highlight API: [FFXIVClientStructs ActionManager](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/ActionManager.cs).
- Dancer mechanics: [official Dancer guide](https://na.finalfantasyxiv.com/jobguide/dancer/).
- Viper mechanics: [official Viper guide](https://na.finalfantasyxiv.com/jobguide/viper/).
- Existing per-job implementation behavior was cross-checked against all 13 corresponding [WrathCombo PvE job helpers](https://github.com/PunishXIV/WrathCombo/tree/main/WrathCombo/Combos/PvE); this change uses independently implemented rules and the native API.

Automated tests inject explicit highlight results into the same runtime selector and cover the screenshot regressions, each supported job, no-lit states, multiple-lit states, transformed followups, upgraded/level-synced actions, stale timer independence and competing drag ownership. They verify the adapter logic, not a running game. Actual hotbar glow, mouse interaction and game FPS have not been tested inside the user's game process.
