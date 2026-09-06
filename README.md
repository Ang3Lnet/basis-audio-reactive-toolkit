# Basis Audio-Reactive Toolkit

Private work-in-progress Unity toolkit for driving world lights, object scale, Poiyomi emission, and a five-level volume meter from live audio in Basis VR.

The shared `AudioVisualizeManager` samples a playing `AudioSource`, including streamed HLS audio, and publishes overall, low, mid, and high signals. Independent listeners decide how each object reacts. [CHANGELOG.md](CHANGELOG.md) compares this update with the previous GitHub snapshot.

## Current features

- Live PCM analysis and a CILBox-compatible low/mid/high filter bank.
- Per-object light and scale listeners, with legacy component variants retained.
- Light intensity limits, volume multiplier, frequency selection/mix, attack/decay, smoothing, lag, offset, and inversion.
- Independent flicker and strobe controls, including separate dry/wet saturation for lights and Poiyomi emission.
- Poiyomi emission 0, emission 1, or **Control Both** on one renderer/material slot, with independent response, envelope, flicker, strobe, delay, and brightness settings.
- **Emission 1 Volume Meter:** five texture levels plus off at silence, frequency selection, gain, noise floor, attack/decay, and boundary hysteresis.
- Friendly authoring and CILBox proxy inspectors, emission tabs, and live meter readouts.
- Copy all 20 light reaction settings to other light listeners; clone light settings into the selected emission layer.
- **Save Settings & Exit Play Mode** for one module or a batch of explicitly included modules.
- Editor helpers to mark the controlled Poiyomi properties **Animated (when locked)**.

## Requirements and installation

