using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace LR2.EditorTools
{
    /// <summary>
    /// Writes into the player which source it was built from, so that every match log can name it: the version number alone is
    /// the same for weeks of builds. The file is read by LR2.World.TelemetryMeta and is not committed (.gitignore).
    /// It holds no user name, no machine name and no path, because the public build is published.
    /// </summary>
    internal sealed class LR2BuildStamp : IPreprocessBuildWithReport
    {
        private const string AssetPath = "Assets/LR2/Resources/LR2/LR2BuildStamp.json";
        private const string PublicDefine = "LR2_PUBLIC";

        public int callbackOrder => -1000;

        public void OnPreprocessBuild(BuildReport report)
        {
            try
            {
                Write(report);
            }
            catch (Exception e)
            {
                // a build must never fail for its stamp, but an old stamp must not speak for this build either
                Debug.LogWarning("[LR2] Build stamp not written: " + e.Message);
                try { AssetDatabase.DeleteAsset(AssetPath); }
                catch (Exception) { }
            }
            finally
            {
                LR2BuildStampDefines.Forget();
            }
        }

        private static void Write(BuildReport report)
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            string commit = "", branch = "", diffHash = "";
            bool dirty = false;
            int untracked = 0;

            byte[] head = Git(root, "rev-parse HEAD");
            if (head == null) Debug.LogWarning("[LR2] Build stamp: git could not be run here; the build carries no commit.");
            else
            {
                commit = Line(head);
                branch = Line(Git(root, "rev-parse --abbrev-ref HEAD"));
                // only what goes into a player: notes and tools change all day and say nothing about the game
                const string parts = " -- Assets Packages ProjectSettings";
                byte[] status = Git(root, "status --porcelain --untracked-files=no" + parts);
                byte[] diff = Git(root, "diff HEAD --no-ext-diff --no-textconv --no-color" + parts);
                byte[] others = Git(root, "ls-files --others --exclude-standard -z" + parts);
                if (status == null || diff == null) Debug.LogWarning("[LR2] Build stamp: git could not say what was changed.");
                // new files that git does not follow yet are compiled into the build but are in neither the commit nor the diff
                string[] added = others == null ? Array.Empty<string>()
                    : Encoding.UTF8.GetString(others).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                untracked = added.Length;
                dirty = status != null && status.Length > 0 || untracked > 0;
                if (diff != null && dirty)
                    using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
                    {
                        sha.AppendData(diff);
                        Array.Sort(added, StringComparer.Ordinal);
                        foreach (string file in added)
                        {
                            sha.AppendData(Encoding.UTF8.GetBytes(file));
                            string path = Path.Combine(root, file);
                            if (File.Exists(path) && new FileInfo(path).Length < 32 << 20) sha.AppendData(File.ReadAllBytes(path));
                        }
                        diffHash = BitConverter.ToString(sha.GetHashAndReset()).Replace("-", "").ToLowerInvariant();
                    }
            }

            // scripts that git is told to ignore (bought packages, patched here) are compiled into the player all the same
            string ignoredHash = "";
            byte[] ignored = head == null ? null : Git(root, "ls-files --others --ignored --exclude-standard -z -- Assets/*.cs");
            if (ignored != null)
                using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA1))
                {
                    string[] files = Encoding.UTF8.GetString(ignored).Split(new[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
                    Array.Sort(files, StringComparer.Ordinal);
                    foreach (string file in files)
                    {
                        sha.AppendData(Encoding.UTF8.GetBytes(file));
                        string path = Path.Combine(root, file);
                        if (File.Exists(path)) sha.AppendData(File.ReadAllBytes(path));
                    }
                    ignoredHash = BitConverter.ToString(sha.GetHashAndReset()).Replace("-", "").ToLowerInvariant();
                }

            string edition = IsPublic(report) ? "Public" : "Research";
            string json = "{\n"
                          + "  \"commit\": " + Quote(commit) + ",\n"
                          + "  \"branch\": " + Quote(branch) + ",\n"
                          + "  \"dirty\": " + (dirty ? "true" : "false") + ",\n"
                          + "  \"diffHash\": " + Quote(diffHash) + ",\n"
                          + "  \"untracked\": " + untracked + ",\n"
                          + "  \"ignoredCodeHash\": " + Quote(ignoredHash) + ",\n"
                          + "  \"builtUtc\": " + Quote(DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", System.Globalization.CultureInfo.InvariantCulture)) + ",\n"
                          + "  \"guid\": " + Quote(Guid.NewGuid().ToString("N")) + ",\n"
                          + "  \"unity\": " + Quote(Application.unityVersion) + ",\n"
                          + "  \"edition\": " + Quote(edition) + ",\n"
                          + "  \"bundleVersion\": " + Quote(PlayerSettings.bundleVersion) + "\n"
                          + "}\n";
            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            File.WriteAllText(AssetPath, json, new UTF8Encoding(false));
            AssetDatabase.ImportAsset(AssetPath, ImportAssetOptions.ForceSynchronousImport | ImportAssetOptions.ForceUpdate);
            Debug.Log($"[LR2] Build stamp: {(commit.Length > 8 ? commit.Substring(0, 8) : commit)} {branch}{(dirty ? " (changed files)" : "")}, {edition}");
        }

        /// <summary>The public edition is built with a define, either the build's own extra one or one of the project.</summary>
        private static bool IsPublic(BuildReport report)
        {
            string project = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.FromBuildTargetGroup(report.summary.platformGroup)) ?? "";
            if (Array.IndexOf(project.Split(';'), PublicDefine) >= 0) return true;
            if (LR2BuildStampDefines.Seen)
                return LR2BuildStampDefines.Extra != null && Array.IndexOf(LR2BuildStampDefines.Extra, PublicDefine) >= 0;
            Debug.LogWarning("[LR2] Build stamp: the build's defines were not seen; the edition is read from the command line.");
            return Array.Exists(Environment.GetCommandLineArgs(), a => a.EndsWith("BuildWindowsPublicBatch", StringComparison.Ordinal));
        }

        /// <summary>What git prints, or null when it is missing, fails or hangs.</summary>
        private static byte[] Git(string root, string arguments)
        {
            try
            {
                var start = new ProcessStartInfo("git", arguments)
                {
                    WorkingDirectory = root,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                start.EnvironmentVariables["GIT_OPTIONAL_LOCKS"] = "0";   // never takes the index lock away from somebody else
                using (var process = Process.Start(start))
                using (var output = new MemoryStream())
                {
                    // both pipes are read while git runs, or a long diff would fill them and stop it
                    var copy = process.StandardOutput.BaseStream.CopyToAsync(output);
                    var errors = process.StandardError.ReadToEndAsync();
                    if (!process.WaitForExit(60000))
                    {
                        process.Kill();
                        return null;
                    }
                    if (!copy.Wait(10000) || !errors.Wait(10000)) return null;
                    return process.ExitCode == 0 ? output.ToArray() : null;
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static string Line(byte[] output) => output == null ? "" : Encoding.UTF8.GetString(output).Trim();

        private static string Quote(string s) => "\"" + (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    /// <summary>Notes the extra script defines of the build that is starting: the preprocess step is not told them.</summary>
    internal sealed class LR2BuildStampDefines : BuildPlayerProcessor
    {
        public static bool Seen { get; private set; }
        public static string[] Extra { get; private set; }

        public override int callbackOrder => -1000;

        public override void PrepareForBuild(BuildPlayerContext buildPlayerContext)
        {
            Extra = buildPlayerContext.BuildPlayerOptions.extraScriptingDefines;
            Seen = true;
        }

        public static void Forget()
        {
            Seen = false;
            Extra = null;
        }
    }
}
