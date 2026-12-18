# T2A Build Versioning — User Manual

This manual is for anyone setting the package up or building with it.

---

## 1. What it does

- Every player build gets a version **computed** from the project's git history. Nobody types a version.
- Builds go through one of three **channels**: alpha, beta, release.
- Every build is **recorded** in a profile asset that lives in your project and is committed with it, so any version maps back to the exact code it was built from.

## 2. Concepts

### 2.1 Version format

```
X.Y.Z            release
X.Y.Z-beta.N     beta
X.Y.Z-alpha.N    alpha
```

| Part | Meaning | Who sets it |
|---|---|---|
| **X** (major) | A very large change | You, in the window |
| **Y** (minor) | The current phase | You, by picking the phase in the window |
| **Z** (patch) | Gameplay changes since the previous build | Computed |
| **N** | Rebuilds of the same gameplay state: tool or cheat changes, quick uncommitted fixes | Computed, per channel |

### 2.2 Channels

| Channel | Use it for | Development build | Uncommitted changes |
|---|---|---|---|
| **Alpha** | Your own testing | Yes (in most projects: cheats and debug tools included) | Allowed |
| **Beta** | Beta testers, or a real cheat-free test before release | No | Allowed |
| **Release** | The official build | No | Not allowed: commit first |

Channels never share a version: `0.3.1-alpha.2`, `0.3.1-beta.1` and `0.3.1` are three different builds.

### 2.3 The profile

One `BuildVersioningProfile` asset per project, committed with it. It holds:
- what you set: X, the phases, the current phase, the channel options, the exempt keywords, the ignored paths;
- what the tool writes: the build history.

The package itself is never edited; everything project-specific is in the profile.

### 2.4 Exempt commits

Some commits never change gameplay: design documents, plans, tools, cheats. A commit is **exempt** when the tag at the start of its message — the text inside a leading `[...]` — contains one of the profile's `exemptTagKeywords` (case-insensitive).

Default keywords: `TDD`, `GDD`, `Plan`, `Cheat`, `Tool`, `Refactor`, `Build`.

| Commit message | Exempt? |
|---|---|
| `[TDD] Build Versioning` | Yes |
| `[GDD & TDD] Tutorial` | Yes |
| `[Tool] Build Versioning #2: window` | Yes |
| `[Phase 3] Towers #1` | No |
| `[Fix] Gather bug` | No |
| `Fix [TDD] typo` (tag not at the start) | No |
| `Quick fix` (no tag) | No |

Exempt commits can still change the build (a cheat changes code): then N goes up instead of Z (rule 3 below).

## 3. The rules

The tool compares the build you're about to make with the **previous build** in the history. "Built content" means every tracked file except the profile, your `ignoredPaths`, and the version lines the tool writes into Player Settings.

| # | Since the previous build | Result | Why |
|---|---|---|---|
| 1 | You raised X, or switched to a phase with another Y | `X.Y.0`, N = 1 (or the next free Z if this X.Y was built before) | A new phase starts its own patch count |
| 2 | At least one non-exempt commit, and the built content changed | Z + 1, N = 1 | Gameplay changed: a new patch |
| 3 | Only exempt commits, and the built content changed | N + 1 | The game didn't change, but the build did (tools, cheats): it still needs its own version, so two different builds never share one |
| 4 | No new commit, uncommitted changes differ from that channel's previous build | N + 1 | A quick fix to test again |
| 5 | Nothing in the built content changed | Same version | An identical rebuild is the same build |
| 6 | The previous build's commit isn't in your history (branch switch, rebase) | Z + 1, N = 1 | The tool can't tell what changed, so it plays safe |
| 7 | This X.Y.Z was already released and the content differs | Z + 1, N = 1 | A released version is final |

Notes:
- **N counts per channel.** The first beta after `0.3.1-alpha.3` is `0.3.1-beta.1`.
- **Z doesn't care how many commits.** Ten gameplay commits between two builds raise Z by one.
- **Switching between phases that share a Y changes nothing.**
- **Release needs a clean working tree.** Commit or discard changes first.

