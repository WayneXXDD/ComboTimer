# DR/FDR-derived routine tools

Version 1.6.4.0 adds five independent modules, default off. The first four previously released DR/FDR-derived modules and existing HUD behavior remain unchanged.

Baseline: public DailyRoutines.ModulesPublic commit 0f4b9d58bb8fb956f81b20cfb3a5296305e616ab, cross-checked against the supplied FDR 1.1.3.0 static decompilation. No FDR assemblies or authentication code are bundled or executed.

| Module | Preserved behavior |
| --- | --- |
| Auto Repair | Strict durability threshold, crafting levels and material grade accounting; bulk equipped self-repair when selected materials suffice, otherwise individual repair with 3-second spacing; optional NPC priority/fallback using the source EventStart service request and command 1602/1000; inventory refresh after the same four command families. No added 6-yalm or single-service-NPC limitation. |
| Auto Talk Skip | Six native interception points: dialogue callback completion, short talk, scheduler text, scheduler command 0, cutscene Talk opening, and Talk/TalkSubtitle addon suppression. |
| Auto Cutscene Skip | Seven native/Lua interception points: input callback, event playback, seen query, PlayCutScene, PlayStaffRoll, PlayToBeContinued and IsEnterTerritoryEventLogin. Includes PointMenu first-unfinished entry and the reversible 75-to-EB skip restriction branch change. |
| PF Page Size | Same source display function and short field at +0x480; configurable 1–100, the source-provided live receiver handles initial setup and shared PF paths without waiting for a GUI-ready snapshot; independently identified addon generations retain restoration of still-owned values. |
| No UI Fade | All five source paths: FadeMiddle/Back drawing, white fade in/out and event fade in/out. Active before character loading, as in the source; does not speed up actual loading. |

Cutscene whitelist/blacklist controls automatic handlers and PointMenu. As in DR/FDR, the skip-restriction branch adjustment stays active while the module is enabled, including excluded zones; disabling/unloading restores it. No permanent cutscene-completion record is written. Ctrl pause is optional and defaults off.

Known DR/FDR repair, cutscene-zone and PF page-size files are imported once without changing their source or enabling Nexus modules. Existing non-default Nexus values take priority. No unrelated configuration files are read.

Source module conflicts pause Nexus; detected active counterparts turn off the corresponding Nexus switch. Native groups are installed transactionally, publish inactive before teardown, and release every member even when another cleanup fails. A recognized DR handoff relinquishes shared branch/page ownership. Repair work cancels on zone change, disable or unload; only its own repair window is closed. Waiting is bounded to avoid stranded work.

Implementation corrections retain functional range: Lua callbacks use the canonical int return ABI; both event fade detours forward all three register arguments; bounded named Lua registration resolution rejects missing/ambiguous matches. Game-version signature failures disable the affected module instead of partially enabling a group.

Validation includes the existing combo/movement/focus/UI/scale checks, pure import/repair/PointMenu/Lua/hook lifecycle tests, full API 15 compilation and package inspection. These checks do not replace live game testing, especially unseen/unskippable cutscenes, NPC services and future game-version changes.