- Unity `6000.4.4f1` for the source project.
- Basis VR with CILBox and a compatible scene sandbox.
- **[Smitesoft Audio Visualize Anything](https://assetstore.unity.com/packages/tools/audio/audio-visualize-anything-190384)**, the free base asset.
- Poiyomi with Thry editor/optimizer APIs. Install it before copying the complete toolkit: the included Editor scripts reference these APIs. The source project uses Poiyomi Pro URP 10.0.

Back up the project, install the dependencies, then copy this repository's `Assets/Smitesoft/Audio Visualize Anything` over the matching project folder, including supplied `.meta` files. Keep the base asset's other files and let Unity compile.

This toolkit extends Smitesoft's **Audio Visualize Anything**. Its original graph utilities, demo assets, and other dependencies are not bundled here. The included graph output adapter reads the manager's instance output and still requires the base graph utilities.

This private snapshot contains project additions and modifications. It does not replace the original Asset Store download or grant a redistribution license for Basis, Smitesoft, Poiyomi, or other third-party dependencies. World scenes, mixer models, meter PNGs, materials, generated shaders, radio/server installation, and purchased volumetric content are not included.

Existing component classes, serialized field names, and script GUIDs are retained. Emission 0/1 enum values remain `0` and `1`; `Control Both` is added as `2`.

## Quick use

1. Add an `AudioVisualizeManager` and assign the actual music speaker `AudioSource`.
2. Enable live-output and frequency analysis; configure the low/mid boundaries and frequency gain.
3. Add a light, scale, Poiyomi emission, or volume-meter listener to each target.
4. Bind listeners to the intended manager. **Tools > Audio Visualize Anything > Bind CILBox Analyzer References** also runs on scene save and selects the first analyzer with an assigned audio source. Keep the primary analyzer unambiguous.
5. Tune each object independently. `Range Saturation` blends overall volume at `0` with the selected frequency range at `100`. With **Control Both**, use the Emission 0/1 tabs.
6. Use **Copy Values From Light Listener** for light-to-light copying, or **Clone Values From Light** for the selected emission layer. Destination targets and manager references are preserved.
7. In Play Mode, tune the generated CILBox proxy's named controls. Use **Save Settings & Exit Play Mode** to keep them.
8. For a batch save, check **Include When Saving Another Module** on additional proxies, then press Save on the primary module. Every included module is checked before capture.

Keep original authoring components in saved scenes. Basis creates runtime proxies; do not save those proxies as replacement authoring content.

For HLS tests, first enter a working stream in the Basis networking player's **URL** field and invoke **Load URL**. Confirm nonzero output from the playing speaker before diagnosing listener values. The source-world test used:

`https://stream.netnetradio.online/hls/netnet.radio/live.m3u8`

This is a test source, not a required service or guaranteed permanent endpoint.

## Five-level emission 1 volume meter

1. Duplicate the material and assign the copy to the intended renderer slot.
2. Enable Poiyomi **Emission 1** in Edit Mode. Assign the lowest-level image as its map, choose the color, and set saved emission 1 strength to `0` for an unlit resting state.
3. Add **Audio Visualize Anything > Listeners > Poiyomi Emission 1 Volume Meter** to the renderer's object.
4. Assign **Manager**, **Target Renderer**, and zero-based **Material Slot**.
5. Assign **Level 1** through **Level 5** with increasing meter-fill images that share dimensions and UV layout.
6. For bass, choose **Low** and **Range Saturation = 100**.
7. Click **Prepare Animated Properties for Shader Locking**. It unlocks the selected material if needed and marks `_EmissionMap1` and `_EmissionStrength1` Animated. It does not enable emission or change the material's artistic settings.
8. Lock and test against real speaker output. The proxy shows input level, normalized level, and lit bar levels.

Starting values from the live HLS test:

| Control | Value |
| --- | --- |
| Frequency / saturation | Low / 100% |
| Volume multiplier | 25 |
| Noise floor | 0.0005 |
| Emission strength | 2 |
| Attack | 0.025 seconds |
| Decay | 0.16 seconds |
| Hysteresis | 0.015 |

Raise the multiplier if the meter stays low; lower it if it stays full. Noise floor is applied before gain. Hysteresis reduces rapid changes between adjacent levels. Silence or a missing manager lets the meter decay to off.

The meter changes emission 1's map and strength. On a single-material renderer it shares the renderer-wide property block, preserving Animator-driven emission 0 properties. On several slots it uses the selected slot's block. Unity gives slot blocks precedence over renderer-wide blocks, so verify simultaneous renderer-wide animation in that configuration. Use one driver per animated property.

If an Animator swaps materials, prepare **every material it can select**: emission 1 enabled, a valid fallback map, and both meter properties Animated. Mark every other animated property too, such as `_EmissionStrength` for an emission 0 strength curve. Work on material/clip copies or an Animator override controller to preserve originals. The source-world example used five prepared material variants.

## Compatibility and validation

Runtime listeners use `[Cilboxable]`, serialized manager references, and output revisions instead of invoking UnityEvents. Frequency analysis filters live PCM samples; do not assume FFT APIs are accepted by a particular Basis sandbox. Inspectors, preparation, copying, and settings saving are Editor code. The optional base graph adapter is not a CILBox runtime listener.

Material property blocks keep runtime effects local. Author emission section toggles ahead of time and mark animated numeric/texture properties before locking. A synchronized radio URL does not guarantee sample-identical visuals across clients; listeners follow each client's decoded audio.

The volume meter was verified locally in Unity `6000.4.4f1` with live HLS output from both speakers and a CILBox proxy. Checks covered off and all five image levels, locked materials, material swapping with emission 0 preserved, missing-manager decay, and saving settings back to authoring references. The user confirmed visible operation.

This synchronization does not establish fresh-install, packaged-BEE, stock-client, or multi-client compatibility for every configuration. Those checks remain separate from the observed Editor behavior.

## Documentation

- [Smitesoft Audio Visualize Anything](https://assetstore.unity.com/packages/tools/audio/audio-visualize-anything-190384)
- [Basis scripting and CILBox](https://docs.basisvr.org/en/docs/scripting/scripting)
- [Unity 6.4 AudioSource.GetOutputData](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/AudioSource.GetOutputData.html)
- [Unity 6.4 Renderer.SetPropertyBlock](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/Renderer.SetPropertyBlock.html)
- [Unity 6.4 SessionState](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/SessionState.html)
- [Poiyomi emission](https://www.poiyomi.com/special-fx/emission)
- [Poiyomi locking and animation](https://www.poiyomi.com/general/locking)
