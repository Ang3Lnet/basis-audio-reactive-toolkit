# Changelog

## 2026-09-06 — Volume meter and local toolkit sync

Compared against GitHub `main` at `66b1d9b` (`Add Poiyomi emission flicker and material setup`). This update synchronizes the shared toolkit with its local Unity implementation.

| Area | Previous GitHub snapshot | Included local update |
| --- | --- | --- |
| Volume meter | Not included | Five emission 1 texture levels plus off; frequency mix, gain, noise floor, attack/decay, hysteresis, live proxy readouts |
| Poiyomi emission | One selected layer | Either layer or both, with independent settings and inspector tabs |
| Emission effects | Flicker | Independent strobe, attack/decay, and flicker/strobe dry/wet saturation per layer |
| Light response | Smoothing, flicker, strobe | Added attack/decay and independent flicker/strobe dry/wet saturation |
| Copying | No shared copy panel | Copy 20 light settings to other lights and clone settings into a selected emission layer, preserving targets and managers |
| Play Mode saving | One proxy per save | Explicit multi-module inclusion, batch preflight/capture, and restoration after returning to Edit Mode |
| Graph output adapter | Not included in repository | Modified base-asset adapter reading an analyzer instance |
| Manager and scale listeners | Existing live analysis and range response | Already matched local source; unchanged |
| Strength-preparation helper and strobe-rate controls | Already included | Implementations already matched; retained |

### Source and serialization

- Added `BeatEmissionMeterListener`, its authoring inspector, and binder/proxy/settings-save integration.
- Added `AudioReactiveLightSettingsCopy`.
- Added the modified `GraphScripts/AudioVisualizeOutputGraph` adapter and script metadata. Original graph utilities remain a Smitesoft dependency.
- Updated light/emission runtime code and both authoring/runtime inspectors together.
- Preserved existing script GUIDs, component variants, old serialized fields, and emission enum values. Ignored a final-newline-only metadata difference.
- Included no scenes, models, meter PNGs, materials, generated shaders, server configuration, secrets, BEEs, or third-party asset bundles.

### Locking and verification

The meter's `_EmissionMap1` and `_EmissionStrength1` were marked Animated and retained through locking on all five source-scene material variants. The existing emission 0 strength curve was also marked Animated. Single-material property-block handling preserves the Animator-driven emission 0 value.

Local checks used NetNetRadio HLS, nonzero speaker output, and a CILBox proxy. They observed off and all five levels, material swaps, missing-manager decay, and settings restored to the saved authoring component. Visible meter operation was also confirmed by the user.

Packaging, stock-client, multi-client, and fresh-project validation were not performed for this synchronization.
