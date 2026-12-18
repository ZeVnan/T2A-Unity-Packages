using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // The project's single versioning profile: the rules a person sets (X, phases, channels) and the history the build
    // flow appends to. Lives in the host project and is committed with it; the package only provides the type.
    [CreateAssetMenu(fileName = "BuildVersioningProfile", menuName = "T2A/Build Versioning Profile")]
    public class BuildVersioningProfile : ScriptableObject
    {
        private const string FindFilter = "t:" + nameof(BuildVersioningProfile);

        #region Set by a person

        [SerializeField, Min(0), Tooltip("X. Raise only for a very large change; Y and Z follow from the phase and the history.")]
        private int major;

        [SerializeField, Tooltip("Each phase maps to a Y. Several phases may share one Y.")]
        private List<PhaseEntry> phases = new() { new PhaseEntry("Phase 0", 0) };

        [SerializeField, Tooltip("The phase the next build belongs to. Switching to a phase with another Y restarts Z at 0.")]
        private int currentPhaseIndex;

        #endregion

        #region Rules

        [SerializeField, Tooltip("A commit whose leading [tag] contains one of these words (case-insensitive) never raises Z.")]
        private List<string> exemptTagKeywords = new() { "TDD", "GDD", "Plan", "Cheat", "Tool", "Refactor", "Build" };

        [SerializeField, Tooltip("Git pathspecs left out of change detection, for files Unity rewrites without a real change. This profile is always left out.")]
        private List<string> ignoredPaths = new();

        [SerializeField, Tooltip("Platforms the window offers. One whose Build Support module isn't installed shows as not available.")]
        private List<BuildPlatformEntry> platforms = new()
        {
            new BuildPlatformEntry("PC (Windows)", BuildTarget.StandaloneWindows64),
            new BuildPlatformEntry("Android", BuildTarget.Android),
            new BuildPlatformEntry("iOS", BuildTarget.iOS),
        };

        [SerializeField]
        private ChannelConfig alpha = new("alpha", BuildOptions.Development, allowLocalChanges: true);

        [SerializeField]
        private ChannelConfig beta = new("beta", BuildOptions.None, allowLocalChanges: true);

        [SerializeField]
        private ChannelConfig release = new("", BuildOptions.None, allowLocalChanges: false);

        [SerializeField, Tooltip("Relative to the project root. Tokens: {version}, {channel}, {target}.")]
        private string outputPathPattern = "Builds/{version}/{target}";

        [SerializeField, Min(1), Tooltip("Clean old builds keeps this many most recent build folders per channel and deletes the older ones.")]
        private int keepBuildsPerChannel = 3;

        [SerializeField, Tooltip("AutoVersion: builds started elsewhere are versioned too (Development = alpha, else beta). Block: they fail. Off: left alone.")]
        private OutsideBuildMode outsideBuildMode = OutsideBuildMode.AutoVersion;

        [SerializeField, Tooltip("Keep Player Settings' version at X.Y.Z-editor between builds.")]
        private bool syncEditorVersion = true;

        [SerializeField, Tooltip("An Android build raises the Android version code, an iOS build the iOS build number; other platforms touch neither.")]
        private bool syncPlatformBuildNumbers = true;

        #endregion

        #region Written by the build flow

        [SerializeField]
        private List<BuildRecord> history = new();

        #endregion

        public int Major => major;
        public IReadOnlyList<PhaseEntry> Phases => phases;
        public int CurrentPhaseIndex => Mathf.Clamp(currentPhaseIndex, 0, Mathf.Max(0, phases.Count - 1));
        public PhaseEntry CurrentPhase => phases.Count > 0 ? phases[CurrentPhaseIndex] : null;
        public int Minor => CurrentPhase?.minor ?? 0;
        public IReadOnlyList<string> ExemptTagKeywords => exemptTagKeywords;
        public IReadOnlyList<string> IgnoredPaths => ignoredPaths;
        public IReadOnlyList<BuildPlatformEntry> Platforms => platforms;
        public string OutputPathPattern => outputPathPattern;
        public OutsideBuildMode OutsideBuildMode => outsideBuildMode;
        public int KeepBuildsPerChannel => Mathf.Max(1, keepBuildsPerChannel);
        public bool SyncEditorVersion => syncEditorVersion;
        public bool SyncPlatformBuildNumbers => syncPlatformBuildNumbers;
        public IReadOnlyList<BuildRecord> History => history;
        public BuildRecord LastRecord => history.Count > 0 ? history[history.Count - 1] : null;

        // That platform's recorded builds + 1, so each store's number only grows and never moves with other platforms.
        public int GetNextStoreBuildNumber(BuildTarget target)
        {
            string targetName = target.ToString();
            int count = 0;
            foreach (BuildRecord record in history)
            {
                if (record.target == targetName)
                {
                    count++;
                }
            }
            return count + 1;
        }

        public ChannelConfig GetChannel(BuildChannel channel) => channel switch
        {
            BuildChannel.Alpha => alpha,
            BuildChannel.Beta => beta,
            _ => release,
        };

        // X.Y.Z-editor: the highest Z built for the current X.Y, or X.Y.0 when none is built yet.
        public string EditorVersion
        {
            get
            {
                int patch = 0;
                foreach (BuildRecord record in history)
                {
                    if (record.major == major && record.minor == Minor)
                    {
                        patch = Mathf.Max(patch, record.patch);
                    }
                }
                return new BuildVersion(major, Minor, patch, BuildChannel.Release, 0).EditorLabel;
            }
        }

        #region Edits

        internal void SetMajor(int value) => major = Mathf.Max(0, value);

        internal void SetCurrentPhase(int index) => currentPhaseIndex = Mathf.Clamp(index, 0, Mathf.Max(0, phases.Count - 1));

        internal void AppendRecord(BuildRecord record) => history.Add(record);

        internal void Save()
        {
            EditorUtility.SetDirty(this);
            AssetDatabase.SaveAssetIfDirty(this);
        }

        #endregion

        #region Lookup

        // Exactly one profile per project; error explains why none is returned.
        public static BuildVersioningProfile Find(out string error)
        {
            string[] guids = AssetDatabase.FindAssets(FindFilter);
            if (guids.Length == 0)
            {
                error = "No Build Versioning Profile in the project. Create one from Window > T2A > Build Versioning.";
                return null;
            }
            if (guids.Length > 1)
            {
                error = $"{guids.Length} Build Versioning Profiles found; keep exactly one.";
                return null;
            }

            error = null;
            return AssetDatabase.LoadAssetAtPath<BuildVersioningProfile>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }

        #endregion
    }
}
