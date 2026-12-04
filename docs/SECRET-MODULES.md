# Secret modules

Source reference: the supplied static FDR 1.1.3.0 C# export (five module bodies and 96 exact fishing resource paths). OmenTools packet, rotation and resource-loading helpers were cross-checked at revision 50347ae62e9901275507235c1cb51c7accce41ba:
https://github.com/AtmoOmen/OmenTools/tree/50347ae62e9901275507235c1cb51c7accce41ba

All five modules default off. Existing settings and feature IDs 0..16 are retained; Secret uses 17..21.
Only the nine labels explicitly requested by the user include Chinese. No new commands are registered.

- Walkable Casting: source slowdown predicate, preserving ordinary stationary-cast behavior.
- Fishing Animation: complete 96-path resource replacement, sync and async routes; nearby-player pause defaults on. Presence is checked at most once per second; source player manager's loaded-player scope is retained.
- Instant Sprint: both ordinary entry points, source skill packet and recast behavior; Island Sanctuary and Cosmic Exploration variants.
- Instant Return: source AgentReturn hook, reversible branch patch and race-dependent return route. Original cooldown and FDR default PvP/near-player/waiting-duty fallbacks are preserved. The unused HookOrigin option and IgnoreCooldown bypass are not exposed. Delayed cooldown synchronization is polled with player/territory identity and cancelled on pause/unload.
- No Clip Mode: source collision bypass; no flight or invulnerability behavior is added.

Native bindings are resolved only when a module is enabled. Failed initialization releases partially installed hooks and suspends that module. Disabling/unloading releases hooks and owned patches. Secret modules intentionally do not query DR/FDR module state or subscribe to plugin-state changes. Their switches are independent of DR/FDR; native binding checks and per-module fault handling remain in place. Other Nexus categories retain their existing conflict handling.

Validation: pure rule/layout/lifetime tests plus build against current Dalamud API 15. These checks do not establish in-game behavior, native signature matches in a running Global client, or measured FPS.
