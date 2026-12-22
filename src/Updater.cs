using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;

namespace ULink
{
    /// <summary>What GitHub says about the newest release.</summary>
    class Release
    {
        public Version Version; public string Tag, Sha256;

        /// <summary>Null when the answer is unusable, or the exe is not attached yet (the build takes a few minutes).</summary>
        public static Release Parse(string json)
        {
            Match t = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"(v(\\d+\\.\\d+(?:\\.\\d+)?))\""); if (!t.Success) return null;
            Match a = Regex.Match(json, "\"name\"\\s*:\\s*\"ULink\\.exe\""); if (!a.Success) return null;
            Match h = new Regex("\"digest\"\\s*:\\s*\"sha256:([0-9a-fA-F]{64})\"").Match(json, a.Index); if (!h.Success) return null;
            return new Release { Tag = t.Groups[1].Value, Version = Norm(new Version(t.Groups[2].Value)), Sha256 = h.Groups[1].Value.ToLowerInvariant() };
        }
        public static Version Norm(Version v) { return new Version(v.Major, v.Minor, Math.Max(0, v.Build)); }
    }

    /// <summary>
    /// Looks for a newer release on GitHub, downloads it next to the running exe, checks it, and swaps the files.
    /// Windows lets a running exe be renamed, so the old one steps aside and is removed at the next start.
    /// </summary>
    class Updater
    {
        const string Latest = "https://api.github.com/repos/Sabole023/ULink/releases/latest", Files = "https://github.com/Sabole023/ULink/releases/download/";
        public static readonly Version Current = Release.Norm(typeof(Updater).Assembly.GetName().Version);

        readonly Store store; readonly string exe; readonly bool mayInstall; int busy; DateTime statusUntil; string status;
        public volatile bool Ready; // the new exe is in place, only a restart is missing
        public bool Asked;          // the person pressed the button, so restart without waiting
        /// <summary>Raised on a worker thread.</summary>
        public event Action Changed;

        public Updater(Store s, string exePath, bool install) { store = s; exe = exePath; mayInstall = install; }
        static string Beside(string exe, string tag) { return Path.Combine(Path.GetDirectoryName(exe), Path.GetFileNameWithoutExtension(exe) + tag + ".exe"); }

        /// <summary>Short text for the panel, or null when there is nothing to say.</summary>
        public string Status { get { return DateTime.UtcNow < statusUntil ? status : null; } }
        void Say(string t, int seconds) { status = t; statusUntil = DateTime.UtcNow.AddSeconds(seconds); var c = Changed; if (c != null) c(); }

        public void Check(bool asked)
        {
            if (Ready || Interlocked.Exchange(ref busy, 1) == 1) return;
            Asked = asked; if (asked) Say(L.T("Checking…", "Đang kiểm tra…"), 60);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Work(asked); }
                catch (WebException) { if (asked) Say(L.T("Can't reach GitHub", "Không kết nối được"), 8); }
                catch (UnauthorizedAccessException) { Say(L.T("Folder is read-only", "Thư mục không cho ghi"), 12); }
                catch (Exception e) { Program.Log(e); if (asked) Say(L.T("Update failed", "Cập nhật lỗi"), 8); }
                finally { Interlocked.Exchange(ref busy, 0); }
            });
        }

        void Work(bool asked)
        {
            ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; // TLS 1.2, not the default on older .NET
            string json; using (var r = Open(Latest)) using (var t = new StreamReader(r.GetResponseStream())) json = t.ReadToEnd();
            store.Set("update.last", DateTime.UtcNow.ToString("s"));
            Release rel = Release.Parse(json);
            if (rel == null || rel.Version <= Current) { if (asked) Say(L.T("Up to date", "Đã mới nhất"), 6); return; }
            if (!mayInstall) { Say(rel.Tag, 8); return; }

            Say(L.T("Updating to ", "Đang cập nhật ") + rel.Version.ToString(2) + "…", 180);
            string fresh = Beside(exe, ".new"), old = Beside(exe, ".old");
            try
            {
                using (var r = Open(Files + rel.Tag + "/ULink.exe")) using (var i = r.GetResponseStream()) using (var o = File.Create(fresh)) i.CopyTo(o);
                Verify(fresh, rel);
                File.Delete(old); File.Move(exe, old);
                try { File.Move(fresh, exe); } catch { File.Move(old, exe); throw; }
            }
            finally { try { File.Delete(fresh); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            Ready = true; Say(L.T("Restarting…", "Đang khởi động lại…"), 60);
        }

        static WebResponse Open(string url)
        {
            var q = (HttpWebRequest)WebRequest.Create(url); q.UserAgent = "ULink/" + Current; q.Timeout = 20000; q.ReadWriteTimeout = 30000;
            return q.GetResponse();
        }

        /// <summary>The file must match the checksum GitHub published and really be a newer ULink.</summary>
        public static void Verify(string file, Release rel)
        {
            using (var sha = SHA256.Create()) using (var f = File.OpenRead(file))
                if (BitConverter.ToString(sha.ComputeHash(f)).Replace("-", "").ToLowerInvariant() != rel.Sha256) throw new InvalidDataException("The downloaded update does not match its checksum");
            var info = FileVersionInfo.GetVersionInfo(file); var v = new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
            if (info.ProductName != "ULink" || v <= Current) throw new InvalidDataException("The downloaded update is not a newer ULink: " + info.ProductName + " " + v);
        }

        /// <summary>Removes what the last update left behind. The old process may need a moment to go away.</summary>
        public static void CleanUp(string exe)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int i = 0; i < 10; i++)
                    try { File.Delete(Beside(exe, ".old")); File.Delete(Beside(exe, ".new")); return; }
                    catch (IOException) { Thread.Sleep(1000); } catch (UnauthorizedAccessException) { Thread.Sleep(1000); }
            });
        }
    }
}
