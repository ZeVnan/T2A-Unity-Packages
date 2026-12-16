# T2A Unity Packages

Unity packages by T2A, one folder per package. Each package has its own version, changelog and manual.

| Package | Folder | Purpose |
|---|---|---|
| T2A Audio | [`com.t2a.audio`](com.t2a.audio) | Sound events as assets on Unity's built-in audio: voice limiting, virtual loops, ducking, player volume settings, debug tools |
| T2A Build Versioning | [`com.t2a.build-versioning`](com.t2a.build-versioning) | Every player build's version computed from git history, with alpha / beta / release channels |

## Install

Add a package to your project's `Packages/manifest.json`, pinned to a release tag:

```json
"com.t2a.audio": "https://github.com/ZeVnan/T2A-Unity-Packages.git?path=/com.t2a.audio#com.t2a.audio/1.1.1",
"com.t2a.build-versioning": "https://github.com/ZeVnan/T2A-Unity-Packages.git?path=/com.t2a.build-versioning#com.t2a.build-versioning/1.0.0"
```

To see a package's tests in the Test Runner, add it to `"testables"` in the same manifest.

## Developing a package against a project

1. Point the project at your local clone while working: `"com.t2a.audio": "file:<relative path to this repo>/com.t2a.audio"`. Never commit that line in the project.
2. When done: raise `version` in the package's `package.json`, add a `CHANGELOG.md` entry, commit, and tag `<package name>/<version>` (e.g. `com.t2a.audio/1.0.1`).
3. Push the commit and the tag, then set the project's manifest back to the git URL with the new tag.