### Worked example (phase M3, Y = 3)

| You do | Version |
|---|---|
| Commit `[Phase 3] Cannons`, build alpha | `0.3.1-alpha.1` |
| Fix a typo without committing, build alpha | `0.3.1-alpha.2` |
| Commit `[Cheat] spawn cannon`, build alpha | `0.3.1-alpha.3` |
| Commit `[TDD] Cannon notes`, build alpha | `0.3.1-alpha.3` (nothing built changed) |
| Build beta | `0.3.1-beta.1` |
| Commit `[Phase 3] Ballista` + `[Fix] aim`, build alpha | `0.3.2-alpha.1` |
| Build release (clean tree) | `0.3.2` |
| Switch the phase to M4 (Y = 4), build alpha | `0.4.0-alpha.1` |

## 4. Setting up a project

1. **Install** the package (embedded in `Packages/`, or by git URL). Git must be on PATH; the project must be in a git repository.
2. Open **Window > T2A > Build Versioning** → **Create Profile**. `Assets/Settings/BuildVersioningProfile.asset` is a good place. Commit it.
3. In the **Settings** tab:
   - **Phases**: one entry per phase, each with its Y. Phases may share a Y (e.g. a half-milestone between two).
   - **Exempt Tag Keywords**: match your team's commit tags. If your team doesn't tag commits, leave the defaults; untagged commits always count as gameplay.
   - **Ignored Paths**: leave empty at first. Add a path only when the window shows a file in "Changed files" that Unity rewrote without a real change (see Troubleshooting).
   - **Channels**: alpha is a Development build by default; add `extraScriptingDefines` if your project gates features with its own symbols.
   - **Platforms**: the platforms you build for (default: PC (Windows), Android, iOS). Add or remove entries to match the project.
   - **Output Path Pattern**: where builds go, relative to the project root (`{version}`, `{channel}`, `{target}`). Keep it in a git-ignored folder such as `Builds/`.
4. Pick the **current phase** at the top of the window.
5. If you already shipped builds with hand-typed versions, use **Start history** with the last one (e.g. `0.2.14-alpha.1`). Otherwise skip it; the first build is `X.Y.0`.
6. Commit the profile and `ProjectSettings/ProjectSettings.asset` (its version line now reads `X.Y.Z-editor`).

## 5. Daily workflow

