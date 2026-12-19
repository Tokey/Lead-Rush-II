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
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("Lead Rush II Launcher")]
[assembly: System.Reflection.AssemblyProduct("Lead Rush II")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]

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

        private static WebClient Client()
        {
            var c = new WebClient();
            c.Headers[HttpRequestHeader.UserAgent] = "LR2-Launcher/1.0";
            return c;
        }

        /// <summary>The newest public release and its manifest, or null when there is none or GitHub cannot be reached.</summary>
        public Manifest FetchLatest(out string error)
        {
            error = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;   // TLS 1.2
                // developer test: LR2_LAUNCHER_MANIFEST=<path or URL of a manifest> skips GitHub (publish_release.py --local)
                string local = Environment.GetEnvironmentVariable("LR2_LAUNCHER_MANIFEST");
                if (!string.IsNullOrEmpty(local))
                    using (var c = Client()) return Json.Read<Manifest>(c.DownloadData(local));
                byte[] list;
                using (var c = Client())
                {
                    c.Headers[HttpRequestHeader.Accept] = "application/vnd.github+json";
                    list = c.DownloadData("https://api.github.com/repos/" + Repo + "/releases?per_page=30");
                }
                var releases = Json.Read<List<Release>>(list);
                foreach (var r in releases)
                {
                    if (r.Draft || r.Prerelease || r.Tag == null || !r.Tag.StartsWith(TagPrefix, StringComparison.OrdinalIgnoreCase)) continue;
                    if (r.Assets == null) continue;
                    foreach (var a in r.Assets)
                        if (a.Name == ManifestName)
                            using (var c = Client()) return Json.Read<Manifest>(c.DownloadData(a.Url));
                }
                error = "No public release yet.";
                return null;
            }
            catch (Exception ex) { error = "Could not reach GitHub (" + ex.Message + ")."; return null; }
        }

        public InstalledState LoadState()
        {
            string p = Path.Combine(GameDir, StateName);
            try { if (File.Exists(p)) return Json.Read<InstalledState>(File.ReadAllBytes(p)); } catch { }
            return new InstalledState();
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
            string full = Path.GetFullPath(Path.Combine(GameDir, rel.Replace('/', Path.DirectorySeparatorChar)));
            if (!full.StartsWith(Path.GetFullPath(GameDir), StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("bad path in manifest: " + rel);
            return full;
        }

        /// <summary>The files whose installed copy differs from the manifest (by size, then by hash when the file changed on disk).</summary>
        public List<GameFile> Plan(Manifest m, InstalledState st)
        {
            var known = new Dictionary<string, InstalledFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var f in st.Files) known[f.Path] = f;
            var todo = new List<GameFile>();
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
                string h = Sha256Of(full, null);
                if (!string.Equals(h, f.Sha256, StringComparison.OrdinalIgnoreCase)) todo.Add(f);
            }
            return todo;
        }

        /// <summary>Downloads and installs the files in <paramref name="todo"/>; pieces are kept until a file is complete, so a stopped update resumes.</summary>
        public void Apply(Manifest m, List<GameFile> todo)
        {
            string cache = Path.Combine(GameDir, ".lr2-update");
            Directory.CreateDirectory(cache);
            long total = 0, done = 0;
            foreach (var f in todo) foreach (var p in f.Pieces) total += p.Size;
            int idx = 0;
            foreach (var f in todo)
            {
                idx++;
                var paths = new List<string>();
                foreach (var p in f.Pieces)
                {
                    if (Cancel) throw new OperationCanceledException();
                    string pp = Path.Combine(cache, p.Sha256 + ".piece");
                    paths.Add(pp);
                    if (File.Exists(pp) && new FileInfo(pp).Length == p.Size && Sha256Of(pp, null) == p.Sha256) { done += p.Size; Progress(done, total); continue; }
                    for (int attempt = 1; ; attempt++)
                    {
                        Status(string.Format("Downloading {0} of {1}: {2}{3}", idx, todo.Count, f.Path, attempt > 1 ? " (try " + attempt + ")" : ""));
                        try { Download(p.Url, pp + ".part", done, total); }
                        catch (Exception) { if (attempt >= 4 || Cancel) throw; Thread.Sleep(1500 * attempt); continue; }
                        string h = Sha256Of(pp + ".part", null);
                        if (h != p.Sha256) { File.Delete(pp + ".part"); if (attempt >= 4) throw new InvalidDataException("piece check failed: " + f.Path); continue; }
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

        private void Download(string url, string to, long doneBefore, long total)
        {
            var req = WebRequest.Create(url);
            req.Timeout = 60000;
            var http = req as HttpWebRequest;
            if (http != null) { http.UserAgent = "LR2-Launcher/1.0"; http.ReadWriteTimeout = 60000; http.AllowAutoRedirect = true; }
            using (var resp = req.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var o = new FileStream(to, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20))
            {
                var buf = new byte[1 << 20];
                int n; long got = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    if (Cancel) throw new OperationCanceledException();
                    o.Write(buf, 0, n);
                    got += n;
                    Progress(doneBefore + got, total);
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
            Ui(() => _version.Text = "Installed: " + (Installed ? (state.Version ?? "unknown version") : "not yet"));
            _up.Status("Looking for updates...");
            string err;
            _latest = _up.FetchLatest(out err);
            if (_latest == null)
            {
                _up.Status(err + (Installed ? " You can still play the installed version." : ""));
                Ui(() => { _play.Enabled = Installed; _check.Enabled = true; });
                return;
            }
            try
            {
                var todo = _up.Plan(_latest, state);
                if (todo.Count == 0)
                {
                    if (state.Version != _latest.Version) _up.Finish(_latest, state);
                    _up.Status("Up to date (" + _latest.Version + ").");
                }
                else
                {
                    long bytes = 0;
                    foreach (var f in todo) foreach (var p in f.Pieces) bytes += p.Size;
                    _up.Status(string.Format("Update {0}: {1} files, {2:F1} GB to download.", _latest.Version, todo.Count, bytes / 1073741824.0));
                    Thread.Sleep(800);
                    _up.Apply(_latest, todo);
                    _up.Finish(_latest, state);
                    _up.Status("Updated to " + _latest.Version + ".");
                }
                Ui(() => { _version.Text = "Installed: " + _latest.Version + (string.IsNullOrEmpty(_latest.Notes) ? "" : "   " + _latest.Notes); _bar.Value = 1000; });
            }
            catch (OperationCanceledException) { return; }
            catch (Exception ex) { _up.Status("Update stopped: " + ex.Message + " Press CHECK FOR UPDATES to resume."); }
            Ui(() => { _play.Enabled = Installed; _check.Enabled = true; });
        }

        private void Play()
        {
            string exe = Path.Combine(_up.GameDir, "Lead Rush II.exe");
            if (!File.Exists(exe)) { _status.Text = "The game is not installed yet."; return; }
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = _up.GameDir, UseShellExecute = false });
            Close();
        }
    }

    public static class Program
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] private static extern bool AttachConsole(int pid);

        [STAThread]
        public static int Main(string[] args)
        {
            // headless check for the developer: LR2Launcher.exe --check prints what an update would do and exits; --check --update also installs it
            if (args.Length > 0 && args[0] == "--check")
            {
                AttachConsole(-1);
                var up = new Updater(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Lead Rush II"));
                up.Status = s => Console.WriteLine(s);
                string err;
                var m = up.FetchLatest(out err);
                if (m == null) { Console.WriteLine(err); return 2; }
                var todo = up.Plan(m, up.LoadState());
                long bytes = 0;
                foreach (var f in todo) foreach (var p in f.Pieces) bytes += p.Size;
                Console.WriteLine("latest " + m.Version + ": " + todo.Count + " files to update, " + bytes + " bytes");
                if (args.Length > 1 && args[1] == "--update")
                {
                    var old = up.LoadState();
                    up.Apply(m, todo);
                    up.Finish(m, old);
                    Console.WriteLine("installed " + m.Version);
                }
                return 0;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new LauncherForm());
            return 0;
        }
    }
}
