# Changelog

## [1.1.0] - 2026-12-18

### Changed
- Store build numbers per platform: an Android build raises only the Android version code, an iOS build only the iOS build number, each counted from that platform's own builds; other platforms (PC) leave both untouched.

## [1.0.0] - 2026-11-26

### Added
- Versions computed from git history: X by hand, Y from the current phase, Z and N from what changed since the previous build.
- Alpha (development), beta and release channels.
- Build history in a project-owned profile asset, with a manifest (and a patch for uncommitted changes) next to every build.
- Exempt commit tags that never raise Z.
- Editor version kept at `X.Y.Z-editor`; Android and iOS build numbers raised on every build.
- Versioning for builds started outside the tool (File > Build, scripts), with Block and Off modes.
- Public API (`VersionedBuildRunner.Build`, `Preview`, `SeedHistory`) and a batch-mode entry point (`CommandLineBuild.Run`).
- Window > T2A > Build Versioning, with a status bar on top (last build, Editor version, working tree, new commits), regions for the version source and the next build, and an information panel with Changes / History / Rules / Settings tabs.
- Platform picker (PC, Android, iOS by default), kept per machine; platforms without their Build Support module show as not available.
- `Refactor` among the default exempt keywords.
- Open buttons for the output folder, each history entry's build folder, and the build just made.
- Branch, ahead/behind and an uncommitted-profile reminder in the window; build configuration per channel card; scene count; store build number for Android/iOS; output size and Clean old builds; size, build time and Unity version per history entry; counted vs left-out changed files.
