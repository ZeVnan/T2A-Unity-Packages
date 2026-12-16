# T2A Audio — Manual

Version 1.1.1. Namespace `T2A.Audio`. Runtime assembly `T2A.Audio`, editor assembly `T2A.Audio.Editor`.

## 1. Concepts

| Asset / type | What it is |
|---|---|
| `SoundDefinition` | One sound event: what plays, how, and how many at once. |
| `AudioLayer` | A category of events (Combat, Music, UI, ...): mixer group, volume channel, voice cap, ducking, default priority and lifetime. Stopped, paused and turned down as one. |
| `AudioChannel` | One player-facing volume slider and mute toggle, saved in PlayerPrefs under its key. Several layers can share one channel. |
| `AudioMixSettings` | The project's list of layers, the Master channel, the voice budget, the loop allocation interval and the Sound Definition name prefix. |
| `AudioOutput` | The scene component that owns the source pool and every playing instance. One per game; it survives scene loads. |
| `SoundPlayer` | The static API code calls. |
| `SoundHandle` | One play of an event. Becomes invalid when the play ends, is stopped, or loses its voice. |
| `SoundSlot` | A place that plays one 2D event at a time, with crossfade (music, one ambience bed). |
| `SoundEmitter` | A component that plays an event on enable and stops it on disable. |
| `SoundAnimationEvents` | A component that lets animation clips trigger one-shots through Animation Events. |

The mixer only routes: every volume is applied in code, so the mixer asset needs no exposed parameters.

### Volume chain

```
final = definition volume (± jitter) × handle volume × fade envelope × event volume × layer volume
        × duck × debug mute/solo × channel setting × Master (0 in background when muted there)
```

## 2. Setup

**Basic Setup sample** (`Package Manager > T2A Audio > Samples`): a mixer (Master → Music, Ambience, UI, SFX → Alerts), five `AL_` layers (Alerts ducks Music and Ambience), five `ACH_` channels, `AudioMixSettings`, a `PF_AudioRoot` prefab, four `SD_` events on generated tones, and `SampleScene` whose `AudioSampleDemo` buttons play a 2D one-shot, a 3D loop orbiting the listener, a crossfading music slot, stop by layer, the volume sliders and the overlay. Copy the assets and rename them for a new project, or follow the steps below.

1. Create an `AudioMixer` with one group per layer (any hierarchy).
2. Create the `AudioChannel` assets (`Create > T2A > Audio > Audio Channel`). Give each a unique `prefsKey`.
3. Create the `AudioLayer` assets. Assign the mixer group and channel, the voice cap (0 = no cap), the layers it ducks and the duck volume/attack/release, and the defaults new definitions take.
4. Create one `AudioMixSettings`, list every layer, assign the Master channel. The inspector reports missing groups and channels and checks Project Settings > Audio against the settings' recommended values (**Apply recommended** sets them).

Every number the package uses is a field on an asset, and the package only supplies its default. A project changes it there:

| Asset | Tunables (default) |
|---|---|
| `AudioMixSettings` | voice budget (48), loop allocation interval (0.25 s), doppler level (0), stolen-voice fade (0.03 s) and spare fade voices (8), AudioSource priority per `SoundPriority` (0 / 64 / 128 / 192), mute-in-background key and default (on), volume curve exponent (2), event log size (256), definition name prefix (`SD_`), recommended real / virtual voices and DSP buffer (64 / 512 / 1024; 0 skips that check) |
| `AudioLayer` | voice cap (0 = none), ducked layers, duck volume / attack / release (0.5 / 0.1 s / 0.6 s), default priority and lifetime |
| `AudioChannel` | PlayerPrefs key, default volume (0.8) |
| `SoundDefinition` | every per-event value in section 3 |
| `AudioDebugView` | position, width, loop rows (20) |
5. Add an `AudioOutput` to a GameObject in the first scene that loads, and put the same object (as a prefab) in any scene you open directly in the editor. A second copy destroys itself.
6. Make sure each scene has one `AudioListener`. 3D distances are measured from it.

## 3. Authoring a Sound Definition

