using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace T2A.BuildVersioning
{
    // Window > T2A > Build Versioning. A status bar across the top (where things stand), then a left column (40%) with what
    // you choose (Version source) and the result (Next build), and an information panel (60%) filling the rest, with tabs
    // for the changes since the previous build, the history, the rules and the settings. Narrow windows stack the columns.
    // Git is only queried on Refresh, never per repaint.
    public class BuildVersioningWindow : EditorWindow
    {
        private const string ManualPath = "Packages/com.t2a.build-versioning/Documentation~/manual.md";
        private const string DefaultProfilePath = "Assets/Settings/BuildVersioningProfile.asset";
        private const float WideLayoutWidth = 760f;
        private const float CardRowWidth = 330f;
        private const float LeftColumnShare = 0.4f;
        private static readonly BuildChannel[] Channels = { BuildChannel.Alpha, BuildChannel.Beta, BuildChannel.Release };

        private enum Tab
        {
            Changes,
            History,
            Rules,
            Settings,
        }

        private BuildVersioningProfile profile;
        private string profileError;
        private string gitError;
        private ChangeSnapshot snapshot;
        private string snapshotError;
        private readonly Dictionary<BuildChannel, VersionDecision> decisions = new();
        private SerializedObject serializedProfile;

        private Tab tab;
        private Vector2 tabScroll;
        private Vector2 narrowScroll;
        private bool showChangedPaths;
        private bool showIgnoredPaths;
        private string seedVersionText = "0.1.0-alpha.1";
        private int pendingMajor = -1;

        private GUIStyle versionStyle;
        private GUIStyle cardTitleStyle;
        private GUIStyle tileValueStyle;
        private GUIStyle rulesTermStyle;
        private GUIStyle rulesTextStyle;

        // Read on Refresh: walking the output folder per repaint would be slow.
        private long outputRootSize;
        private List<BuildCleaner.Candidate> cleanupPlan = new();

        [MenuItem("Window/T2A/Build Versioning")]
        public static void Open()
        {
            var window = GetWindow<BuildVersioningWindow>("Build Versioning");
            window.minSize = new Vector2(440, 360);
        }

        private void OnEnable() => Refresh();

        private void OnFocus() => Refresh();

        #region Data

        private void Refresh()
        {
            profile = BuildVersioningProfile.Find(out profileError);
            serializedProfile = profile != null ? new SerializedObject(profile) : null;
            snapshot = null;
            snapshotError = null;
            decisions.Clear();
            pendingMajor = profile != null ? profile.Major : -1;
            outputRootSize = profile != null ? BuildCleaner.SizeOf(VersionedBuildRunner.OutputRoot(profile)) : 0;
            cleanupPlan = profile != null ? BuildCleaner.PlanCleanup(profile) : new List<BuildCleaner.Candidate>();

            if (profile == null || !GitClient.IsAvailable(out gitError))
            {
                return;
            }
            gitError = null;

            try
            {
                snapshot = ChangeDetector.Capture(profile);
                foreach (BuildChannel channel in Channels)
                {
                    decisions[channel] = VersionCalculator.Calculate(profile, channel, snapshot);
                }
            }
            catch (Exception exception)
            {
                snapshotError = exception.Message;
            }
            Repaint();
        }

        // Git and the decisions change outside the current repaint, so IMGUI's layout stays consistent.
        private void QueueRefresh()
        {
            EditorApplication.delayCall -= Refresh;
            EditorApplication.delayCall += Refresh;
        }

        #endregion

        #region Layout

        private void OnGUI()
        {
            CreateStyles();
            DrawToolbar();

            if (profile == null)
            {
                DrawMissingProfile();
                return;
            }
            if (!string.IsNullOrEmpty(gitError))
            {
                EditorGUILayout.HelpBox(gitError + " Building is disabled.", MessageType.Error);
            }
            if (!string.IsNullOrEmpty(snapshotError))
            {
                EditorGUILayout.HelpBox(snapshotError, MessageType.Error);
            }
            DrawStatusBar();

            if (position.width >= WideLayoutWidth)
            {
                float leftWidth = Mathf.Max(340f, position.width * LeftColumnShare);
                EditorGUILayout.BeginHorizontal();

                // Fixed width, no scroll view: widths inside are computed from it, never measured, so nothing can grow it.
                EditorGUILayout.BeginVertical(GUILayout.Width(leftWidth), GUILayout.ExpandHeight(true));
                DrawBuildPanel(leftWidth);
                EditorGUILayout.EndVertical();

                EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                DrawTabs(scrollTab: true);
                EditorGUILayout.EndVertical();

                EditorGUILayout.EndHorizontal();
            }
            else
            {
                // Leaves room for the vertical scrollbar, which appears once the stacked content outgrows the window.
                narrowScroll = EditorGUILayout.BeginScrollView(narrowScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
                DrawBuildPanel(position.width - GUI.skin.verticalScrollbar.fixedWidth - 2f);
                DrawTabs(scrollTab: false);
                EditorGUILayout.EndScrollView();
            }
        }

        private void CreateStyles()
        {
            versionStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 15, alignment = TextAnchor.MiddleCenter };
            cardTitleStyle ??= new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter };
            tileValueStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
        }

        private void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            if (GUILayout.Button(new GUIContent("Refresh", "Read git and recompute every channel's next version."), EditorStyles.toolbarButton, GUILayout.Width(60)))
            {
                QueueRefresh();
            }
            if (profile != null && GUILayout.Button(new GUIContent("Profile", "Select the profile asset."), EditorStyles.toolbarButton, GUILayout.Width(55)))
            {
                Selection.activeObject = profile;
                EditorGUIUtility.PingObject(profile);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent("Manual", "Open the user manual."), EditorStyles.toolbarButton, GUILayout.Width(55)))
            {
                EditorUtility.OpenWithDefaultApp(Path.GetFullPath(ManualPath));
            }
            EditorGUILayout.EndHorizontal();
        }

        #endregion

        #region Status bar

        // Where things stand, first thing in view: one tile per fact.
        private void DrawStatusBar()
        {
            BuildRecord last = profile.LastRecord;
            bool dirty = snapshot != null && snapshot.HasLocalChanges;

            GUILayoutOption tileWidth = EqualWidth(position.width, 5, atTopLevel: true);

            EditorGUILayout.BeginHorizontal();
            StatusTile("Branch", snapshot == null ? "—" : snapshot.Branch, BranchDetail(),
                snapshot != null && snapshot.Behind > 0 ? WarningColor : (Color?)null, tileWidth);
            StatusTile("Last build", last != null ? last.version : "none",
                last != null ? $"{ShortCommit(last.commit)} · {ShortDate(last.builtAtUtc)}" : "no build recorded", null, tileWidth);
            StatusTile("Editor version", PlayerSettings.bundleVersion, "between builds", null, tileWidth);
            StatusTile("Working tree", snapshot == null ? "—" : dirty ? "uncommitted" : "clean",
                dirty ? "release disabled" : "release allowed", snapshot == null ? (Color?)null : dirty ? WarningColor : OkColor, tileWidth);
            StatusTile("New commits", snapshot == null ? "—" : snapshot.SubjectsSinceLastBuild.Count.ToString(),
                last != null ? $"since {last.version}" : "", null, tileWidth);
            EditorGUILayout.EndHorizontal();

            DrawStatusWarnings();
        }

        // "@2f9cba70 · ahead 1 · behind 2" against the upstream, as of the last fetch.
        private string BranchDetail()
        {
            if (snapshot == null)
            {
                return string.Empty;
            }
            string detail = "@" + ShortCommit(snapshot.HeadCommit);
            if (string.IsNullOrEmpty(snapshot.Upstream))
            {
                return detail + " · no upstream";
            }
            if (snapshot.Ahead == 0 && snapshot.Behind == 0)
            {
                return detail + " · up to date";
            }
            return $"{detail} · ahead {snapshot.Ahead} · behind {snapshot.Behind}";
        }

        // Things to do before or after building, each with its fix.
        private void DrawStatusWarnings()
        {
            if (snapshot == null)
            {
                return;
            }

            if (snapshot.Behind > 0)
            {
                EditorGUILayout.HelpBox(
                    $"{snapshot.Upstream} has {snapshot.Behind} commit(s) this branch doesn't (as of the last fetch). Pull first: another machine may have built and recorded versions.",
                    MessageType.Warning);
            }

            if (snapshot.UncommittedRecords > 0 && profile.LastRecord != null)
            {
                string message = $"[Build] {profile.LastRecord.version}";
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                GUILayout.Label(EditorGUIUtility.IconContent("console.warnicon.sml"), GUILayout.Width(18));
                GUILayout.Label($"The profile has {snapshot.UncommittedRecords} build record(s) not committed yet. Commit it so the history isn't lost — suggested message: {message}",
                    EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button(new GUIContent("Copy message", "Copy the suggested commit message."), EditorStyles.miniButton, GUILayout.Width(95)))
                {
                    EditorGUIUtility.systemCopyBuffer = message;
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        private static readonly Color OkColor = new(0.45f, 0.8f, 0.4f);
        private static readonly Color WarningColor = new(0.95f, 0.65f, 0.25f);

        private void StatusTile(string caption, string value, string detail, Color? valueColor, GUILayoutOption width)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, width, GUILayout.Height(54));
            GUILayout.Label(caption, cardTitleStyle);
            Color previous = GUI.contentColor;
            if (valueColor.HasValue)
            {
                GUI.contentColor = valueColor.Value;
            }
            GUILayout.Label(value, tileValueStyle);
            GUI.contentColor = previous;
            GUILayout.Label(detail, EditorStyles.centeredGreyMiniLabel);
            EditorGUILayout.EndVertical();
        }

        // Splits a row between n helpBox children. IMGUI collapses the margin between neighbours to one. At the window's top
        // level both end margins add up; inside a padded box the padding absorbs them.
        private static GUILayoutOption EqualWidth(float rowWidth, int count, bool atTopLevel)
        {
            float width = EqualWidthValue(rowWidth, count, atTopLevel);
            return width > 20f ? GUILayout.Width(width) : GUILayout.ExpandWidth(true);
        }

        private static float EqualWidthValue(float rowWidth, int count, bool atTopLevel)
        {
            RectOffset margin = EditorStyles.helpBox.margin;
            float gaps = (count - 1) * Mathf.Max(margin.left, margin.right);
            float ends = atTopLevel ? margin.left + margin.right : 0f;
            return (rowWidth - gaps - ends) / count;
        }

        #endregion

        #region Build panel

        // What you choose (Version source), then the result (Next build).
        private void DrawBuildPanel(float width)
        {
            BeginRegion("Version source");
            DrawVersionSettings();
            bool platformAvailable = DrawPlatform();
            EndRegion();

            if (profile.History.Count == 0)
            {
                DrawSeed();
            }

            BeginRegion("Next build", GUILayout.ExpandHeight(true));
            if (snapshot != null)
            {
                DrawChannelCards(width, platformAvailable);
            }
            else
            {
                GUILayout.Label("Waiting for git.", EditorStyles.miniLabel);
            }
            EndRegion();
        }

        private static void BeginRegion(string title, params GUILayoutOption[] options)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, options);
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        }

        private static void EndRegion() => EditorGUILayout.EndVertical();

        private void DrawVersionSettings()
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("X (major)", "Raise only for a very large change."), GUILayout.Width(60));
            pendingMajor = EditorGUILayout.IntField(pendingMajor, GUILayout.Width(40));
            using (new EditorGUI.DisabledScope(pendingMajor == profile.Major || pendingMajor < 0))
            {
                if (GUILayout.Button("Apply", EditorStyles.miniButton, GUILayout.Width(45)) && ConfirmMajor(pendingMajor))
                {
                    Undo.RecordObject(profile, "Change Major Version");
                    profile.SetMajor(pendingMajor);
                    OnVersionSettingsChanged();
                }
            }

            GUILayout.FlexibleSpace();
            EditorGUILayout.EndHorizontal();

            // Y can't be typed: it follows the phase picked next to it.
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("Y (minor)", "Comes from the phase. A phase with another Y restarts Z at 0."), GUILayout.Width(60));
            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.IntField(profile.Minor, GUILayout.Width(40));
            }
            var phaseNames = new string[profile.Phases.Count];
            for (int i = 0; i < phaseNames.Length; i++)
            {
                phaseNames[i] = $"{profile.Phases[i].name}  (Y = {profile.Phases[i].minor})";
            }
            int phase = EditorGUILayout.Popup(new GUIContent(string.Empty, "Pick the phase; its Y appears on the left."), profile.CurrentPhaseIndex,
                Array.ConvertAll(phaseNames, name => new GUIContent(name)));
            if (phase != profile.CurrentPhaseIndex)
            {
                Undo.RecordObject(profile, "Change Phase");
                profile.SetCurrentPhase(phase);
                OnVersionSettingsChanged();
            }
            EditorGUILayout.EndHorizontal();
        }

        // Returns whether the picked platform can be built in this Editor.
        private bool DrawPlatform()
        {
            if (profile.Platforms.Count == 0)
            {
                EditorGUILayout.HelpBox("No platform in Settings > Platforms.", MessageType.Warning);
                return false;
            }

            BuildPlatformEntry selected = BuildPlatforms.Selected(profile);
            var labels = new string[profile.Platforms.Count];
            int selectedIndex = 0;
            for (int i = 0; i < labels.Length; i++)
            {
                BuildPlatformEntry entry = profile.Platforms[i];
                labels[i] = BuildPlatforms.IsAvailable(entry.target) ? entry.name : $"{entry.name} (not available)";
                if (entry == selected)
                {
                    selectedIndex = i;
                }
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("Platform", "What the Build buttons build for. Kept per machine, not committed."), GUILayout.Width(60));
            int picked = EditorGUILayout.Popup(selectedIndex, labels);
            EditorGUILayout.EndHorizontal();
            if (picked != selectedIndex)
            {
                selected = profile.Platforms[picked];
                BuildPlatforms.Select(selected);
            }

            if ((selected.target == BuildTarget.Android || selected.target == BuildTarget.iOS) && profile.SyncPlatformBuildNumbers)
            {
                string store = selected.target == BuildTarget.Android ? "Android version code" : "iOS build number";
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(64);
                GUILayout.Label($"{store} for the next build: {profile.GetNextStoreBuildNumber(selected.target)}", EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }

            bool hasScenes = DrawScenesRow();
            DrawOutputRow();

            if (!hasScenes)
            {
                EditorGUILayout.HelpBox("No scene is enabled in Build Settings: nothing to build.", MessageType.Warning);
                return false;
            }
            if (!BuildPlatforms.IsAvailable(selected.target))
            {
                EditorGUILayout.HelpBox($"{selected.name} is not available: install its Build Support module through Unity Hub.", MessageType.Warning);
                return false;
            }
            if (selected.target != EditorUserBuildSettings.activeBuildTarget)
            {
                EditorGUILayout.LabelField($"Building switches the Editor from {EditorUserBuildSettings.activeBuildTarget} to {selected.target} (assets reimport the first time).",
                    EditorStyles.wordWrappedMiniLabel);
            }
            return true;
        }

        private void DrawSeed()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("Start history", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Builds were versioned by hand before? Start at that version so the next build continues from it. Otherwise just build.",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.BeginHorizontal();
            seedVersionText = EditorGUILayout.TextField(new GUIContent("Last version", "X.Y.Z, X.Y.Z-alpha.N or X.Y.Z-beta.N"), seedVersionText);
            bool valid = BuildVersion.TryParse(seedVersionText, out BuildVersion seed);
            using (new EditorGUI.DisabledScope(!valid || snapshot == null))
            {
                if (GUILayout.Button("Start", GUILayout.Width(55)))
                {
                    VersionedBuildRunner.SeedHistory(seed);
                    QueueRefresh();
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        // One card per channel: side by side when there's room, stacked otherwise.
        private void DrawChannelCards(float width, bool platformAvailable)
        {
            bool inRow = width >= CardRowWidth;
            // The cards sit inside the Next build region: its margins and padding come off the column width.
            RectOffset regionMargin = EditorStyles.helpBox.margin;
            RectOffset regionPadding = EditorStyles.helpBox.padding;
            float rowWidth = width - regionMargin.left - regionMargin.right - regionPadding.left - regionPadding.right;
            GUILayoutOption cardWidth = inRow ? EqualWidth(rowWidth, Channels.Length, atTopLevel: false) : GUILayout.ExpandWidth(true);
            float cardHeight = CardHeight(inRow ? EqualWidthValue(rowWidth, Channels.Length, atTopLevel: false) : rowWidth);

            if (inRow)
            {
                EditorGUILayout.BeginHorizontal();
            }
            foreach (BuildChannel channel in Channels)
            {
                if (decisions.TryGetValue(channel, out VersionDecision decision))
                {
                    DrawChannelCard(channel, decision, platformAvailable, cardWidth, cardHeight);
                }
            }
            if (inRow)
            {
                EditorGUILayout.EndHorizontal();
            }
        }

        // Every card as tall as the one with the longest reason at this width, so the Build buttons line up.
        private float CardHeight(float cardWidth)
        {
            RectOffset padding = EditorStyles.helpBox.padding;
            GUIStyle reasonStyle = EditorStyles.wordWrappedMiniLabel;
            float textWidth = Mathf.Max(40f, cardWidth - padding.left - padding.right - reasonStyle.margin.left - reasonStyle.margin.right);
            float tallestReason = 0f;
            foreach (VersionDecision decision in decisions.Values)
            {
                string reason = decision.IsBlocked ? decision.BlockMessage : decision.Describe();
                tallestReason = Mathf.Max(tallestReason, reasonStyle.CalcHeight(new GUIContent(reason), textWidth));
            }
            // Title, version, build config and button rows, their spacing and the box padding around the reason.
            return 100f + tallestReason;
        }

        // "Development · Mono · +1 define" for the picked platform, so a card shows whether debug code goes in.
        private string BuildConfigLine(BuildChannel channel)
        {
            ChannelConfig config = profile.GetChannel(channel);
            BuildPlatformEntry platform = BuildPlatforms.Selected(profile);
            BuildTarget target = platform?.target ?? EditorUserBuildSettings.activeBuildTarget;
            var namedTarget = UnityEditor.Build.NamedBuildTarget.FromBuildTargetGroup(BuildPipeline.GetBuildTargetGroup(target));

            string line = (config.options & BuildOptions.Development) != 0 ? "Development" : "Non-development";
            line += " · " + (PlayerSettings.GetScriptingBackend(namedTarget) == ScriptingImplementation.IL2CPP ? "IL2CPP" : "Mono");
            int defines = config.extraScriptingDefines?.Length ?? 0;
            if (defines > 0)
            {
                line += defines == 1 ? " · +1 define" : $" · +{defines} defines";
            }
            return line;
        }

        // Fixed height with the button pinned to the bottom.
        private void DrawChannelCard(BuildChannel channel, VersionDecision decision, bool platformAvailable, GUILayoutOption width, float height)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, width, GUILayout.Height(height));
            // GUILayout labels: EditorGUILayout ones reserve labelWidth and would push the card wider than its column.
            GUILayout.Label(new GUIContent(channel.ToString().ToUpperInvariant(), ChannelTooltip(channel)), cardTitleStyle);
            GUILayout.Label(decision.IsBlocked ? "—" : decision.Version.ToString(), versionStyle, GUILayout.Height(22));
            GUILayout.Label(BuildConfigLine(channel), EditorStyles.centeredGreyMiniLabel);
            GUILayout.Label(decision.IsBlocked ? decision.BlockMessage : decision.Describe(), EditorStyles.wordWrappedMiniLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(decision.IsBlocked || !platformAvailable || !string.IsNullOrEmpty(gitError)))
            {
                if (GUILayout.Button(new GUIContent("Build", ChannelTooltip(channel)), GUILayout.Height(22)))
                {
                    RunBuild(channel);
                    GUIUtility.ExitGUI();
                }
            }
            EditorGUILayout.EndVertical();
        }

        #endregion

        #region Tabs

        // The information panel: a tab bar, then the tab's content filling the remaining height.
        private void DrawTabs(bool scrollTab)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));

            int changes = snapshot?.SubjectsSinceLastBuild.Count ?? 0;
            var labels = new[]
            {
                new GUIContent($"Changes ({changes})", "Commits and files since the previous build."),
                new GUIContent($"History ({profile.History.Count})", "Every recorded build: open its folder, copy its commit."),
                new GUIContent("Rules", "How each part of the version is computed."),
                new GUIContent("Settings", "The profile's phases, exempt keywords, platforms, channels and paths."),
            };
            Tab picked = (Tab)GUILayout.Toolbar((int)tab, labels, EditorStyles.toolbarButton);
            if (picked != tab)
            {
                tab = picked;
                tabScroll = Vector2.zero;
            }
            EditorGUILayout.Space(4);

            if (scrollTab)
            {
                tabScroll = EditorGUILayout.BeginScrollView(tabScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none,
                    GUILayout.ExpandHeight(true));
            }
            switch (tab)
            {
                case Tab.Changes:
                    DrawChanges();
                    break;
                case Tab.History:
                    DrawHistory();
                    break;
                case Tab.Rules:
                    DrawRules();
                    break;
                case Tab.Settings:
                    DrawSettings();
                    break;
            }
            if (scrollTab)
            {
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawChanges()
        {
            if (snapshot == null || profile.LastRecord == null)
            {
                EditorGUILayout.LabelField("No previous build to compare with.", EditorStyles.miniLabel);
                return;
            }

            GUILayout.Label($"Since {profile.LastRecord.version}", EditorStyles.boldLabel);
            if (!snapshot.LastBuildIsAncestor)
            {
                EditorGUILayout.HelpBox("The previous build's commit isn't in HEAD's history (branch switch, rebase, or history merged from another machine).", MessageType.Warning);
            }
            if (snapshot.SubjectsSinceLastBuild.Count == 0)
            {
                EditorGUILayout.LabelField("No new commits.", EditorStyles.miniLabel);
            }
            foreach (string subject in snapshot.SubjectsSinceLastBuild)
            {
                bool exempt = VersionCalculator.IsExempt(subject, profile.ExemptTagKeywords);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(exempt ? "exempt" : "counts", EditorStyles.miniBoldLabel, GUILayout.Width(48));
                GUILayout.Label(subject, EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space(4);
            showChangedPaths = EditorGUILayout.Foldout(showChangedPaths,
                new GUIContent($"Changed files that count ({snapshot.ChangedPaths.Count})", "These decide whether the built content changed."), true);
            if (showChangedPaths)
            {
                foreach (string path in snapshot.ChangedPaths)
                {
                    GUILayout.Label(path, EditorStyles.miniLabel);
                }
            }

            showIgnoredPaths = EditorGUILayout.Foldout(showIgnoredPaths,
                new GUIContent($"Changed files left out ({snapshot.IgnoredChangedPaths.Count})",
                    "The profile, Player Settings (only its version lines are left out) and Settings > Ignored Paths."), true);
            if (showIgnoredPaths)
            {
                foreach (string path in snapshot.IgnoredChangedPaths)
                {
                    GUILayout.Label(path, EditorStyles.miniLabel);
                }
            }
        }

        private void DrawHistory()
        {
            // Header widths match the row columns below.
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Version", EditorStyles.miniBoldLabel, GUILayout.Width(112));
            GUILayout.Label("Platform", EditorStyles.miniBoldLabel, GUILayout.Width(78));
            GUILayout.Label("Commit", EditorStyles.miniBoldLabel, GUILayout.Width(58));
            GUILayout.Label("Built", EditorStyles.miniBoldLabel, GUILayout.Width(66));
            GUILayout.Label("Size", EditorStyles.miniBoldLabel, GUILayout.Width(56));
            GUILayout.Label("Time", EditorStyles.miniBoldLabel, GUILayout.MinWidth(30));
            GUILayout.FlexibleSpace();
            GUILayout.Label("Folder · Commit", EditorStyles.miniBoldLabel, GUILayout.Width(88));
            EditorGUILayout.EndHorizontal();
            Rect line = GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(line, new Color(0.5f, 0.5f, 0.5f, 0.35f));

            for (int i = profile.History.Count - 1; i >= 0; i--)
            {
                BuildRecord record = profile.History[i];
                bool otherUnity = !string.IsNullOrEmpty(record.unityVersion) && record.unityVersion != Application.unityVersion;
                string unity = string.IsNullOrEmpty(record.unityVersion) ? "not recorded" : record.unityVersion;
                string tooltip = $"{record.target} · {record.commit}\nUnity {unity}" + (otherUnity ? $" (this Editor: {Application.unityVersion})" : string.Empty);

                EditorGUILayout.BeginHorizontal();
                Color previous = GUI.contentColor;
                if (otherUnity)
                {
                    GUI.contentColor = WarningColor;
                }
                GUILayout.Label(new GUIContent(record.version, tooltip), EditorStyles.boldLabel, GUILayout.Width(112));
                GUI.contentColor = previous;
                GUILayout.Label(PlatformName(record.target), EditorStyles.miniLabel, GUILayout.Width(78));
                GUILayout.Label(ShortCommit(record.commit), EditorStyles.miniLabel, GUILayout.Width(58));
                GUILayout.Label(ShortDate(record.builtAtUtc), EditorStyles.miniLabel, GUILayout.Width(66));
                GUILayout.Label(new GUIContent(record.sizeBytes > 0 ? BuildCleaner.FormatSize(record.sizeBytes) : "—", "Build size on disk when it was made."),
                    EditorStyles.miniLabel, GUILayout.Width(56));
                GUILayout.Label(new GUIContent(record.durationSeconds > 0f ? FormatDuration(record.durationSeconds) : "—", "Build time."),
                    EditorStyles.miniLabel, GUILayout.MinWidth(30));
                GUILayout.FlexibleSpace();
                string folder = VersionedBuildRunner.ResolveFolder(profile, record);
                bool exists = folder != null && Directory.Exists(folder);
                using (new EditorGUI.DisabledScope(!exists))
                {
                    var openContent = new GUIContent("Open", exists ? folder : "This build's folder isn't on this machine.");
                    if (GUILayout.Button(openContent, EditorStyles.miniButton, GUILayout.Width(42)))
                    {
                        OpenFolder(folder);
                    }
                }
                if (GUILayout.Button(new GUIContent("Copy", "Copy the full commit hash."), EditorStyles.miniButton, GUILayout.Width(42)))
                {
                    EditorGUIUtility.systemCopyBuffer = record.commit;
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        // The profile's name for a recorded target ("PC (Windows)"), or the target itself when the profile doesn't list it.
        private string PlatformName(string target)
        {
            foreach (BuildPlatformEntry entry in profile.Platforms)
            {
                if (entry.target.ToString() == target)
                {
                    return entry.name;
                }
            }
            return target;
        }

        private static readonly (string Term, string Rule)[] Rules =
        {
            ("X", "Raised by you, for a very large change. Z restarts at 0."),
            ("Y", "Comes from the phase. Switching to a phase with another Y restarts Z at 0."),
            ("Z", "+ 1 when a non-exempt commit changed the built content since the previous build, however many commits."),
            ("N", "+ 1 when the built content changed through exempt commits or uncommitted changes only. Counted per channel."),
            ("Same version", "When the content equals that channel's previous build."),
            ("Exempt", "A commit whose leading [tag] contains one of the exempt keywords (Settings)."),
            ("Released", "A released X.Y.Z is closed: any other content moves to the next Z."),
            ("Release", "Needs a clean working tree: commit or discard local changes first."),
            ("Left out", "The profile and Player Settings' version lines are written by this tool, so they never count as a change."),
        };

        private void DrawRules()
        {
            rulesTermStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            rulesTextStyle ??= new GUIStyle(EditorStyles.wordWrappedLabel) { fontSize = 13 };

            foreach ((string term, string rule) in Rules)
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(term, rulesTermStyle, GUILayout.Width(110));
                GUILayout.Label(rule, rulesTextStyle);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(2);
            }
        }

        private void DrawSettings()
        {
            if (serializedProfile == null)
            {
                return;
            }

            serializedProfile.Update();
            SerializedProperty property = serializedProfile.GetIterator();
            property.NextVisible(true);
            while (property.NextVisible(false))
            {
                // X, the phase and the history have their own controls.
                if (property.name is "major" or "currentPhaseIndex" or "history")
                {
                    continue;
                }
                EditorGUILayout.PropertyField(property, true);
            }
            if (serializedProfile.ApplyModifiedProperties())
            {
                OnVersionSettingsChanged();
            }
        }

        #endregion

        #region Actions

        private void DrawMissingProfile()
        {
            EditorGUILayout.HelpBox(profileError, MessageType.Warning);
            if (!profileError.StartsWith("No ") || !GUILayout.Button("Create Profile"))
            {
                return;
            }

            string path = EditorUtility.SaveFilePanelInProject("Create Build Versioning Profile", "BuildVersioningProfile", "asset",
                "The profile is committed with the project.", Path.GetDirectoryName(DefaultProfilePath));
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            AssetDatabase.CreateAsset(CreateInstance<BuildVersioningProfile>(), path);
            AssetDatabase.SaveAssets();
            QueueRefresh();
        }

        private void RunBuild(BuildChannel channel)
        {
            VersionedBuildRunner.Result result = VersionedBuildRunner.Build(channel);
            bool canOpen = result.Succeeded && Directory.Exists(result.OutputFolder);
            if (canOpen)
            {
                if (EditorUtility.DisplayDialog("Build Versioning", result.Message, "Open folder", "OK"))
                {
                    OpenFolder(result.OutputFolder);
                }
            }
            else
            {
                EditorUtility.DisplayDialog("Build Versioning", result.Message, "OK");
            }
            QueueRefresh();
        }

        // Where builds land (the output pattern's fixed part), with a button to open it.
        private void DrawOutputRow()
        {
            string root = VersionedBuildRunner.OutputRoot(profile);
            bool exists = Directory.Exists(root);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("Output", "Every build goes under this folder (Settings > Output Path Pattern)."), GUILayout.Width(60));
            GUILayout.Label(new GUIContent(root, root), EditorStyles.miniLabel, GUILayout.MinWidth(40));
            using (new EditorGUI.DisabledScope(!exists))
            {
                if (GUILayout.Button(new GUIContent("Open", exists ? "Open in the file browser." : "Nothing built here yet."), EditorStyles.miniButton, GUILayout.Width(45)))
                {
                    OpenFolder(root);
                }
            }
            EditorGUILayout.EndHorizontal();

            // Disk usage and the folders Clean old builds would delete, both read on Refresh.
            long cleanable = 0;
            foreach (BuildCleaner.Candidate candidate in cleanupPlan)
            {
                cleanable += candidate.SizeBytes;
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.Space(64);
            GUILayout.Label(exists ? $"{BuildCleaner.FormatSize(outputRootSize)} on disk" : "nothing built yet", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(cleanupPlan.Count == 0))
            {
                string tooltip = cleanupPlan.Count == 0
                    ? $"Nothing to clean: each channel has at most {profile.KeepBuildsPerChannel} build folder(s)."
                    : $"Delete {cleanupPlan.Count} old build folder(s) ({BuildCleaner.FormatSize(cleanable)}), keeping the newest {profile.KeepBuildsPerChannel} per channel.";
                if (GUILayout.Button(new GUIContent("Clean old builds…", tooltip), EditorStyles.miniButton, GUILayout.Width(110)))
                {
                    CleanOldBuilds(cleanable);
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        // Scene count in Build Settings, with the list in the tooltip. False when none is enabled.
        private bool DrawScenesRow()
        {
            var enabled = new List<string>();
            foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
            {
                if (scene.enabled)
                {
                    enabled.Add(scene.path);
                }
            }

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("Scenes", "The scenes enabled in Build Settings go into every build."), GUILayout.Width(60));
            string list = enabled.Count > 0 ? string.Join("\n", enabled) : "None enabled.";
            GUILayout.Label(new GUIContent($"{enabled.Count} enabled", list), EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(new GUIContent("Edit", "Open Build Settings to change the scene list."), EditorStyles.miniButton, GUILayout.Width(45)))
            {
                BuildPlayerWindow.ShowBuildPlayerWindow();
            }
            EditorGUILayout.EndHorizontal();
            return enabled.Count > 0;
        }

        private void CleanOldBuilds(long cleanable)
        {
            if (!EditorUtility.DisplayDialog("Clean old builds",
                    $"Delete {cleanupPlan.Count} build folder(s), {BuildCleaner.FormatSize(cleanable)}? The newest {profile.KeepBuildsPerChannel} per channel stay. History records are kept.",
                    "Delete", "Cancel"))
            {
                return;
            }
            BuildCleaner.Delete(cleanupPlan);
            QueueRefresh();
        }

        private static void OpenFolder(string folder) => EditorUtility.OpenWithDefaultApp(folder);

        private void OnVersionSettingsChanged()
        {
            profile.Save();
            EditorVersionSync.Apply(profile);
            QueueRefresh();
        }

        private bool ConfirmMajor(int value) =>
            value < profile.Major || EditorUtility.DisplayDialog("Raise X",
                $"Raise X from {profile.Major} to {value}? Do this only for a very large change; Z restarts at 0.", "Raise", "Cancel");

        private static string ChannelTooltip(BuildChannel channel) => channel switch
        {
            BuildChannel.Alpha => "Development build for your own testing: cheats and debug tools included. Local changes allowed.",
            BuildChannel.Beta => "Non-development build for beta or cheat-free testing. Local changes allowed.",
            _ => "Official build. Needs a clean working tree.",
        };

        private static string FormatDuration(float seconds) =>
            seconds >= 60f ? $"{(int)(seconds / 60f)}m {(int)(seconds % 60f):00}s" : $"{seconds:0}s";

        private static string ShortCommit(string commit) => string.IsNullOrEmpty(commit) ? "-" : commit.Substring(0, Math.Min(8, commit.Length));

        private static string ShortDate(string iso) =>
            DateTime.TryParse(iso, null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime date)
                ? date.ToLocalTime().ToString("MM-dd HH:mm")
                : iso;

        #endregion
    }
}
