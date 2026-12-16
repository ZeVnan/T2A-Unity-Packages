# Changelog

## [1.1.1] - 2026-12-16

### Fixed
- `SoundSlot.Set` no longer retries an event that has no tracks on every call; it is tried once until another event is set. A bed or music slot driven each frame with an empty definition used to fill the event log with rejects.

## [1.1.0] - 2026-12-15

### Changed
- Renamed `AudioOutputView` to `AudioOutput`: it owns the source pool and every playing instance, not a view. Subclasses and `AudioOutputView.Current` calls need the new name; scene and prefab references keep working (same script GUID).

## [1.0.0] - 2026-12-14

### Added
- Sound Definition assets: tracks (any audio file or Audio Random Container), one-shot / loop / playlist, track order, fades, volume and pitch range, 3D distances, priority, instance cap, minimum gap, scene or persistent lifetime.
- Audio Layer and Audio Channel assets: mixer group, voice cap, ducking and defaults per layer; a saved volume and mute per channel.
- `SoundPlayer` static API: 2D, panned and 3D play (at a point or following a transform), stop by handle, event, layer or everything, pause and resume per layer, runtime volume per handle, event and layer.
- Voice limiting on one source pool: per-event cap, per-layer cap and global budget, with priority and distance stealing; a stolen voice fades out briefly instead of clicking.
- Registered loops that go virtual when out of range or over their cap, and start at a random offset.
- `SoundSlot` for one-event-at-a-time places such as music, with crossfade.
- `SoundEmitter` component; loops stop when their owner is destroyed, with a warning.
- `SoundAnimationEvents` component: one-shots from Animation Events, ignoring the weaker clip of a crossfade.
- Player volume settings (`AudioVolumeState`) with a loudness curve on the sliders, and mute in background.
- Debug tools: `AudioDebugView` overlay, `Window > T2A > Audio Monitor` (budget, layers with debug mute/solo, live instances, event log), `AudioCheats` backend for an in-game console, Scene view gizmos.
- Validation: Sound Definition and Audio Mix Settings inspectors, `Tools > T2A > Audio > Validate Sound Definitions`, and a Project Settings > Audio check with one-click recommended values.
- Extension points: `AudioOutputView`, `SoundDefinition`, `SoundSlot`, `SoundEmitter`, `SoundAnimationEvents` and `AudioDebugView` can be derived.
- Basic Setup sample: mixer, layers, channels, settings, root prefab, example events and a demo scene.
- Works with Enter Play Mode Options that skip Domain Reload.
- Edit mode and play mode tests.
