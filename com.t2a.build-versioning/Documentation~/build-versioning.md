# T2A Build Versioning — Technical Design Document

> Package `com.t2a.build-versioning`. Gives every player build a version computed from the project's history instead of typed by hand, builds it through one of three channels (alpha, beta, release), and records each build in a profile asset that lives in the project and is committed with it. Project-independent: nothing in the package refers to the project that uses it.
>
> Goals: a build always carries the right version with no hand edit, whichever way it is started; the rules are explained where they are used; the package drops into another project with only a profile asset to create.

---

## 1. Scope

Covered:
- Version format `X.Y.Z`, `X.Y.Z-alpha.N`, `X.Y.Z-beta.N`, computed at build time.
- X and Y set by a person in an Editor window: X for a very large change, Y from the current phase.
- Z and N computed from what changed since the previous build: commits, their message tags, and uncommitted changes.
- Three build channels with their own build options.
- A build history committed with the project, so every version maps back to the code it was built from.
- An Editor window to edit X and the phase, preview the next version, build, and read the history.
- Builds started outside the window (File > Build, a script, batch mode) still get the right version (section 7.3).
- The Editor's own version kept as `X.Y.Z-editor` without a hand edit (section 7.2).
- Android and iOS build numbers kept increasing without a hand edit (section 7.5).
- User documentation shipped in the package and help inside the window (section 13).

Not covered:
- CI or a build server; builds run in the local Editor.
- Uploading or distributing builds.
- Runtime code: the game reads `Application.version` as usual. A version maps back to its commit through the history, so nothing else ships in the player.
- Switching the working copy to an old version. That stays in a git client (section 9).

---

## 2. Package layout

```
Packages/com.t2a.build-versioning/
    package.json                        com.t2a.build-versioning, display name "T2A Build Versioning", unity 2021.3
    README.md                           quick start (section 13)
    CHANGELOG.md
    Documentation~/
        build-versioning.md             this document (design)
        manual.md                       user manual (section 13)
    Editor/
        T2A.BuildVersioning.Editor.asmdef   Editor only
        BuildVersioningProfile.cs           ScriptableObject type (data model, section 3)
        VersionCalculator.cs                pure version rules (section 5)
        GitClient.cs                        git process calls (section 6)
        ChangeSnapshot.cs                   what changed since a build, gathered through GitClient
        VersionedBuildRunner.cs             build flow and public build API (section 7)
        BuildGuard.cs                       IPreprocessBuildWithReport / IPostprocessBuildWithReport (section 7.3)
        EditorVersionSync.cs                keeps the Editor version at X.Y.Z-editor (section 7.2)
        CommandLineBuild.cs                 batch-mode entry point (section 7.4)
        BuildVersioningWindow.cs            Editor window (section 8)
    Tests/Editor/
        T2A.BuildVersioning.Editor.Tests.asmdef
        VersionCalculatorTests.cs
```

- Namespace `T2A.BuildVersioning`. No reference to any assembly of the host project, and no other package dependency.
- Works for any build target; nothing assumes the host project's networking, cheats or folder layout.
- The package only holds types. The project owns the one profile asset made from them (section 3) and never edits the package.
- No runtime assembly.

---

## 3. Data model — `BuildVersioningProfile`

