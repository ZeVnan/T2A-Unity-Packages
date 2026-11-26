# T2A Build Versioning

Every player build gets its version from your git history — never typed by hand — and is recorded in a profile asset committed with your project.

```
X.Y.Z            release
X.Y.Z-beta.N     non-development build for beta / cheat-free testing
X.Y.Z-alpha.N    development build for your own testing
```

## Quick start

1. **Install.** Copy the `com.t2a.build-versioning` folder into your project's `Packages/` folder (embedded package), or add it by git URL in the Package Manager. Git must be installed and on PATH, and the project must be inside a git repository.
2. **Create the profile.** `Window > T2A > Build Versioning` → **Create Profile** (suggested: `Assets/Settings/BuildVersioningProfile.asset`). Commit it with your project.
3. **Describe your project.** In the window's **Settings** tab: list your phases (each with a Y), and the commit tags that should never raise Z (`exemptTagKeywords`). Pick the current phase at the top.
4. **Already shipped builds by hand?** Use **Start history** with your last version (e.g. `0.2.14-alpha.1`), so the next build continues from it.
5. **Build**: pick the **Platform** (PC, Android, iOS — "not available" when its module isn't installed), then press **Build** on the Alpha, Beta or Release card. The version is computed, written into the build, and recorded. Commit the profile afterwards (`[Build] <version>`, or with your next commit).

That's it: File > Build and build scripts are versioned too (see the manual), and Player Settings' version stays at `X.Y.Z-editor` between builds.

## The rules in one table

| Since the previous build | Result |
|---|---|
| You raised X or switched to a phase with another Y | `X.Y.0` |
| A non-exempt commit changed the built content | Z + 1, N = 1 |
| Only exempt commits changed the built content | N + 1 |
| No new commit, uncommitted changes differ | N + 1 |
| Nothing in the built content changed | same version |

Full explanation, workflow, CI usage and troubleshooting: [`Documentation~/manual.md`](Documentation~/manual.md).
