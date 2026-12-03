# UI enhancements (1.6.2.0)

Larger Dye Preview and Larger IME are independent opt-in features under UI in /ct.
The original Modules array, existing feature IDs, settings and runtime behavior are retained.

## Larger Dye Preview
Uses the ColorantColoring layout from Daily Routines' public
LargerColorantColoringPreviewComponent module, cross-checked against the supplied FDR 1.1.3.0 decompilation:
754-wide window, 330x550 preview container, 322x542 inner image and repositioned gear controls.
This adapter captures and restores only the properties it writes.
A changed node layout causes a skip or isolated module failure rather than arbitrary writes.

## Larger IME
Uses the same text-input component node 4 and absolute scale as Daily Routines' LargerIME.
Instead of adding the source's ReceiveEvent hook, the adapter checks the currently active
AtkTextInput owner on the framework thread every 100ms. It does not scale Windows IME windows.
The first activation or a focus change can therefore take up to 100ms.
Scale defaults to 2x and accepts 0.1x through 10x.
First load reads only the known DailyRoutines/LargerIME.json and
FuckDailyRoutines/LargerIME.json settings paths at runtime; no recursive search.
A valid unique source scale is imported once without enabling the feature.
Missing, invalid or conflicting values leave the default; an existing non-default Nexus scale is retained.

## Ownership and lifecycle
No new custom native hooks, packet handlers or raw offset patches.
All geometry access and restoration occurs on the framework thread.
Saved pointers are identity tokens, resolved through a currently live addon and checked node route.
Routes verify addon address/ID/root, each node-list identity, index, component pointer, node ID and type.
PreFinalize restores live nodes; PreSetup drops old routes before a rebuild.
Disable, focus loss, unload and failed operation release owned changes.
Restoration leaves properties changed by another module alone.
When a DR/FDR module is active, Nexus turns off its equivalent and hands off the geometry.
If DR/FDR is loaded but its state cannot be queried, Nexus pauses.
DR's source module does not restore the dye layout itself; reopen that game window after disabling it
to obtain a fresh native baseline.

## Validation limits
Pure regression checks cover restoration ownership, independent axes, source-scale migration and
all specified dye layout constants. CI compiles the actual native adapter against Dalamud API 15
and simulates native node-route rebuild/recycling in an isolated process (without a game or native setters).
It also runs all previous combo, movement, focus and object-scale regressions.
These checks do not replace an in-game check of the current ColorantColoring and IME layouts.
