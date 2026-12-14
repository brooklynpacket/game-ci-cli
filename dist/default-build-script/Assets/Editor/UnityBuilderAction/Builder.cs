using System;
using System.Linq;
using UnityBuilderAction.Input;
using UnityBuilderAction.Reporting;
using UnityBuilderAction.Versioning;
using UnityEditor;
using UnityEditor.Build.Reporting;
#if UNITY_6000_0_OR_NEWER
using UnityEditor.Build.Profile;
#endif
using UnityEngine;

namespace UnityBuilderAction
{
  static class Builder
  {
    public static void BuildProject()
    {
      // Gather values from args
      var options = ArgumentsParser.GetValidatedOptions();

      // Set version for this build
      VersionApplicator.SetVersion(options["buildVersion"]);

      // Get all buildOptions from options
      BuildOptions buildOptions = BuildOptions.None;
      foreach (string buildOptionString in Enum.GetNames(typeof(BuildOptions))) {
        if (options.ContainsKey(buildOptionString)) {
          BuildOptions buildOptionEnum = (BuildOptions) Enum.Parse(typeof(BuildOptions), buildOptionString);
          buildOptions |= buildOptionEnum;
        }
      }

      // Builds with either BuildPlayerOptions or BuildPlayerWithProfileOptions, depending on whether
      // the build uses a build profile. Each call is statically typed: passing the options through
      // `dynamic` corrupts them on the Windows editors of Unity 2019 and 2020, which then fail with
      // "Error building player because build target was unsupported".
      Func<BuildReport> buildPlayer;

      if (options.TryGetValue("activeBuildProfile", out var buildProfilePath)) {
        if (string.IsNullOrEmpty(buildProfilePath)) {
          throw new Exception("`-activeBuildProfile` is set but with an empty value; this shouldn't happen");
        }

#if UNITY_6000_0_OR_NEWER
        // Load build profile from Assets folder
        var buildProfile = AssetDatabase.LoadAssetAtPath<BuildProfile>(buildProfilePath)
                           ?? throw new Exception("Build profile file not found at path: " + buildProfilePath);

        // No need to set active profile, as already set by `-activeBuildProfile` CLI argument.
        Debug.Log($"build profile: {buildProfile.name}");

        // BrooklynPacket: the profile's Android export type decides between .apk and .aab once it is
        // active, so match the output path to it or Gradle fails on the mismatch.
        string buildPath = options["customBuildPath"];
        if (EditorUserBuildSettings.buildAppBundle && buildPath.EndsWith(".apk"))
        {
          Debug.Log($"Build profile {buildProfile.name} exports an App Bundle; changing output from .apk to .aab");
          buildPath = buildPath.Substring(0, buildPath.Length - 4) + ".aab";
        }
        else if (!EditorUserBuildSettings.buildAppBundle && buildPath.EndsWith(".aab"))
        {
          Debug.Log($"Build profile {buildProfile.name} exports an APK; changing output from .aab to .apk");
          buildPath = buildPath.Substring(0, buildPath.Length - 4) + ".apk";
        }

        // BrooklynPacket: build profiles don't store keystore passwords, so apply them when given.
        AndroidSettings.ApplyPasswords(options);

        var buildPlayerWithProfileOptions = new BuildPlayerWithProfileOptions {
          buildProfile = buildProfile,
          locationPathName = buildPath,
          options = buildOptions,
        };
        buildPlayer = () => BuildPipeline.BuildPlayer(buildPlayerWithProfileOptions);
#else // UNITY_6000_0_OR_NEWER
        throw new Exception("Build profiles are not supported by this version of Unity (" + Application.unityVersion + ")");
#endif // UNITY_6000_0_OR_NEWER

      } else {
        // Gather values from project
        var scenes = EditorBuildSettings.scenes.Where(scene => scene.enabled).Select(s => s.path).ToArray();

        var target = (BuildTarget) Enum.Parse(typeof(BuildTarget), options["buildTarget"]);

        // Define BuildPlayer Options
        var buildPlayerOptions = new BuildPlayerOptions {
          scenes = scenes,
          locationPathName = options["customBuildPath"],
          target = target,
          options = buildOptions,
#if UNITY_2021_2_OR_NEWER
          subtarget = BuildSubtarget.Resolve(target, options)
#endif
        };
        buildPlayer = () => BuildPipeline.BuildPlayer(buildPlayerOptions);

        // Apply Android settings
        if (target == BuildTarget.Android)
        {
          VersionApplicator.SetAndroidVersionCode(options["androidVersionCode"]);
          AndroidSettings.Apply(options);
        }
      }

      // BrooklynPacket: no default Addressables content build here. It built the wrong target for
      // projects with a custom Addressables build pipeline; those projects build their own content.

      // Perform build
      BuildReport buildReport = buildPlayer();

      // Summary
      BuildSummary summary = buildReport.summary;
      StdOutReporter.ReportSummary(summary);

      // Result
      BuildResult result = summary.result;
      StdOutReporter.ExitWithResult(result);
    }
  }
}
