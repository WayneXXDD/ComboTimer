# Camera Zoom

Camera Zoom is UI feature 23. Existing feature IDs 0..22 and settings are preserved. The module defaults off. Minimum zoom, maximum zoom, and FOV have independent switches. Minimum zoom defaults off.

Reference comparison:
- Supplied static FDR export: CustomizeSightDistance. It also hooks camera activation, distance limits/interpolation, changes vertical rotation and patches collision.
- https://github.com/jayotterbein/FFXIV-Zoom-Hack/blob/master/FFXIVZoomHack/Form1.cs uses external-process writes to zoom/FOV fields.
- https://github.com/aers/FFXIVClientStructs/blob/main/FFXIVClientStructs/FFXIV/Client/Game/Camera.cs exposes the current typed fields.

This implementation only changes the normal world camera's distance limits and FOV fields through the current SDK. It does not install camera hooks, patch instructions, change collision/vertical rotation, invoke another executable or depend on FDR binaries. Maximum distance is 20 to 100 (default 80). Minimum distance is 0 to the selected maximum, with a reset value of 1.5. FOV is 0.1 to 2 radians (default 0.78), bounded away from zero and pi. Ordinary zoom controls remain available.

The normal third-person view is eligible. Logged-out/loading states, cutscenes, GPose, first person, event auto-control and other active cameras suspend application. Current manager/camera identity and readable storage are checked each time. Cached addresses are identity tokens only; restoration reacquires the live camera. Changed/absent camera identities are never dereferenced through stored pointers.

Territory loading and special-camera states pause application while keeping the existing world-camera values and restoration lease. They never restore/clamp the camera merely because eligibility changed. Resume reacquires the live camera and preserves its current distance; camera replacement obtains a new baseline. Owned limits and FOV values restore on disable or unload. Distances outside an applied or restored limit are clamped in the current, interpolated, and saved distance fields. Already-replaced values are preserved; partial ownership cannot create inverted bounds. Game resets can rebase a value before reapplication.

Loaded Cammy/EasyZoomReborn/CameraPlugin and DR/FDR CustomizeSightDistance are checked separately from the original seven-module conflict guard. Known active owners disable this module and receive a handoff. Unknown DR/FDR state suspends this module. An external FFXIVZoomHack process is not enumerated or controlled; close it before enabling Nexus camera settings.

All camera writes run in the framework update path or framework-thread disposal. Normal updates are limited to 10 per second, with no writes when values already match. There are no new commands and no automatic settings imports.

Validation includes settings bounds, independent switches, partial ownership, foreign writes, camera replacement/handoff, loading/cutscene/GPose eligibility, repeated load/resume without restoration or byte changes, disable after suspension, SDK offsets and allocated-camera storage tests. Native field tests invoke no game functions. Build and tests do not establish in-game behavior or measured FPS.