A `ScriptableObject` type in the package. The project creates exactly one instance (`Assets > Create > T2A > Build Versioning Profile`, or the window's Create button) and commits it. In this project: `Assets/Settings/BuildVersioningProfile.asset`. The window and the build flow find it by type; more than one instance is an error shown in the window.

```
BuildVersioningProfile : ScriptableObject
    // Set by a person
    int                 major                    // X
    List<PhaseEntry>    phases
    int                 currentPhaseIndex        // Y = phases[currentPhaseIndex].minor

    // Rules
    List<string>        exemptTagKeywords        // default: TDD, GDD, Plan, Cheat, Tool, Build
    List<string>        ignoredPaths             // git pathspecs left out of change detection; the profile's own path is always added
    ChannelConfig       alpha, beta, release
    string              outputPathPattern        // default "Builds/{version}"
    OutsideBuildMode    outsideBuildMode         // default AutoVersion (section 7.3)
    bool                syncEditorVersion        // default true (section 7.2)
    bool                syncPlatformBuildNumbers // default true (section 7.5)

    // Written by the build flow
    List<BuildRecord>   history                  // oldest first

[Serializable] PhaseEntry
    string name          // "M3 — Combat & Defense Depth"
    int    minor         // Y for this phase; several phases may share one Y

[Serializable] ChannelConfig
    string       suffix                  // "alpha", "beta", "" for release
    BuildOptions options                 // alpha: Development; beta, release: None
    string[]     extraScriptingDefines   // passed per build, never written to Player Settings
    bool         allowLocalChanges       // alpha, beta: true; release: false

[Serializable] BuildRecord
    string  version              // "0.3.1-alpha.2"
    int     major, minor, patch
    Channel channel              // Alpha, Beta, Release
    int     prerelease           // N; 0 for release
    string  commit               // HEAD at build time
    string  contentFingerprint   // section 6.2
    string  localChangeHash      // section 6.2; empty when the working tree was clean
    string  builtAtUtc
    BuildTarget target
```

**Why one asset in the project.** The history must travel with the code it describes: whoever checks out a commit gets the history up to it. Keeping it out of the package keeps the package identical across projects. Git tags were rejected: they live outside the tree and are easy to forget to push.

**The profile changes the tree itself.** Every build appends a record, so the profile is always modified after a build, and committing it moves HEAD. Both would look like new changes to the next build. The profile's path is therefore always excluded from change detection (section 6.2), and commits are compared by content, not identity.

---

## 4. Version rules

Format: `X.Y.Z` for release, `X.Y.Z-alpha.N`, `X.Y.Z-beta.N`.

| Part | Raised when | Resets |
|---|---|---|
| X | A person raises it in the window | — (the person picks the phase again if needed) |
| Y | A person switches to a phase with a different Y in the window (switching between phases that share a Y changes nothing) | Z to 0 |
| Z | At least one non-exempt commit since the previous build, and the built content changed | N to 1 |
| N | Built again without a new gameplay commit, but the built content differs from that channel's previous build of this X.Y.Z | 1 when Z is raised |

N counts per channel within one X.Y.Z: `0.3.1-alpha.3` and `0.3.1-beta.1` can both exist.

### Exempt commits

A commit is exempt when the tag at the start of its subject line — the text inside a leading `[...]` — contains one of `exemptTagKeywords`, case-insensitive. Defaults: `TDD`, `GDD`, `Plan`, `Cheat`, `Tool`, `Build`. So `[TDD] …`, `[GDD & TDD] …`, `[Plan] …`, `[Cheat] …`, `[Tool] … #2: …` and `[Build] …` are exempt; `[Phase 3] …` and `[Fix] …` are not. A subject with no leading tag is not exempt. Merge commits are skipped; the commits they bring in are judged on their own.

### Channels

| Channel | Suffix | Build options | Local changes allowed |
|---|---|---|---|
| Alpha | `-alpha.N` | Development | Yes |
| Beta | `-beta.N` | None | Yes |
| Release | — | None | No: the working tree must be clean |

In this project, Development is what keeps cheats and the dev console in a build (their code is compiled only with `UNITY_EDITOR || DEVELOPMENT_BUILD`), so beta and release builds carry neither.

---

## 5. `VersionCalculator`

A static, pure function: it takes the profile's settings and history plus a `ChangeSnapshot`, and returns the next version for a channel along with the reason. No git, file or Editor calls, so every rule is covered by EditMode tests.

```
ChangeSnapshot
    string       headCommit
    string       contentFingerprint
    string       localChangeHash                 // empty = clean
    bool         lastBuildIsAncestor             // the previous record's commit is reachable from HEAD
    List<string> subjectsSinceLastBuild          // non-merge commits, previous record's commit..HEAD
    List<string> changedPaths                    // for the window only

VersionDecision Calculate(profile, channel, snapshot)
    → version, X, Y, Z, N, reason, blocked (with message)
```

Let `last` be the newest record of any channel, and `X`, `Y` the profile's current values.

1. **No history, or X or Y differ from `last`'s** → `X.Y.0`, N = 1.
2. **Gameplay change** — `snapshot.contentFingerprint ≠ last.contentFingerprint` and either `lastBuildIsAncestor` is false or some subject in `subjectsSinceLastBuild` is not exempt → Z = `last.patch + 1`, N = 1.
3. **Otherwise Z stays** at `last.patch`. Then, among records with this X.Y.Z and this channel:
   - none → N = 1;
   - the newest has the same `contentFingerprint` and `localChangeHash` → the same version again (an identical rebuild);
   - otherwise → N = highest N + 1.
4. **Released versions are closed.** If a release record exists for the resulting X.Y.Z and the content differs from it, Z is raised once more and N = 1. A release never shares its X.Y.Z with different content, and no prerelease follows its own release.
5. **Release channel:** a non-empty `localChangeHash` blocks the build. A release of an X.Y.Z already released with the same content is the same version again.

Resulting cases:

| Since the previous build | Result |
|---|---|
| X or phase changed | `X.Y.0`, N = 1 |
| A gameplay commit, content changed | Z + 1, N = 1 |
| Only exempt commits, built files changed (`[Cheat]`, `[Tool]`) | N + 1 |
| Only exempt commits, no built file changed (`[TDD]`, `[Plan]`, `[Build]`) | same version |
| No new commit, local changes differ | N + 1 |
| No new commit, no change | same version |
| The previous build's commit isn't in HEAD's history (branch switch, rebase) | Z + 1, N = 1 |

---

## 6. Git interface

### 6.1 `GitClient`

Runs `git` as a process in the project root (the folder holding `Assets`), with a timeout, and returns stdout or an error. Missing git, or a project that isn't in a repository, disables building in the window with that message. Calls used:

| Need | Command |
|---|---|
| HEAD | `git rev-parse HEAD` |
| Ancestor check | `git merge-base --is-ancestor <last> HEAD` |
| Subjects since the last build | `git log --no-merges --format=%s <last>..HEAD` |
| Committed content | `git ls-tree -r HEAD -- . <excludes>` |
| Local changes | `git diff HEAD --binary -- . <excludes>`, `git ls-files --others --exclude-standard -- . <excludes>` |
| Changed paths (window) | `git diff --name-only <last> -- . <excludes>` |

`<excludes>` is one `:(exclude)<path>` pathspec per `ignoredPaths` entry plus the profile's own path.

### 6.2 Fingerprints

- **`contentFingerprint`**: SHA-256 of the `git ls-tree -r HEAD` output with the excludes applied — every tracked file's path and blob hash in the commit. A commit that only touches the profile or ignored paths keeps the same fingerprint.
- **`localChangeHash`**: SHA-256 of the binary diff against HEAD, followed by each untracked, non-ignored file's path and content hash. Empty when both are empty.

**The version lines in Player Settings.** The tool itself writes `bundleVersion` (section 7.2) and the platform build numbers (section 7.5) into `ProjectSettings/ProjectSettings.asset`, a file that also holds real settings and can't be excluded whole. Both fingerprints therefore read that one file with those lines removed: its entry in the committed fingerprint is the hash of `git show HEAD:ProjectSettings/ProjectSettings.asset` minus the lines, and the local diff of it is taken with `git diff -I` on the same lines. Any other change in the file still counts.

Two builds have the same code exactly when both values match.

`ignoredPaths` is for files Unity rewrites without a real change (for example float-rounding noise in a material). It starts empty; the window lists the files that differ, so a surprising N + 1 shows its cause and the path can be added.

---

## 7. Build flow — `VersionedBuildRunner`

### 7.1 Steps

1. Refuse while compiling or in Play Mode.
2. Gather a `ChangeSnapshot` and run `VersionCalculator`; stop if blocked.
3. Resolve the output folder from `outputPathPattern` (`{version}`, `{channel}`, `{target}`), e.g. `Builds/0.3.1-alpha.2/`.
4. Set `PlayerSettings.bundleVersion` to the version (and the platform build numbers, section 7.5), run `BuildPipeline.BuildPlayer` with the scenes enabled in Build Settings, the active build target, the channel's `options` and `extraScriptingDefines`.
5. In a `finally`, set `bundleVersion` back to the Editor version (section 7.2), whether the build succeeded or not.
6. On success only:
   - append a `BuildRecord` to the profile and save the asset;
   - refresh the Editor version to the new record's `X.Y.Z-editor`;
   - write `build-manifest.json` into the output folder: version, channel, commit, fingerprints, time, target, Unity version;
   - when `localChangeHash` isn't empty, also write `local-changes.patch` (the same diff and untracked files), so a build with uncommitted changes can be rebuilt later.
7. A failed build records nothing.

The output folder sits under `Builds/`, already ignored by the project's `.gitignore`; only the profile and Player Settings are committed.

**Public API**, for build scripts and CI: `VersionedBuildRunner.Build(Channel channel, BuildTarget target = active, string outputPath = null)` runs the same steps and returns the decision and the `BuildReport`. `VersionedBuildRunner.Preview(Channel channel)` returns the decision without building.

### 7.2 Editor version — `EditorVersionSync`

Player Settings' `bundleVersion` is what `Application.version` returns in the Editor and in Multiplayer Play Mode. The tool keeps it at `X.Y.Z-editor`, where X.Y.Z is the newest record's, or `X.Y.0` right after X or the phase changes in the window. It is written:
- after every recorded build;
- when X or the phase changes in the window;
- on Editor load, if it differs (another machine's history arrived through a pull).

An Editor version never matches a built one (builds end in `-alpha.N`, `-beta.N` or nothing), so an Editor session can't join a build by accident, yet it still tells which version the work continues from. These writes are left out of change detection (section 6.2). `syncEditorVersion` turns it off for a project that wants Player Settings left alone.

### 7.3 Builds started elsewhere — `BuildGuard`

An `IPreprocessBuildWithReport` / `IPostprocessBuildWithReport` pair that catches every build not started by `VersionedBuildRunner` (File > Build Settings > Build, Build And Run, another script). `outsideBuildMode`:

| Mode | Behaviour |
|---|---|
| `AutoVersion` (default) | The build is versioned and recorded as if started from the window. Channel: Alpha when the build has Development set, Beta otherwise. Release is never chosen implicitly; it only comes from the window, the API or the command line |
| `Block` | The build fails with "Build through Window > T2A > Build Versioning" |
| `Off` | The tool does nothing for that build (the version in Player Settings goes out as it is) |

With the default, no path produces a build with a hand-typed or stale version.

### 7.4 Command line — `CommandLineBuild`

`Unity -batchmode -quit -projectPath <path> -executeMethod T2A.BuildVersioning.CommandLineBuild.Run -channel <alpha|beta|release> [-buildTarget <target>] [-output <path>]`. Exits non-zero when blocked or failed, and prints the version to the log, for a CI to pick up.

### 7.5 Platform build numbers

Stores reject an upload whose integer build number isn't higher than the last. With `syncPlatformBuildNumbers` on, each build sets `PlayerSettings.Android.bundleVersionCode` and `PlayerSettings.iOS.buildNumber` to the history's record count + 1, which only grows. Other targets ignore them.

### 7.6 Two machines (conflicts)

Two people building from the same history both append a record and will conflict on the profile when they merge. With a small team this is resolved by hand (keep both records, sorted by time); the window warns when the newest record's commit isn't an ancestor of HEAD.

---

## 8. Window — `Window > T2A > Build Versioning`

- **Profile:** the asset in use, or a Create button when there is none; an error when there are several.
- **Version:** X (with a confirmation before raising it), the phase dropdown and its Y.
- **Next build:** for each channel, the version it would get and the reason ("gameplay commits since 0.3.1-alpha.2", "local changes only", "identical to 0.3.1-beta.1"); Release is disabled while there are local changes.
- **Since the last build:** commit subjects with exempt ones marked, and the changed paths.
- **Build Alpha / Build Beta / Build Release** buttons.
- **History:** version, channel, commit (short), date, newest first; copy commit hash.
- **Warnings:** git missing, not a repository, history ahead of HEAD (section 7.6).
- **Help:** every field and button carries a tooltip stating its rule in one line (e.g. X: "Raise only for a very large change; resets nothing else"); a collapsible "How versions are computed" box shows the section 5 table; a Manual button opens `Documentation~/manual.md`. Each next-build reason links to the rule it came from.

---

## 9. Going back to an old version

1. Find the version in the window's history; copy its commit.
2. Check it out in a git client and reopen the Editor. The Editor isn't asked to switch commits itself: switching while Unity is open reimports assets in bulk and risks losing uncommitted work.
3. A build with local changes also needs its `local-changes.patch` applied, from that build's output folder.

---

## 10. Tests

EditMode, `VersionCalculatorTests`, on hand-made profiles and snapshots:
- First build and a phase or X change give `X.Y.0`, N = 1.
- A non-exempt subject with changed content raises Z and resets N.
- Only exempt subjects: changed content raises N; unchanged content keeps the version.
- Keyword matching: `[GDD & TDD]`, `[tool] … #2` exempt; `[Phase 3]`, `[Fix]`, no tag not exempt.
- Local changes only raise N; the same local change hash keeps the version.
- N counts per channel: the first beta after alphas of the same Z is `beta.1`.
- A non-ancestor last build raises Z.
- A released X.Y.Z with different content raises Z; release with local changes is blocked.
- Phases sharing a Y: switching between them keeps Z.
- Channel inference for outside builds: Development → Alpha, otherwise Beta.

EditMode, fingerprint helpers: removing the version lines from `ProjectSettings.asset` leaves every other line, so a version-only change keeps the fingerprint and any other setting change alters it.

Manual checks: a build round-trip through each channel; the Editor version at `X.Y.Z-editor` after a build and after a phase change; File > Build versioned and recorded (`AutoVersion`) and refused (`Block`); a batch-mode build exiting non-zero when blocked; the manifest and patch written; committing the profile and Player Settings not raising Z or N on the next build.

---

## 11. Commit convention

| Commit | Convention | Example |
|---|---|---|
| This document | `[TDD] <Tool>` | `[TDD] Build Versioning` |
| Implementation steps | `[Tool] <Tool> #N: …` | `[Tool] Build Versioning #1: Version calculator` |
| The profile after a build, committed alone | `[Build] <version>` | `[Build] 0.3.1-alpha.2` |

All three tags are exempt, so the tool's own commits never raise Z.

---

## 12. Setup in this project

1. Add the package as an embedded package (it already sits in `Packages/`); `manifest.json` needs no entry.
2. Create `Assets/Settings/BuildVersioningProfile.asset`; X = 0; phases M0…M10 with Y = their milestone number, M2.5 sharing Y = 2 with M2; current phase as in the roadmap.
3. Seed the history with one alpha record for the last hand-made version, `0.2.14-alpha.1` at the current commit, so the first computed build continues from it (`0.2.15-alpha.1` after a gameplay commit) instead of restarting at Z = 0. The Editor version then syncs itself to `0.2.14-editor`.

---

## 13. User documentation

Shipped in the package, written for someone setting it up in a new project without reading this design document.

- **`README.md`** — quick start: install (embedded package or git URL), create the profile, fill X and phases, build from the window. One screen long.
- **`Documentation~/manual.md`** — the user manual:
  - Concepts: channels, X.Y.Z.N, the profile, the history, what "exempt" means.
  - Every rule with the reason it exists and a worked example, in the order of the section 5 table.
  - Daily workflow: commit as usual, build from the window, commit the profile (`[Build] <version>`) or together with the next commit.
  - Setup for a new project, including choosing exempt keywords to match that project's commit tags and adding `ignoredPaths` for files Unity rewrites.
  - Building from scripts and CI (API, command line).
  - Going back to an old version.
  - Troubleshooting: "why did N go up?", "why did Z not go up?", git not found, a merge conflict in the profile.
- **`CHANGELOG.md`** — per package version.
- **In the window** — section 8's tooltips, rule box and Manual button.
