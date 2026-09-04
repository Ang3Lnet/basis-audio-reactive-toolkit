# Basis Audio-Reactive Toolkit

Private work-in-progress Unity toolkit for driving world lights, object scale, and Poiyomi emission from live audio in Basis VR.

The audio manager analyzes the playing `AudioSource` directly, including streamed HLS audio, and provides overall, low, mid, and high signals. Per-object listener components then decide how each individual object reacts.

## Current features

- Live-output and spectrum analysis for streamed audio
- Configurable low, mid, and high frequency ranges
- Eight independently configurable light listener types (`A` through `H`)
- Per-light minimum/maximum intensity, volume multiplier, range mix, smoothing, lag, offset, and inverted response
- Optional independent flicker and timed strobe layers
- Scale listeners with overall/range blending
- Poiyomi emission listeners targeting one renderer, one material slot, and emission layer 0 or 1
- Independent peak-driven flicker for Poiyomi emission listeners
- Automatic Editor preparation of the selected Poiyomi material for animated Emission 0/1 strength
- Basis CILBox-compatible runtime scripts
- Friendly CILBox proxy Inspector with the original named sliders and dropdowns
- **Save Settings & Exit Play Mode** to transfer tuned proxy values back to the authoring component and save the scene

## Requirements

- Unity `6000.4.4f1` for the project this snapshot came from
- Basis VR framework with CILBox
- **[Smitesoft Audio Visualize Anything](https://assetstore.unity.com/packages/tools/audio/audio-visualize-anything-190384)** — the free base asset from the Unity Asset Store
- Poiyomi Toon when using the emission listeners

This toolkit is built on and extends Smitesoft's free **Audio Visualize Anything** asset. Download the original from its Unity Asset Store page before installing these additions. The original asset remains covered by the Standard Unity Asset Store EULA and its Extension Asset license.

This repository is a private development snapshot of project-specific additions and modifications. It does not replace the original Asset Store download or grant a redistribution license for Basis, Smitesoft, Poiyomi, or any other third-party dependency.

## Install

1. Back up or commit your Unity project.
2. Install the required Basis/CILBox and Smitesoft dependencies first.
3. Copy this repository's `Assets/Smitesoft/Audio Visualize Anything` folder over the matching folder in the Unity project.
4. Open the project with its intended Unity version and allow scripts to compile.
5. Confirm that the CILBox conversion/validation step accepts the runtime scripts before building the world BEE.

## Quick use

1. Put `AudioVisualizeManager` on a manager object.
2. Assign the `AudioSource` that actually outputs the music. For a Basis media player, use one of the real speaker outputs rather than an unused controller source.
3. Enable live-output analysis for HLS or other streamed audio.
4. Set the low/mid boundaries and spectrum gain on the manager.
5. Add one listener to each object you want to react:
   - `Beat Light Listener A-H` for Unity lights
   - `Beat Scale Listener` variants for transform scale
   - `Beat Poiyomi Emission Listener` variants for a specific material slot and emission layer
   - Selecting a Poiyomi emission listener automatically unlocks its chosen material and marks both emission-strength properties **Animated (when locked)**
6. Tune each listener independently. `Range Saturation` blends from overall volume at `0` to the selected low/mid/high range at `100`.
7. Enter Play Mode and select the generated CILBox proxy to tune against live audio.
8. Click **Save Settings & Exit Play Mode** at the bottom of the proxy Inspector. Unity exits Play Mode, applies the editable values to the matching original component, saves the scene, and reselects it.

## Notes

- The runtime listeners are CILBox scripts so other Basis clients can execute the effects from a world BEE.
- The custom inspectors and Play Mode settings transfer are editor-only and are not world runtime code.
- Flicker and strobe are independent layers. Flicker is irregular and peak-driven; strobe is a regular timed pulse and can use overall, low, mid, high, or no audio reference.
- Poiyomi listeners use per-renderer material property blocks so one chosen material slot can react without modifying every object that shares the material asset.
- Poiyomi emission flicker is independently enabled and uses its own peak sensitivity and intensity controls.
- The Poiyomi preparation helper is editor-only. It does not enable emission sections or change emission maps, colors, or strength values.

## Documentation

- [Smitesoft Audio Visualize Anything — free Unity Asset Store download](https://assetstore.unity.com/packages/tools/audio/audio-visualize-anything-190384)
- [Basis scripting and CILBox](https://docs.basisvr.org/en/docs/scripting/scripting)
- [Unity AudioSource.GetOutputData](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSource.GetOutputData.html)
- [Unity AudioSource.GetSpectrumData](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/AudioSource.GetSpectrumData.html)
- [Unity SessionState](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/SessionState.html)
- [Poiyomi locking](https://www.poiyomi.com/general/locking)
- [Poiyomi animating properties](https://www.poiyomi.com/general/animating)

## Status

Early working snapshot. More features and cleanup are planned before treating this as a general release.
