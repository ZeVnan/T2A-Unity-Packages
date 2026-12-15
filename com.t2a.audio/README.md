# T2A Audio

Version 1.0.0 (see [CHANGELOG](CHANGELOG.md)). Unity 6000.0 or newer, built-in audio only.

Sound events are assets, and code anywhere plays or stops them through one static API. Every voice goes through one fixed pool with a budget, so a busy scene never gets louder or muddier than you allow.

```csharp
SoundPlayer.Play(swordHit, transform.position);          // 3D one-shot
SoundHandle loop = SoundPlayer.Play(fireLoop, transform); // 3D loop that follows a transform
loop.Stop();                                              // fades out with the event's own fade
SoundPlayer.StopLayer(combatLayer);                       // stop one category, leave the rest
musicSlot.Set(battleMusic);                               // crossfade in a SoundSlot
```

## Quick start

1. **Install.** Copy the `com.t2a.audio` folder into your project's `Packages/` folder (embedded package), or add it by git URL in the Package Manager.
   To try it first: `Package Manager > T2A Audio > Samples > Basic Setup > Import`, open its `SampleScene` and press Play. The sample's assets are a ready-made starting point to copy.
2. **Create the data.** Use `Create > T2A > Audio > ...`:
   - one **Audio Channel** per volume slider (Master, Music, SFX, ...);
   - one **Audio Layer** per sound category, with its mixer group, channel, voice cap and the layers it ducks;
   - one **Audio Mix Settings** that lists the layers and the Master channel.
3. **Add the root.** Put an `AudioOutputView` (or your own subclass) on a GameObject in your first scene and assign the settings. It survives scene loads. Add an `AudioDebugView` next to it for the on-screen overlay.
4. **Author events.** Create a **Sound Definition** per event: its layer, its tracks (any audio file or Audio Random Container), one-shot / loop / playlist, fades, volume and pitch range, 3D distances, priority and instance cap.
5. **Play.** Call `SoundPlayer` from code, put a `SoundEmitter` on an object, or add `SoundAnimationEvents` and trigger one-shots from Animation Events.
6. **Check.** `Tools > T2A > Audio > Validate Sound Definitions`; at runtime `Window > T2A > Audio Monitor`.

## What it handles for you

| Problem | What happens |
|---|---|
| The same sound fired 30 times at once | A per-event cap: a nearer play takes the farthest copy's voice, a farther one is dropped |
| One category drowning the others | A per-layer cap, then a global budget; the weakest one-shot is stolen (with a short fade, no click), loops and Critical sounds never are |
| Many loops in the world | Each loop stays registered; only the nearest few get a real voice, the others wait silently with their handle still valid |
| Loops left playing | Loops stop with their scene (unless Persistent), with their owner, or through `StopLayer` / `StopAll` |
| Alerts hard to hear | A layer can duck other layers while it plays |
| Player settings | Per-channel volume and mute in PlayerPrefs, sliders on a loudness curve, and mute in background |

Full guide, API, extension points and debugging: [`Documentation~/manual.md`](Documentation~/manual.md).
