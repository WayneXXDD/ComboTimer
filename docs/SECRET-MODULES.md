# Secret modules

Source reference: the supplied static FDR 1.1.3.0 C# export (six module bodies and 96 exact fishing resource paths). OmenTools packet, rotation and resource-loading helpers were cross-checked at revision 50347ae62e9901275507235c1cb51c7accce41ba:
https://github.com/AtmoOmen/OmenTools/tree/50347ae62e9901275507235c1cb51c7accce41ba

All six modules default off. Existing settings and feature IDs 0..21 are retained; Instant Teleport appends ID 22. Ten requested labels include Chinese. No new commands are registered.

- Walkable Casting: source slowdown predicate, preserving ordinary stationary-cast behavior.
- Fishing Animation: complete 96-path resource replacement, sync and async routes; nearby-player pause defaults on. Presence is checked at most once per second; source player manager's loaded-player scope is retained.
- Instant Sprint: both ordinary entry points, source skill packet and recast behavior; Island Sanctuary and Cosmic Exploration variants.
- Instant Return: source AgentReturn hook, reversible branch patch and race-dependent return route. Original cooldown and PvP/waiting-duty fallbacks are preserved. A separate nearby-player pause checkbox defaults on; turning it off removes only that fallback. The existing InstantReturn Boolean configuration is retained. Delayed cooldown synchronization checks player/territory identity and is cancelled on pause/unload.
- No Clip Mode: source collision bypass; no flight or invulnerability behavior is added.
- Instant Teleport: source ExecuteCommand 202/211 flow, normal position packet below the nearest ground, zone movement-state bits, deferred original command and GeneralAction 7. Normal position packets and Action 5 are suppressed only while that request is in flight. Owned packets retain the source bypass marker and priority. The separate nearby-player pause checkbox defaults on. When unchecked, other loaded players do not prevent the feature; the source 750 ms nearby delay is retained. There is no additional party-size restriction.

Teleport cleanup ends suppression on transport command 201, cancellation 204, source failure logs, disable, logout, actor replacement, territory change or a 10-second timeout. Deferred requests execute at most once and never after cancellation or identity change. Failure/disable recovery sends the current position only when the captured actor and territory still match. No player pointer is retained across ticks. The log observer never edits or consumes game messages.

The two initializer arrays missing from the supplied text export were cross-checked by static Mono.Cecil metadata inspection of DR 2.3.0.0; no DR assembly was executed. Source flags: [202,211,204]. Source failure logs: [4000,1661,1662,1663,1664,1665,1666,1667,1668,1669,1670,1671,1672]. The ZoneClient SendPacket ABI is the standard FFXIVClientStructs Application.Network binding (the Expansion wrapper forwards directly to it).

Native bindings are resolved only when a module is enabled. Failed initialization releases partially installed hooks and suspends that module. Disabling/unloading releases hooks and owned patches. Secret modules intentionally do not query DR/FDR module state or subscribe to plugin-state changes. Other Nexus categories retain their existing conflict handling.

Validation: rule, settings migration, packet layout, request cancellation/timeout/identity and hook lifetime checks plus build against current Dalamud API 15. These checks do not establish in-game behavior, native signature matches in a running Global client, or measured FPS.