1. Work and commit as usual, with your usual commit tags.
2. Open the window. The **status bar** at the top shows the branch (and whether it's behind its remote), the last build, the Editor version, whether the working tree is clean, and how many commits came since. Warnings under it tell you to pull first, or to commit the profile; **Version source** holds X, the phase and the platform; **Next build** shows each channel's version and the reason. The information panel's **Changes** tab lists the commits since the previous build, marked *exempt* or *counts*; its other tabs are **History**, **Rules** and **Settings**.
3. Pick the **Platform**, then press **Build** on the channel's card. When it finishes, **Open folder** in the dialog opens the build; later, each build's **Open** button in the **History** tab does the same, and **Open** next to **Output** opens the folder all builds go under. The build lands in the output folder with a `build-manifest.json` (and `local-changes.patch` when you built with uncommitted changes).
4. Commit the profile: alone as `[Build] <version>`, or together with your next commit. `[Build]` is exempt, so it never raises Z. Until you do, the window reminds you, with a button that copies the message.

### Reading the window

- **Branch tile**: `main @2f9cba70 · ahead 1 · behind 0`. Behind means the remote has commits you don't — pull before building, since another machine may already have recorded versions. Counts are as of your last fetch; the window never fetches by itself.
- **Card's grey line**: what the build will be — `Development · Mono` for alpha (debug code and, in most projects, cheats included), `Non-development · IL2CPP` and so on.
- **Scenes**: how many scenes Build Settings will include; hover for the list.
- **Output**: where builds go and how much space they take. **Clean old builds…** deletes old build folders, keeping the newest few per channel (Settings > Keep Builds Per Channel); the history keeps their records.
- **History**: size and build time per build; a version in orange was built with another Unity version.
- **Changes**: files that count, and files left out. A file in *left out* that you expected to count, or a file in *count* that Unity rewrote by itself, tells you what to change in Ignored Paths.

### Platforms

The Platform dropdown lists the profile's platforms. One whose Build Support module isn't installed shows as **not available** — install it through Unity Hub. Your pick is remembered on your machine only, so teammates can build different platforms without touching the repository. Building a platform other than the Editor's active one switches the Editor to it first (assets reimport the first time).

### The Editor's version

Between builds, Player Settings' version is kept at `X.Y.Z-editor` (the highest Z built in the current phase). It's what `Application.version` returns in Play Mode, and it never equals a real build's version — useful when your game refuses to connect to a different version. Turn it off with `syncEditorVersion` if you want Player Settings left alone.

### Mobile build numbers

With `syncPlatformBuildNumbers` on, an Android build sets the Android version code and an iOS build sets the iOS build number, each to that platform's count of recorded builds + 1, so each only grows and its store accepts every upload. A build for any other platform (PC included) leaves both alone, and Android and iOS never move each other's number.

## 6. Builds started elsewhere

`outsideBuildMode` decides what happens to a build not started from the window (File > Build, Build And Run, another script):

| Mode | What happens |
|---|---|
| **AutoVersion** (default) | Versioned and recorded like a window build. Development → alpha, otherwise beta. Release only comes from the window, the API or the command line. |
| **Block** | The build fails with a message pointing to the window. |
| **Off** | Left alone: the build ships whatever version is in Player Settings. |

## 7. Scripts and CI

```csharp
using T2A.BuildVersioning;

VersionDecision next = VersionedBuildRunner.Preview(BuildChannel.Beta);   // version + reason, no build
VersionedBuildRunner.Result result = VersionedBuildRunner.Build(BuildChannel.Beta);
VersionedBuildRunner.Result custom = VersionedBuildRunner.Build(BuildChannel.Release, BuildTarget.StandaloneWindows64, "Builds/Release/Game.exe");
```

Command line:

```
Unity -batchmode -quit -projectPath <path>
      -executeMethod T2A.BuildVersioning.CommandLineBuild.Run
      -channel <alpha|beta|release> [-buildTarget <target>] [-output <path>]
```

The log prints `[T2A.BuildVersioning] Version: <version>`. The exit code is 0 on success, 1 when the build is blocked or fails, 2 for a bad `-channel`. A CI should commit the profile afterwards, or push it back as a `[Build] <version>` commit.

## 8. Going back to an old version

1. In the window's **History** tab, find the version and press **Copy** to copy its commit hash.
2. Check that commit out with your git client, then reopen Unity. (The window doesn't switch commits itself: doing it with Unity open reimports everything and risks losing uncommitted work.)
3. If that build was made with uncommitted changes, apply `local-changes.patch` from its build folder (`git apply local-changes.patch`) and copy back anything in `local-changes-untracked/`.

## 9. Troubleshooting

**Why did N go up when I didn't change anything?**
Open "Changed files" in the window. If Unity rewrote a file on its own (a material saved with float rounding, a settings file touched on load), add its path or a pattern to `ignoredPaths` (`Assets/Art/*.mat`).

**Why didn't Z go up after my commit?**
The commit is exempt (its tag contains an exempt keyword), or it changed only ignored files. The window's "Since …" list marks each commit *exempt* or *counts*.

**Z went up after I only switched branches.**
The previous build's commit isn't in the new branch's history (rule 6). Expected.

**"git could not be started" / "isn't inside a git repository".**
Install git and make sure `git` runs in a terminal; reopen Unity so it picks up PATH. The project folder must be inside a repository.

**A platform says "not available".**
Its Build Support module isn't installed in this Unity version. Add it from Unity Hub (Installs → your version → Add modules).

**Release is disabled.**
You have uncommitted changes. Commit or discard them.

**Merge conflict in the profile.**
Two people built from the same history. Keep both sides' history records, in time order, and keep the rest of the profile as one side had it.

**"N Build Versioning Profiles found".**
Keep exactly one profile asset in the project.