| Field | Meaning |
|---|---|
| Layer | Category; changing it applies the layer's default priority and lifetime once. |
| Tracks | Any imported audio file or an Audio Random Container. Several tracks give variation. |
| Track order | Random, random without repeating the last one, or sequential. |
| Playback | OneShot, Loop (one track looping), or Playlist (tracks one after another, with a random gap). |
| Lifetime | Scene: stopped when the active scene changes. Persistent: keeps playing. |
| Fade in / out | Seconds. The fade-out is used when a stop call gives none. |
| Volume, jitter, pitch range | Per play. Pitch applies to plain clips only. |
| Min / max distance, rolloff | 3D only. Beyond max distance a one-shot never starts and a loop gives up its voice. |
| Priority | Low, Normal, High, Critical. Decides who is stolen; Critical and loops are never stolen. |
| Max instances | One-shots playing at once; for loops, how many of the nearest get a voice. |
| Min gap | Plays closer together than this are dropped. |

The inspector warns about a wrong name prefix, no layer, empty tracks, a loop without fade-out, and a one-track playlist, and has **Preview** / **Stop** buttons.

## 4. Playing from code

```csharp
SoundPlayer.Play(definition);                        // 2D
SoundPlayer.PlayPanned(definition, -0.5f);           // 2D, panned left
SoundPlayer.Play(definition, position);              // 3D at a point
SoundPlayer.Play(definition, transform);             // 3D following a transform
SoundPlayer.PlayOwned(definition, follow, owner, "label");  // with an owner shown in the debug tools

handle.SetVolume(0.5f, 1f);  // this play only, 1 s fade
handle.Stop();               // event's own fade-out; Stop(0) cuts
SoundPlayer.Stop(definition);
SoundPlayer.StopLayer(layer);
SoundPlayer.StopAll();
SoundPlayer.PauseLayer(layer);  SoundPlayer.ResumeLayer(layer);
SoundPlayer.SetEventVolume(definition, 0.3f, 2f);
SoundPlayer.SetLayerVolume(layer, 0.5f);
SoundPlayer.Preload(definition);   // loads clip data before the first play
```

Every `Play` records the calling file and line, shown in the overlay and monitor.

### Loops

Every loop stays registered from `Play` until it is stopped. Each `loopAllocationInterval`, loops are ranked by priority, then distance; per definition the nearest `maxInstances` within max distance get a voice, the others wait silently with their handle still valid and come back when the listener approaches. A loop must end in one of these ways:

- `handle.Stop()`, `Stop(definition)`, `StopLayer`, `StopAll`;
- its scene changes (Scene lifetime);
- its owner or followed transform is destroyed — this also logs a warning, because it usually means a missing `Stop`.

### Music and ambience: SoundSlot

```csharp
private readonly SoundSlot music = new SoundSlot("Music");
music.Set(calmMusic);     // starts
music.Set(battleMusic);   // calm fades out, battle fades in
music.Set(battleMusic);   // no-op
music.SetVolume(0.5f);    // kept for later events too
music.Stop();
```

Setting the same event again is safe every frame: it restarts only an event that ended, and an event with no tracks yet is tried once.

### Animation events

Add `SoundAnimationEvents` to the GameObject with the Animator. In the clip, add an Animation Event calling `PlaySound` and put the `SoundDefinition` in its Object field. Options: 2D or 3D, the transform 3D sounds follow (a hand or weapon bone), and the minimum clip weight — during an Animator crossfade both clips fire their events, and the weaker one is ignored. Loops are refused with a warning; use a `SoundEmitter`.

### Pause

A paused layer drops new one-shots (logged as rejected) and holds its loops where they are until resumed.

### Player settings

```csharp
AudioVolumeState.SetVolume(channel, 0.7f);
AudioVolumeState.SetMuted(channel, true);
AudioVolumeState.MuteInBackground = true;
AudioVolumeState.Save();                       // writes PlayerPrefs
AudioVolumeState.ResetToDefaults(channels);
AudioVolumeState.Changed += RefreshSliders;
```

Values are slider positions 0-1, stored as is. The mix uses `ToGain(value)` = value^`volumeCurveExponent` (default 2), so equal slider steps sound like equal loudness steps; `GetEffective` returns that gain (0 when muted).

## 5. Voice limiting

A one-shot asks for a voice in this order:

