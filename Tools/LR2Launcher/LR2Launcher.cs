// Lead Rush II launcher (12-19, user: "Is it possible to make a .exe launcher that will look at gh public build update auto and
// stuff"). Checks the public GitHub releases of Tokey/Lead-Rush-II, installs or updates the public edition next to itself
// (folder "Lead Rush II"), downloads only the pieces that changed, checks every piece by SHA-256, then starts the game.
//
// Release format (made by Tools/LR2Launcher/publish_release.py): a release whose tag starts with "public-v" holds
// "lr2-manifest.json" and content-named piece files. The manifest lists every game file with its size, SHA-256 and pieces;
// a piece may live in an older release (its URL is in the manifest), so an update uploads and downloads only new pieces.
// Files the manifest does not manage (Data\Logs, Logs, settings, mods such as the DLSS 5 add-on) are never touched.
//
// Built with the .NET Framework 4 compiler that ships with Windows (build.bat): one small exe, no installs needed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Lead Rush II Launcher")]
[assembly: System.Reflection.AssemblyProduct("Lead Rush II")]
[assembly: System.Reflection.AssemblyVersion("1.3.0.0")]

namespace LR2Launcher
{
    [DataContract] public class Piece
    {
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "size")] public long Size;
        [DataMember(Name = "url")] public string Url;
    }

    [DataContract] public class GameFile
    {
        [DataMember(Name = "path")] public string Path;
        [DataMember(Name = "size")] public long Size;
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "pieces")] public List<Piece> Pieces;
    }

    [DataContract] public class Manifest
    {
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "edition")] public string Edition;
        [DataMember(Name = "exe")] public string Exe;
        [DataMember(Name = "notes")] public string Notes;
        [DataMember(Name = "files")] public List<GameFile> Files;
        [DataMember(Name = "schema")] public int Schema;
        [DataMember(Name = "minLauncher")] public string MinLauncher;
        [DataMember(Name = "launcher")] public LauncherInfo Launcher;
    }

    /// <summary>The launcher exe published with the release, so an older launcher can replace itself.</summary>
    [DataContract] public class LauncherInfo
    {
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "sha256")] public string Sha256;
        [DataMember(Name = "size")] public long Size;
        [DataMember(Name = "url")] public string Url;
    }

    [DataContract] public class ReleaseAsset
    {
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "browser_download_url")] public string Url;
    }

    [DataContract] public class Release
    {
        [DataMember(Name = "tag_name")] public string Tag;
        [DataMember(Name = "name")] public string Name;
        [DataMember(Name = "draft")] public bool Draft;
        [DataMember(Name = "prerelease")] public bool Prerelease;
        [DataMember(Name = "assets")] public List<ReleaseAsset> Assets;
    }

    /// <summary>What is installed: per file the size, write time and hash seen last, so a start does not re-hash 4 GB.</summary>
    [DataContract] public class InstalledState
    {
        [DataMember(Name = "version")] public string Version;
        [DataMember(Name = "files")] public List<InstalledFile> Files = new List<InstalledFile>();
        /// <summary>Set while an update is being installed: the folder may hold old and new files mixed, so PLAY waits until it finishes.</summary>
        [DataMember(Name = "updating")] public bool Updating;
    }

    [DataContract] public class InstalledFile
    {
        [DataMember(Name = "path")] public string Path;
        [DataMember(Name = "size")] public long Size;
        [DataMember(Name = "ticks")] public long Ticks;
        [DataMember(Name = "sha256")] public string Sha256;
    }

    public static class Json
    {
        public static T Read<T>(byte[] data)
        {
            var s = new DataContractJsonSerializer(typeof(T));
            using (var m = new MemoryStream(data)) return (T)s.ReadObject(m);
        }

        public static byte[] Write<T>(T value)
        {
            var s = new DataContractJsonSerializer(typeof(T));
            using (var m = new MemoryStream()) { s.WriteObject(m, value); return m.ToArray(); }
        }
    }

    public class Updater
    {
        public const string Repo = "Tokey/Lead-Rush-II";
        public const string TagPrefix = "public-v";
        public const string ManifestName = "lr2-manifest.json";
        public const string StateName = "lr2-installed.json";

        public readonly string GameDir;
        public Action<string> Status = delegate { };
        public Action<long, long> Progress = delegate { };
        public volatile bool Cancel;

        public Updater(string gameDir) { GameDir = gameDir; }

        private sealed class Web : WebClient
        {
            public bool AnyScheme;
            protected override WebResponse GetWebResponse(WebRequest request)
            {
                var r = base.GetWebResponse(request);
                if (!AnyScheme) OnlyHttps(r);
                return r;
            }
        }

        private WebClient Client()
        {
            var c = new Web { AnyScheme = _localTest };
            c.Headers[HttpRequestHeader.UserAgent] = "LR2-Launcher/1.0";
            return c;
        }

        /// <summary>GitHub sends every download on to its file servers; an answer that came over plain http in the end is refused.</summary>
        private static void OnlyHttps(WebResponse r)
        {
            if (r.ResponseUri.Scheme == Uri.UriSchemeHttps) return;
            r.Close();
            throw new InvalidDataException("the answer did not come over https");
        }

        public const int Schema = 1;
        private const long MaxSize = 1L << 40;   // no file is near a terabyte, and sums of sizes under it cannot overflow
        public static readonly Version Mine = typeof(Updater).Assembly.GetName().Version;
        private static readonly Regex HexSha = new Regex("^[0-9a-f]{64}$");
        private static string DownloadPrefix { get { return "https://github.com/" + Repo + "/releases/download/"; } }
        private bool _localTest;
        /// <summary>Set by <see cref="Plan"/> when it had to hash a file again; the saved state is then refreshed.</summary>
        public bool Rehashed;

        private static int StatusOf(WebException e)
        {
            var r = e.Response as HttpWebResponse;
            return r == null ? 0 : (int)r.StatusCode;
        }

        /// <summary>The newest public release and its manifest, or null when there is none or GitHub cannot be reached.</summary>
        public Manifest FetchLatest(out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
                Manifest m = null;
                // developer test: LR2_LAUNCHER_MANIFEST=<path or URL of a manifest> skips GitHub (publish_release.py --local)
                string local = Environment.GetEnvironmentVariable("LR2_LAUNCHER_MANIFEST");
                if (!string.IsNullOrEmpty(local))
                {
                    _localTest = true;
                    using (var c = Client()) m = Json.Read<Manifest>(c.DownloadData(local));
                }
                else
                {
                    // The "latest release" download link is served by GitHub's file servers without the API's limit of 60
                    // requests an hour per address; the API is only the fallback, for when the newest release is not a public one.
                    try { using (var c = Client()) m = Json.Read<Manifest>(c.DownloadData("https://github.com/" + Repo + "/releases/latest/download/" + ManifestName)); }
                    catch (WebException e) { if (StatusOf(e) != 404) throw; }
                    if (m == null) m = FetchFromApi(out error);
                    if (m == null) return null;
                }
                Validate(m);
                return m;
            }
            catch (WebException ex)
            {
                int code = StatusOf(ex);
                error = code == 403 || code == 429 ? "GitHub is limiting requests from this network; try again later." : "Could not reach GitHub (" + ex.Message + ").";
                return null;
            }
            catch (InvalidDataException ex) { error = "The release is not valid (" + ex.Message + ")."; return null; }
            catch (Exception ex) { error = "Could not read the release (" + ex.Message + ")."; return null; }
        }

        private Manifest FetchFromApi(out string error)
        {
            error = null;
            for (int page = 1; page <= 10; page++)      // newest first, 100 a page
            {
                List<Release> list;
                using (var c = Client())
                {
                    c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    list = Json.Read<List<Release>>(c.DownloadData("https://api.github.com/repos/" + Repo + "/releases?per_page=100&page=" + page));
                }
                foreach (var r in list)
                {
                    if (r.Draft || r.Prerelease || r.Tag == null || !r.Tag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.Assets == null) continue;
                    foreach (var a in r.Assets)
                        if (a.Name == ManifestName && UrlOk(a.Url))
                            using (var c = Client()) return Json.Read<Manifest>(c.DownloadData(a.Url));
                }
                if (list.Count < 100) break;
            }
            error = "No public release yet.";
            return null;
        }

        private bool UrlOk(string u)
        {
            return u != null && (u.StartsWith(DownloadPrefix, StringComparison.Ordinal) || (_localTest && u.StartsWith("file:", StringComparison.OrdinalIgnoreCase)));
        }

        /// <summary>Rejects a manifest with paths outside the game folder, malformed hashes, foreign URLs or sizes that do not add up.</summary>
        private void Validate(Manifest m)
        {
            if (m.Files == null || m.Files.Count == 0) throw new InvalidDataException("no files");
            if (string.IsNullOrEmpty(m.Version) || m.Version.Length > 64) throw new InvalidDataException("no version");
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in m.Files)
            {
                if (f == null || f.Path == null || f.Pieces == null) throw new InvalidDataException("incomplete file entry");
                if (!seen.Add(Full(f.Path))) throw new InvalidDataException("file listed twice: " + f.Path);
                if (!HexSha.IsMatch(f.Sha256 ?? "")) throw new InvalidDataException("bad hash for " + f.Path);
                long sum = 0;
                foreach (var p in f.Pieces)
                {
                    if (p == null || !HexSha.IsMatch(p.Sha256 ?? "") || p.Size < 0 || p.Size > MaxSize || !UrlOk(p.Url)) throw new InvalidDataException("bad piece in " + f.Path);
                    sum += p.Size;
                }
                if (sum != f.Size) throw new InvalidDataException("pieces do not add up for " + f.Path);
            }
            if (m.Launcher != null && (!HexSha.IsMatch(m.Launcher.Sha256 ?? "") || !UrlOk(m.Launcher.Url) || m.Launcher.Size <= 0 || m.Launcher.Size > MaxSize)) m.Launcher = null;
        }

        /// <summary>True when this release needs a newer launcher than this one (a newer manifest format).</summary>
        public static bool NeedsNewLauncher(Manifest m)
        {
            Version min;
            return m.Schema > Schema || (m.MinLauncher != null && Version.TryParse(m.MinLauncher, out min) && min > Mine);
        }

        /// <summary>
        /// When the release carries a newer launcher, downloads and checks it, then swaps it in place of this exe (a running exe
        /// can be renamed on Windows). Returns the path to restart, or null when nothing changed.
        /// </summary>
        public string UpdateLauncher(Manifest m)
        {
            Version v;
            if (m.Launcher == null || _localTest || !Version.TryParse(m.Launcher.Version ?? "", out v) || v <= Mine) return null;
            string self = Process.GetCurrentProcess().MainModule.FileName;
            string part = self + ".new", old = self + ".old";
            Status("Updating the launcher to " + v + "...");
            if (File.Exists(part)) File.Delete(part);
            Download(m.Launcher.Url, part, m.Launcher.Size, 0, 0);
            if (Sha256Of(part, null) != m.Launcher.Sha256) { File.Delete(part); throw new InvalidDataException("launcher check failed"); }
            if (File.Exists(old)) File.Delete(old);
            File.Move(self, old);
            try { File.Move(part, self); }
            catch { File.Move(old, self); throw; }
            return self;
        }

        /// <summary>True when Lead Rush II runs from this install (an update would fail on its locked files).</summary>
        public bool GameRunning()
        {
            string root = Path.GetFullPath(GameDir).TrimEnd('\\') + "\\";
            foreach (var p in Process.GetProcessesByName("Lead Rush II"))
            {
                try
                {
                    string f = null;
                    try { f = p.MainModule.FileName; } catch { return true; }   // path not readable: be safe
                    if (f.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return true;
                }
                finally { p.Dispose(); }
            }
            return false;
        }

        /// <summary>Bytes the update needs free: what the folder grows by, plus room for the biggest file's pieces and its new copy.</summary>
        public long SpaceNeeded(List<GameFile> todo)
        {
            long grow = 0, biggest = 0;
            foreach (var f in todo)
            {
                var fi = new FileInfo(Full(f.Path));
                grow += Math.Max(0, f.Size - (fi.Exists ? fi.Length : 0));
                biggest = Math.Max(biggest, f.Size);
            }
            return grow + 2 * biggest + (256L << 20);
        }

        public long FreeSpace()
        {
            try { Directory.CreateDirectory(GameDir); return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(GameDir))).AvailableFreeSpace; }
            catch { return long.MaxValue; }
        }

        public InstalledState LoadState()
        {
            string p = Path.Combine(GameDir, StateName);
            InstalledState s = null;
            try { if (File.Exists(p)) s = Json.Read<InstalledState>(File.ReadAllBytes(p)); } catch { }
            // the reader does not run the field initialisers: a damaged file can give a state without a list. Then every file is hashed again
            if (s == null) s = new InstalledState();
            if (s.Files == null) s.Files = new List<InstalledFile>();
            s.Files.RemoveAll(f => f == null || f.Path == null);
            return s;
        }

        private void SaveState(InstalledState s)
        {
            Directory.CreateDirectory(GameDir);
            string p = Path.Combine(GameDir, StateName);
            File.WriteAllBytes(p + ".tmp", Json.Write(s));
            if (File.Exists(p)) File.Delete(p);
            File.Move(p + ".tmp", p);
        }

        public static string Sha256Of(string path, Action<long> onBytes)
        {
            using (var sha = SHA256.Create())
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
            {
                var buf = new byte[1 << 20];
                int n;
                while ((n = f.Read(buf, 0, buf.Length)) > 0) { sha.TransformBlock(buf, 0, n, null, 0); if (onBytes != null) onBytes(n); }
                sha.TransformFinalBlock(buf, 0, 0);
                return Hex(sha.Hash);
            }
        }

        public static string Hex(byte[] h)
        {
            var sb = new StringBuilder(h.Length * 2);
            foreach (byte b in h) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        private string Full(string rel)
        {
            if (string.IsNullOrEmpty(rel) || Path.IsPathRooted(rel) || rel.IndexOf(':') >= 0) throw new InvalidDataException("bad path in manifest: " + rel);
            foreach (string part in rel.Split('/', '\\'))
                if (part.Length == 0 || part == "." || part == "..") throw new InvalidDataException("bad path in manifest: " + rel);
            string root = Path.GetFullPath(GameDir).TrimEnd('\\') + "\\";
            string full = Path.GetFullPath(Path.Combine(GameDir, rel.Replace('/', '\\')));
            if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("bad path in manifest: " + rel);
            // asked of the finished path: Windows drops dots and spaces at the end of a name
            string inside = full.Substring(root.Length);
            if (inside.Equals(StateName, StringComparison.OrdinalIgnoreCase) || inside.StartsWith(".lr2-update", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("reserved path in manifest: " + rel);
            return full;
        }

        /// <summary>The files whose installed copy differs from the manifest (by size, then by hash when the file changed on disk).</summary>
        public List<GameFile> Plan(Manifest m, InstalledState st)
        {
            var known = new Dictionary<string, InstalledFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in st.Files) known[f.Path] = f;
            var todo = new List<GameFile>();
            Rehashed = false;
            foreach (var f in m.Files)
            {
                string full = Full(f.Path);
                var fi = new FileInfo(full);
                if (!fi.Exists || fi.Length != f.Size) { todo.Add(f); continue; }
                InstalledFile k;
                if (known.TryGetValue(f.Path, out k) && k.Size == fi.Length && k.Ticks == fi.LastWriteTimeUtc.Ticks)
                {
                    if (!string.Equals(k.Sha256, f.Sha256, StringComparison.OrdinalIgnoreCase)) todo.Add(f);
                    continue;
                }
                Status("Checking " + f.Path);
                Rehashed = true;
                string h = Sha256Of(full, null);
                if (!string.Equals(h, f.Sha256, StringComparison.OrdinalIgnoreCase)) todo.Add(f);
            }
            return todo;
        }

        /// <summary>Downloads and installs the files in <paramref name="todo"/>; pieces are kept until a file is complete, so a stopped update resumes.</summary>
        public void Apply(Manifest m, List<GameFile> todo, InstalledState st)
        {
            // the exe goes in last, and the state says "updating" until Finish, so a stopped update is never played half-installed
            todo = new List<GameFile>(todo);
            int exeAt = todo.FindIndex(f => string.Equals(f.Path, m.Exe, StringComparison.OrdinalIgnoreCase));
            if (exeAt >= 0) { var e = todo[exeAt]; todo.RemoveAt(exeAt); todo.Add(e); }
            st.Updating = true;
            SaveState(st);
            string cache = Path.Combine(GameDir, ".lr2-update");
            Directory.CreateDirectory(cache);
            long total = 0, done = 0;
            foreach (var f in todo) foreach (var p in f.Pieces) total += p.Size;
            int idx = 0;
            foreach (var f in todo)
            {
                idx++;
                var paths = new List<string>();
                string installed = Full(f.Path);
                long offset = 0;
                foreach (var p in f.Pieces)
                {
                    if (Cancel) throw new OperationCanceledException();
                    long at = offset;
                    offset += p.Size;
                    string pp = Path.Combine(cache, p.Sha256 + ".piece");
                    paths.Add(pp);
                    if (File.Exists(pp) && new FileInfo(pp).Length == p.Size && Sha256Of(pp, null) == p.Sha256) { done += p.Size; Progress(done, total); continue; }
                    // an unchanged piece of a changed file is taken from the installed copy instead of downloaded again
                    Status(string.Format("Checking {0} of {1}: {2}", idx, todo.Count, f.Path));
                    if (FromOld(installed, at, p, pp + ".old"))
                    {
                        if (File.Exists(pp)) File.Delete(pp);
                        File.Move(pp + ".old", pp);
                        done += p.Size; Progress(done, total);
                        continue;
                    }
                    for (int attempt = 1; ; attempt++)
                    {
                        Status(string.Format("Downloading {0} of {1}: {2}{3}", idx, todo.Count, f.Path, attempt > 1 ? " (try " + attempt + ")" : ""));
                        string part = pp + ".part";
                        bool whole = File.Exists(part) && new FileInfo(part).Length >= p.Size;
                        if (!whole)
                        {
                            // a dropped download keeps its .part and the next try asks only for the rest (HTTP Range)
                            try { Download(p.Url, part, p.Size, done, total); }
                            catch (Exception) { if (attempt >= 6 || Cancel) throw; Thread.Sleep(Math.Min(2000 * attempt, 10000)); continue; }
                        }
                        string h = Sha256Of(part, null);
                        if (h != p.Sha256) { File.Delete(part); if (attempt >= 6) throw new InvalidDataException("piece check failed: " + f.Path); continue; }
                        if (File.Exists(pp)) File.Delete(pp);
                        File.Move(pp + ".part", pp);
                        break;
                    }
                    done += p.Size;
                    Progress(done, total);
                }
                Status("Installing " + f.Path);
                string full = Full(f.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(full));
                string tmp = full + ".lr2new";
                using (var o = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                    foreach (string pp in paths)
                        using (var i = File.OpenRead(pp)) i.CopyTo(o, 1 << 20);
                if (Sha256Of(tmp, null) != f.Sha256) { File.Delete(tmp); throw new InvalidDataException("file check failed: " + f.Path); }
                if (File.Exists(full)) File.Delete(full);
                File.Move(tmp, full);
                foreach (string pp in paths) { try { File.Delete(pp); } catch { } }
            }
        }

        /// <summary>
        /// Copies piece <paramref name="p"/> from the installed older copy of a file when the bytes at the same offset have the
        /// same SHA-256, so an update downloads only the pieces that changed. False (and nothing left behind) otherwise.
        /// </summary>
        private static bool FromOld(string oldFile, long offset, Piece p, string to)
        {
            bool ok = false;
            try
            {
                var fi = new FileInfo(oldFile);
                if (!fi.Exists || fi.Length < offset + p.Size) return false;
                using (var sha = SHA256.Create())
                using (var i = new FileStream(oldFile, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20))
                using (var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                    i.Seek(offset, SeekOrigin.Begin);
                    var buf = new byte[1 << 20];
                    long left = p.Size;
                    while (left > 0)
                    {
                        int n = i.Read(buf, 0, (int)Math.Min(buf.Length, left));
                        if (n <= 0) break;
                        sha.TransformBlock(buf, 0, n, null, 0);
                        o.Write(buf, 0, n);
                        left -= n;
                    }
                    sha.TransformFinalBlock(buf, 0, 0);
                    ok = left == 0 && Hex(sha.Hash) == p.Sha256;
                }
            }
            catch { ok = false; }
            if (!ok) { try { File.Delete(to); } catch { } }
            return ok;
        }

        /// <param name="max">The size the release lists; an answer that goes on after it is stopped.</param>
        private void Download(string url, string to, long max, long doneBefore, long total)
        {
            long have = File.Exists(to) ? new FileInfo(to).Length : 0;
            var req = WebRequest.Create(url);
            req.Timeout = 60000;
            var http = req as HttpWebRequest;
            if (http != null)
            {
                http.UserAgent = "LR2-Launcher/1.0"; http.ReadWriteTimeout = 60000; http.AllowAutoRedirect = true;
                if (have > 0) http.AddRange(have);
            }
            using (var resp = req.GetResponse())
            {
                if (!_localTest) OnlyHttps(resp);
                var hr = resp as HttpWebResponse;
                bool append = have > 0 && hr != null && hr.StatusCode == HttpStatusCode.PartialContent;
                if (!append) have = 0;
                using (var s = resp.GetResponseStream())
                using (var o = new FileStream(to, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
                {
                var buf = new byte[1 << 20];
                int n; long got = have;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (Cancel) throw new OperationCanceledException();
                    if (got + n > max) throw new InvalidDataException("more data than the release lists");
                    o.Write(buf, 0, n);
                    got += n;
                    Progress(doneBefore + got, total);
                }
                }
            }
        }

        /// <summary>Records the installed files and removes files an older version managed that this one no longer has.</summary>
        public void Finish(Manifest m, InstalledState old)
        {
            var now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in m.Files) now.Add(f.Path);
            foreach (var f in old.Files)
                if (!now.Contains(f.Path)) { try { File.Delete(Full(f.Path)); } catch { } }
            var st = new InstalledState { Version = m.Version };
            foreach (var f in m.Files)
            {
                try { File.Delete(Full(f.Path) + ".lr2new"); } catch { }   // left by an update that was stopped while installing
                var fi = new FileInfo(Full(f.Path));
                st.Files.Add(new InstalledFile { Path = f.Path, Size = fi.Length, Ticks = fi.LastWriteTimeUtc.Ticks, Sha256 = f.Sha256 });
            }
            SaveState(st);
            try { Directory.Delete(Path.Combine(GameDir, ".lr2-update"), true); } catch { }
        }
    }

    public class LauncherForm : Form
    {
        private readonly Label _title = new Label();
        private readonly Label _status = new Label();
        private readonly Label _version = new Label();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly Button _play = new Button();
        private readonly Button _check = new Button();
        private readonly Updater _up;
        private Manifest _latest;
        private volatile bool _midUpdate;
        private Thread _worker;

        private static readonly Color Bg = Color.FromArgb(18, 20, 24);
        private static readonly Color Accent = Color.FromArgb(244, 172, 60);

        public LauncherForm()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _up = new Updater(Path.Combine(baseDir, "Lead Rush II"));
            Text = "Lead Rush II Launcher";
            ClientSize = new Size(640, 300);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Bg;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 10f);

            _title.Text = "LEAD RUSH II";
            _title.Font = new Font("Segoe UI", 28f, FontStyle.Bold);
            _title.ForeColor = Color.White;
            _title.SetBounds(28, 22, 580, 56);
            _version.ForeColor = Color.FromArgb(150, 155, 165);
            _version.SetBounds(32, 80, 580, 24);
            _status.ForeColor = Color.FromArgb(210, 214, 220);
            _status.SetBounds(32, 140, 580, 44);
            _bar.SetBounds(32, 190, 576, 14);
            _bar.Maximum = 1000;
            Style(_play, "PLAY", true);
            _play.SetBounds(438, 226, 170, 52);
            _play.Click += delegate { Play(); };
            Style(_check, "CHECK FOR UPDATES", false);
            _check.SetBounds(32, 226, 220, 52);
            _check.Click += delegate { StartCheck(); };
            Controls.AddRange(new Control[] { _title, _version, _status, _bar, _play, _check });

            string exe = Path.Combine(_up.GameDir, "Lead Rush II.exe");
            try { if (File.Exists(exe)) Icon = Icon.ExtractAssociatedIcon(exe); } catch { }
            _up.Status = s => Ui(() => _status.Text = s);
            _up.Progress = (d, t) => Ui(() => _bar.Value = t > 0 ? (int)Math.Min(1000, d * 1000 / t) : 0);
            FormClosing += (s, e) => { _up.Cancel = true; };
            Shown += delegate { StartCheck(); };
        }

        private void Style(Button b, string text, bool primary)
        {
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderSize = 0;
            b.BackColor = primary ? Accent : Color.FromArgb(40, 44, 52);
            b.ForeColor = primary ? Color.FromArgb(20, 20, 20) : Color.White;
            b.Font = new Font("Segoe UI", primary ? 15f : 10f, FontStyle.Bold);
            b.Cursor = Cursors.Hand;
        }

        private void Ui(Action a)
        {
            if (IsDisposed) return;
            try { if (InvokeRequired) BeginInvoke(a); else a(); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
        }

        private bool Installed { get { return File.Exists(Path.Combine(_up.GameDir, "Lead Rush II.exe")); } }

        /// <summary>Installed and no update stopped halfway (that would start old and new files mixed).</summary>
        private bool Playable { get { return Installed && !_midUpdate; } }

        private void StartCheck()
        {
            if (_worker != null && _worker.IsAlive) return;
            _play.Enabled = false;
            _check.Enabled = false;
            _worker = new Thread(Work) { IsBackground = true };
            _worker.Start();
        }

        private void Work()
        {
            var state = _up.LoadState();
            _midUpdate = state.Updating;
            Ui(() => _version.Text = "Installed: " + (Installed ? (state.Version ?? "unknown version") : "not yet") + "   (launcher " + Updater.Mine + ")");
            _up.Status("Looking for updates...");
            string err;
            _latest = _up.FetchLatest(out err);
            if (_latest == null)
            {
                _up.Status(err + (Playable ? " You can still play the installed version." : _midUpdate ? " An update was stopped halfway; it finishes once GitHub can be reached." : ""));
                Ui(() => { _play.Enabled = Playable; _check.Enabled = true; });
                return;
            }
            try
            {
                string restart = null;
                try { restart = _up.UpdateLauncher(_latest); }
                catch (Exception ex) { _up.Status("Launcher update skipped (" + ex.Message + ")."); Thread.Sleep(1200); }
                if (restart != null)
                {
                    _up.Status("Launcher updated; restarting...");
                    Ui(() => { Program.ReleaseLock(); Process.Start(restart, "--after-update"); Close(); });
                    return;
                }
                if (Updater.NeedsNewLauncher(_latest))
                {
                    _up.Status("Update " + _latest.Version + " needs a newer launcher: download LR2Launcher.exe from github.com/" + Updater.Repo + "/releases");
                    Ui(() => { _play.Enabled = Playable; _check.Enabled = true; });
                    return;
                }
                var todo = _up.Plan(_latest, state);
                if (todo.Count == 0)
                {
                    if (state.Version != _latest.Version || state.Updating || _up.Rehashed) _up.Finish(_latest, state);
                    _midUpdate = false;
                    _up.Status("Up to date (" + _latest.Version + ").");
                }
                else
                {
                    long bytes = 0;
                    foreach (var f in todo) foreach (var p in f.Pieces) bytes += p.Size;
                    if (_up.GameRunning())
                    {
                        _up.Status("Update " + _latest.Version + " is ready: close Lead Rush II, then press CHECK FOR UPDATES.");
                        Ui(() => { _play.Enabled = false; _check.Enabled = true; });
                        return;
                    }
                    long need = _up.SpaceNeeded(todo), free = _up.FreeSpace();
                    if (free < need)
                    {
                        _up.Status(string.Format("Not enough disk space: the update needs {0:F1} GB free, the drive has {1:F1} GB.", need / 1073741824.0, free / 1073741824.0));
                        Ui(() => { _play.Enabled = Playable; _check.Enabled = true; });
                        return;
                    }
                    _up.Status(string.Format("Update {0}: {1} files changed ({2:F1} GB at most; parts you already have are not downloaded again).", _latest.Version, todo.Count, bytes / 1073741824.0));
                    Thread.Sleep(800);
                    _midUpdate = true;
                    _up.Apply(_latest, todo, state);
                    _up.Finish(_latest, state);
                    _midUpdate = false;
                    _up.Status("Updated to " + _latest.Version + ".");
                }
                Ui(() => { _version.Text = "Installed: " + _latest.Version + (string.IsNullOrEmpty(_latest.Notes) ? "" : "   " + _latest.Notes); _bar.Value = 1000; });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { _up.Status("Update stopped: " + ex.Message + " Press CHECK FOR UPDATES to resume."); }
            Ui(() => { _play.Enabled = Playable; _check.Enabled = true; });
        }

        private void Play()
        {
            string exe = Path.Combine(_up.GameDir, "Lead Rush II.exe");
            if (!File.Exists(exe)) { _status.Text = "The game is not installed yet."; return; }
            if (_midUpdate) { _status.Text = "Finish the update first: press CHECK FOR UPDATES."; return; }
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = _up.GameDir, UseShellExecute = false });
            Close();
        }
    }

    public static class Program
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);

        private static Mutex _lock;

        /// <summary>One launcher at a time: two would write the same files.</summary>
        private static bool TakeLock(bool wait)
        {
            _lock = new Mutex(false, "Local\\LR2Launcher.TokeyLeadRushII");
            try { return _lock.WaitOne(wait ? 20000 : 0); }
            catch (AbandonedMutexException) { return true; }
        }

        public static void ReleaseLock()
        {
            try { if (_lock != null) _lock.ReleaseMutex(); } catch { }
        }

        [STAThread]
        public static int Main(string[] args)
        {
            bool afterUpdate = Array.IndexOf(args, "--after-update") >= 0;
            try { string old = Process.GetCurrentProcess().MainModule.FileName + ".old"; if (File.Exists(old)) { if (afterUpdate) Thread.Sleep(500); File.Delete(old); } } catch { }
            bool check = args.Length > 0 && args[0] == "--check";
            if (check) AttachConsole(-1);
            if (!TakeLock(afterUpdate))
            {
                if (check) Console.WriteLine("another launcher is running");
                else MessageBox.Show("The Lead Rush II launcher is already open.", "Lead Rush II Launcher");
                return 3;
            }
            // headless check for the developer: LR2Launcher.exe --check prints what an update would do and exits; --check --update also installs it
            if (check)
            {
                var up = new Updater(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Lead Rush II"));
                up.Status = s => Console.WriteLine(s);
                string err;
                var m = up.FetchLatest(out err);
                if (m == null) { Console.WriteLine(err); return 2; }
                if (Updater.NeedsNewLauncher(m)) { Console.WriteLine("release " + m.Version + " needs a newer launcher"); return 4; }
                var state = up.LoadState();
                var todo = up.Plan(m, state);
                long bytes = 0;
                foreach (var f in todo) foreach (var p in f.Pieces) bytes += p.Size;
                Console.WriteLine("latest " + m.Version + ": " + todo.Count + " files to update, " + bytes + " bytes; launcher " + Updater.Mine +
                    (m.Launcher != null ? ", release launcher " + m.Launcher.Version : "") + (state.Updating ? "; an update was stopped halfway" : ""));
                if (args.Length > 1 && args[1] == "--update")
                {
                    if (up.GameRunning()) { Console.WriteLine("the game is running: close it first"); return 5; }
                    long need = up.SpaceNeeded(todo), free = up.FreeSpace();
                    if (free < need) { Console.WriteLine("not enough disk space: need " + need + ", free " + free); return 6; }
                    if (todo.Count > 0) up.Apply(m, todo, state);
                    up.Finish(m, state);
                    Console.WriteLine("installed " + m.Version);
                }
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
            ReleaseLock();
            return 0;
        }
    }
}
