using System;
using UnityEditor;
#if UNICO_HAS_ADDRESSABLES
using UnityEditor.AddressableAssets;
#endif
using UnityEditor.Android;
using Unity.Android.Types;
using UnityEngine;

namespace UnicoStudio.BuildSystem.Editor
{
    [Serializable]
    public sealed class DevStateSnapshot
    {
        public BuildPlatform Platform;
        public string ScriptingDefines;  // ';'-joined for the target
        public bool BuildAppBundle;
        public DebugSymbolLevel AndroidSymbolMode;
        public string AddressablesProfileId;
        // Pre-build version values — rolled back ONLY on failure (RestoreVersions); success keeps
        // the bumps, since they then describe a real, produced build.
        public string BundleVersion;
        public int AndroidVersionCode;
        public string IosBuildNumber;
        public int AddressablesVersion = -1;   // -1 = version store missing at capture

        public static DevStateSnapshot Capture(BuildPlatform platform)
        {
            var versionStore = AddressablesVersionStore.LoadOrNull();
            var snap = new DevStateSnapshot
            {
                Platform = platform,
                ScriptingDefines = PlayerSettings.GetScriptingDefineSymbols(platform.ToNamedBuildTarget()),
                BuildAppBundle = EditorUserBuildSettings.buildAppBundle,
                AndroidSymbolMode = UserBuildSettings.DebugSymbols.level,
                BundleVersion = PlayerSettings.bundleVersion,
                AndroidVersionCode = PlayerSettings.Android.bundleVersionCode,
                IosBuildNumber = PlayerSettings.iOS.buildNumber,
                AddressablesVersion = versionStore ? versionStore.Version : -1,
            };
#if UNICO_HAS_ADDRESSABLES
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            snap.AddressablesProfileId = settings ? settings.activeProfileId : null;
#endif
            return snap;
        }

        // Puts the captured settings back IN MEMORY and reports whether anything differed. It does
        // not save: callers save the project when this returns true (see SaveRestoredProject),
        // because PlayerSettings changes reach ProjectSettings.asset only through a save.
        public bool Restore()
        {
            var changed = false;
            var nbt = Platform.ToNamedBuildTarget();
            if (PlayerSettings.GetScriptingDefineSymbols(nbt) != ScriptingDefines)
            {
                PlayerSettings.SetScriptingDefineSymbols(nbt, ScriptingDefines);
                changed = true;
            }
            if (EditorUserBuildSettings.buildAppBundle != BuildAppBundle)
            {
                EditorUserBuildSettings.buildAppBundle = BuildAppBundle;
                changed = true;
            }
            if (UserBuildSettings.DebugSymbols.level != AndroidSymbolMode)
            {
                UserBuildSettings.DebugSymbols.level = AndroidSymbolMode;
                changed = true;
            }
#if UNICO_HAS_ADDRESSABLES
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            if (settings && !string.IsNullOrEmpty(AddressablesProfileId) && settings.activeProfileId != AddressablesProfileId)
            {
                settings.activeProfileId = AddressablesProfileId;
                changed = true;
            }
#endif
            return changed;
        }

        // Measured on 6000.0.62f1 (2026-12-01): BuildPlayer saves the project mid-build, so
        // ProjectSettings.asset holds the BUILD's defines and versions until the next save, and
        // no targeted API persists PlayerSettings — AssetDatabase.SaveAssetIfDirty and
        // InternalEditorUtility.SaveToSerializedFileAndForget both leave the file untouched. The
        // global save is the only working one; like Ctrl+S, it also writes any other asset the
        // editor holds dirty at that moment.
        public static void SaveRestoredProject() => AssetDatabase.SaveAssets();

        // A failed run produced nothing — its version writes (bundleVersion, the platform build
        // code, the addressables VERSION_NO store) roll back so a retry starts from clean values
        // instead of double-bumping. Success keeps them. The addressables CONTENT STATE is NOT part
        // of this: its path is owned by Addressables and only resolvable inside AddressablesStage,
        // so it rolls back through ContentStateGuard (Editor/Core), which Finish calls on the same
        // failure path immediately after this — and which crash recovery calls on its own.
        // Returns true only when something actually changed, so callers log honestly.
        public bool RestoreVersions()
        {
            // Legacy/partial snapshot JSON (pre version-rollback fields) carries no version data;
            // skip rather than write empty values into PlayerSettings.
            if (string.IsNullOrEmpty(BundleVersion)) return false;

            var changed = false;
            if (PlayerSettings.bundleVersion != BundleVersion)
            {
                PlayerSettings.bundleVersion = BundleVersion;
                changed = true;
            }

            if (PlayerSettings.Android.bundleVersionCode != AndroidVersionCode)
            {
                PlayerSettings.Android.bundleVersionCode = AndroidVersionCode;
                changed = true;
            }

            if (PlayerSettings.iOS.buildNumber != IosBuildNumber)
            {
                PlayerSettings.iOS.buildNumber = IosBuildNumber;
                changed = true;
            }

            var versionStore = AddressablesVersionStore.LoadOrNull();
            if (versionStore && AddressablesVersion >= 0 && versionStore.Version != AddressablesVersion)
            {
                versionStore.Version = AddressablesVersion;
                EditorUtility.SetDirty(versionStore);
                AssetDatabase.SaveAssets();
                changed = true;
            }

            return changed;
        }
    }
}
