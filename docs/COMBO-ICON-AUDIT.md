# Nexus HUD contextual next-combo audit — 1.4.4.0

The desired output is the immediate continuation of the current combo, not every highlighted action on a job's hotbars. Version 1.4.1.0 scanned all highlighted spells/weaponskills; that behavior could confuse unrelated burst readiness with a combo continuation. The global scan has been removed.

Version 1.4.3.0's after-current forecast was withdrawn at the user's request. This release restores the 1.4.2 tracker and status snapshot and removes the forecast implementation, added resource/stack snapshot fields and forecast test runner. The displayed horizon is the CURRENT usable action, selected from the active combo and actual proc/enhancement state. The matching flank/hind Viper venom correction is retained. A higher numeric version enables a normal Dalamud update without changing plugin/config identity.

## Context and evidence

- Normal combos use the game's active Combo action/timer plus the current Global ActionCombo graph. True choices in the current stage remain separate options.
- Actual proc statuses and job gauge fields refine only the appropriate job's chain. Random future procs are not predicted.
- Follow-up-only chains require a matching recently observed preceding GCD and an appropriate live ready status/gauge. Existing native spell/weapon combo edges remain authoritative.
- The shared GCD recast group 57 supplies a read-only last-action observation. No queued-action field, action hook, network interception or game-memory write is added. Cast-end observations alone do not authorize a follow-up; the real combo/status/gauge must validate it.
- Native highlights are used only to narrow finite same-stage Viper candidates. A highlight elsewhere cannot add an action to the result.
- Job membership, effective level (including trait level), non-PvP metadata and immediate-step replacement rules reject unlearned, cross-job and unrelated replacement-hook actions.
- Actor/job/level changes, death and the inactive icon path clear observation state. Stable selection is cached for at most 50 ms; combo/status/gauge changes refresh immediately.
- There is no full rotation optimizer, enemy-count-based ST/AoE switching or prediction of a player's discretionary future choice. The last observed basic ST/AoE action preserves the current action family.

## Per-job coverage

| Job | Current-chain behavior |
| --- | --- |
| PLD / GLA | Fast Blade → Riot Blade → Halone/Royal Authority; AoE; after Royal, actual Atonement → Supplication → Sepulchre ready states; native Confiteor blade chain. Atonement readiness cannot interrupt Fast Blade → Riot Blade. |
| WAR / MRD | Heavy Swing → Maim → Path/Eye; AoE; Primal Rend → Ruination only after Rend and matching ready state. Ready Fell Cleave/Primal Rend does not replace a basic continuation. |
| DRK | Hard Slash → Syphon → Souleater; AoE; already-started Scarlet Delirium → Comeuppance → Torcleaver with live Delirium. Merely having Delirium does not start a new burst suggestion. |
| GNB | Basic/AoE; active ammo-combo gauge selects Savage Claw/Wicked Talon or Noble Blood/Lion Heart. Reign readiness alone is not an active chain. |
| DRG / LNC | Both branches and AoE; Raiden/Draconian, Lance Barrage/Spiral Blow, Heavens/Chaotic upgrades; Fang and Claw/Wheeling → Drakesbane. Unrelated burst actions do not enter the graph. |
| NIN / ROG | Spinning → Gust → Aeolian/Armor Crush; AoE. Unrelated ready Raiju/ninjutsu is not substituted into the basic chain. |
| SAM | Hakaze/Gyofu → Jinpu/Shifu/Yukikaze and their finishers; Fuga/Fuko AoE branches; active Meikyo permits actual combo finishers. Matching Ogi/Iaijutsu precedes validated Kaeshi follow-ups. |
| RPR | Basic/AoE; selected Soul Reaver/Executioner state uses enhanced Gibbet/Gallows or AoE; active Enshroud gauge/enhancement selects its current reaping step or Communio. Unrelated ready cooldowns are excluded. |
| MCH | Split/Slug/Clean and Heated upgrades; active Overheated mode uses Heat Blast/Blazing Shot or Auto Crossbow; Chain Saw → Excavator requires matching recent GCD and ready state. Full Metal Field readiness cannot replace a basic combo step. |
| DNC | Actual Symmetry/Flow gives Reverse Cascade/Fountainfall or Rising Windmill/Bloodshower, before the ordinary Fountain/Bladeshower continuation. One actual proc produces one choice; two produce two. The dance gauge selects the exact next dance step/finish. |
| RDM | Basic/enchanted melee stages; actual Moulinet replacement step; three mana stacks after an enchanted finisher allow Verflare/Verholy; native Scorch → Resolution. Unrelated Verfire/Grand Impact readiness does not enter the melee chain. |
| VPR | Existing basic ST/AoE scope: current stage first, then venom selects Hunter/Swiftskin and the finisher; only at a starter stage does Honed select Steel/Reaving. No starter pair without a real enhancement, no basic suggestions during Reawaken. Vice/Reawaken burst chains remain outside the requested basic Viper scope. |
| BST | Smash Axe → Axeblade Bite → Shieldsplitter from native combo data. Borrowed/battlehorn cooldowns do not enter the basic combo hints. |

The 13 jobs above plus GLA/MRD/LNC/ROG are the existing supported timed-combo set. MNK form timers and other jobs without the existing native timed combo feature are not newly added.

## Placement and settings

The two independently draggable frames, saved coordinates, countdown font/size and original Simple Tweaks countdown anchor are unchanged. Showing/hiding icons cannot move the countdown. Only one frame owns a mouse drag, even if both are unlocked. No configuration schema, plugin identity, command, other module or countdown-rule change is required.

## Automated coverage and limits

The same runtime selector is exercised with complete normal-chain traces and real Global metadata for all supported jobs. Tests deliberately report every unrelated action as highlighted and assert that the output still contains only the current chain. Other cases cover proc arrival/consumption, true multi-branch choices, Viper stage/venom transitions, Dancer dance steps, started-versus-merely-ready burst chains, expiry, casting, repeating the same GCD, job/level filters and unrelated replacement hooks. Steady-state selection/history sampling are checked for zero managed allocations.

Independent-frame ownership and the previous countdown, migration, HP, saved settings, ping and source-conflict checks remain in the build. Packaging verifies the source/version and installable DLL/ZIP. These tests verify code/state behavior; actual game rendering, mouse interaction, and game FPS have not been tested.

## Primary references

- [Pinned Global Action/ClassJobCategory/ReplaceAction/Trait data](https://github.com/xivapi/ffxiv-datamining/tree/5d45773d35a859bf2ea25c20616554cb508bc5ae/csv/en).
- [FFXIVClientStructs ActionManager and RecastDetail](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/ActionManager.cs).
- [Job gauge structures](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/Gauge/JobGauges.cs) and [gauge enum values](https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/Gauge/JobGaugeEnums.cs).
- Status/action IDs and mechanics cross-checked against the corresponding [WrathCombo PvE helpers](https://github.com/PunishXIV/WrathCombo/tree/main/WrathCombo/Combos/PvE); rules here are independently implemented.