1. **Definition cap.** At `maxInstances`, a nearer play takes the farthest (then oldest) copy's voice; a farther play is dropped. A Critical event never cuts its own copy.
2. **Layer cap.** At the layer's `maxVoices`, the weakest voice of that layer is stolen if the request is stronger, otherwise the request is dropped.
3. **Budget.** At `voiceBudget`, the weakest voice overall is stolen under the same rule.

Weakest = lowest priority, then farthest, then oldest. Loops and Critical sounds are never stolen.

A stolen voice's handle ends at once, but its source fades out over `stealFadeOut` instead of cutting with a click. The pool holds `stealFadeVoices` spare sources for this; when they are all fading, a steal cuts. The overlay and monitor show these as "fading", outside the budget.

## 6. Debugging

| Tool | Where | Shows / does |
|---|---|---|
| Overlay | `AudioDebugView` on the root; toggle `AudioDebugView.Visible` | Budget, steals/rejects per second, voices per layer, every loop with its owner or caller |
| Audio Monitor | `Window > T2A > Audio Monitor` (Play Mode) | Budget bar; per layer voices/cap, volume, duck, paused, **debug mute** and **solo**; live instances (state, distance, volume, owner, ping, stop); filtered event log (play, steal with victim, reject with reason, stop, virtualize/realize) |
| Gizmos | Scene view | Min/max distance spheres; green = has a voice, grey = waiting |
| `AudioCheats` | Call from your console | `ToggleOverlay`, `Status`, `Loops`, `Mute(layer \| all \| none)`, `Solo(layer \| none)`, `StopAll`, `LayerNames` for autocomplete. Layers are matched by asset name, case-insensitive. Each returns a line to print. |
| Validate | `Tools > T2A > Audio > Validate Sound Definitions` | Every definition, the settings and Project Settings > Audio, logged as warnings |

Debug mute and solo are separate from the player's settings and from `SetLayerVolume`.

## 7. Extending

| Type | Override |
|---|---|
| `AudioOutput` | `Awake`, `OnDestroy`, `Update` (call base), `OnSoundStarted`, `OnSoundEnded` — e.g. a project subclass holding enum-to-layer bindings, or metrics. |
| `SoundDefinition` | `NextVolume`, `NextPitch`, `NextPlaylistGap`, `OnValidate` — e.g. pitch driven by game state. |
| `SoundSlot` | `Set`, `Stop` — e.g. stingers or a cooldown between changes. |
| `SoundEmitter` | `OnEnable`, `OnDisable`, `Play`, `Stop`. |
| `AudioDebugView` | `OnGUI`; the static `AppendStatus`, `AppendLoops`, `OwnerLabel` build the same text for your own UI. |

Read-only monitoring data for custom tools: `AudioOutput.Current` → `Instances`, `EventLog`, `FreeVoiceCount`, `StealsPerSecond`, `RejectsPerSecond`, `GetLayerVolume`, `GetLayerDuck`, `IsLayerPaused`, `ListenerPosition`, `Settings`.

### Recommended project wrapper

Keep game vocabulary out of the package: a project assembly can define its own layer and channel enums, a subclass of `AudioOutput` that binds each enum value to its asset, and a static facade with enum overloads (`StopLayer(MyLayer.Combat)`, `SetVolume(MyChannel.Music, 0.5f)`), while events still play through `SoundPlayer`.

### Enter Play Mode without Domain Reload

Every static (`AudioOutput.Current`, the volume cache, the overlay toggle, the missing-root warning) resets at the start of each Play session, so the package works with Domain Reload turned off.

## 8. Networked games

The package is local only: each peer plays its own sounds. Trigger sounds from replicated state or events on every peer, and skip them on a dedicated server or a headless build (no `AudioOutput` there simply means every call is skipped, with one warning).

## 9. Tests

`T2A.Audio.Editor.Tests` (edit mode: voice limiting, track order) and `T2A.Audio.Tests` (play mode: one-shots, caps, stolen-voice fade, virtual loops, stop by layer, scene lifetime, orphaned loops, animation events, pause, ducking, slots, volume curve). For a package installed from git, add `"testables": ["com.t2a.audio"]` to the project manifest to see them in the Test Runner.
