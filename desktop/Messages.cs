using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace XiaobaDesktop
{
    internal sealed class Notice
    {
        public string source { get; set; }
        public string title { get; set; }
        public string text { get; set; }
        public string state { get; set; }
        public string url { get; set; }
        public string threadId { get; set; }

        internal string Status
        {
            get { return state == "failed" ? "失败" : state == "running" ? "进行中" : state == "waiting" ? "待处理" : "已完成"; }
        }

        internal string SourceCaption(Uri link)
        {
            return threadId != null ? "打开 Codex 对话" : "打开 " + link.IdnHost;
        }

        internal Uri SourceLink()
        {
            Guid id;
            if (source == "Codex" && url == null && Guid.TryParseExact(threadId, "D", out id) && id != Guid.Empty)
                return new Uri("codex://threads/" + id.ToString("D"));
            Uri link;
            return !String.IsNullOrWhiteSpace(url) && url.Length <= 2048 &&
                Uri.TryCreate(url, UriKind.Absolute, out link) &&
                (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp) &&
                link.Host.Length > 0 && link.UserInfo.Length == 0 ? link : null;
        }

        internal bool OpenSource()
        {
            var link = SourceLink();
            if (link == null) return false;
            try { Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true }); return true; }
            catch (Win32Exception) { MessageBox.Show("Windows 未能打开这条消息的链接。", "小巴桌宠"); }
            return false;
        }

        public bool Valid()
        {
            return !String.IsNullOrWhiteSpace(source) && source.Length <= 64 &&
                !String.IsNullOrWhiteSpace(title) && title.Length <= 120 &&
                text != null && text.Length <= 1500 &&
                new[] { "running", "waiting", "review", "failed" }.Contains(state) &&
                (url == null || SourceLink() != null) &&
                (threadId == null || (url == null && SourceLink() != null));
        }
    }

    internal static class Messages
    {
        internal static readonly string Home = Profile.Home;
        internal static readonly string Inbox = Path.Combine(Home, "inbox");
        internal static readonly string History = Path.Combine(Home, "history");
        private static readonly string ReadHistory = Path.Combine(Home, "read");
        private static readonly string QuietFile = Path.Combine(Home, "quiet-until.txt");
        internal static DateTime QuietUntil()
        {
            try
            {
                long ticks;
                if (File.Exists(QuietFile) && long.TryParse(File.ReadAllText(QuietFile), out ticks)
                    && ticks > 0 && ticks <= DateTime.MaxValue.Ticks)
                    return new DateTime(ticks, DateTimeKind.Utc);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return DateTime.MinValue;
        }

        internal static void SetQuiet(DateTime until)
        {
            Directory.CreateDirectory(Home);
            string tmp = QuietFile + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmp, until.Ticks.ToString(CultureInfo.InvariantCulture));
                if (File.Exists(QuietFile)) File.Replace(tmp, QuietFile, null);
                else File.Move(tmp, QuietFile);
            }
            finally { if (File.Exists(tmp)) File.Delete(tmp); }
        }

        private static Notice Decode(Dictionary<string, object> fields, bool stored)
        {
            if (fields == null) return null;
            var keys = new[] { "source", "title", "text", "state", "url" };
            if (fields.Any(kv => (!keys.Contains(kv.Key) && !(stored && kv.Key == "threadId")) ||
                (!(kv.Value is string) && !(stored && kv.Value == null && (kv.Key == "url" || kv.Key == "threadId")))))
                return null;
            object value;
            var n = new Notice {
                source = fields.TryGetValue("source", out value) ? (string)value : null,
                title = fields.TryGetValue("title", out value) ? (string)value : null,
                text = fields.TryGetValue("text", out value) ? (string)value : "",
                state = fields.TryGetValue("state", out value) ? (string)value : "review",
                url = fields.TryGetValue("url", out value) ? (string)value : null,
                threadId = fields.TryGetValue("threadId", out value) ? (string)value : null
            };
            return n.Valid() ? n : null;
        }

        internal static Notice FromInput(Stream input, bool codex)
        {
            // Stop may include long replies. Drain the pipe but bound memory and never log it.
            int limit = codex ? 1024 * 1024 : 32768;
            byte[] data = new byte[limit + 1];
            int size = 0, n;
            while (size < data.Length && (n = input.Read(data, size, data.Length - size)) > 0) size += n;
            if (size > limit)
            {
                input.CopyTo(Stream.Null);
                return codex ? Completion(null) : null;
            }
            try
            {
                var json = new UTF8Encoding(false, true).GetString(data, 0, size).TrimStart('\uFEFF');
                var fields = new JavaScriptSerializer { RecursionLimit = 24 }.DeserializeObject(json)
                    as Dictionary<string, object>;
                if (fields == null) return null;
                object value;
                if (codex)
                {
                    if (fields.TryGetValue("hook_event_name", out value) && value as string != "Stop") return null;
                    return Completion(fields.TryGetValue("session_id", out value) ? value as string : null);
                }
                return Decode(fields, false);
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
            catch (FormatException) { return null; }
            catch (OverflowException) { return null; }
        }

        private static Notice Completion(string session)
        {
            Guid id;
            bool valid = Guid.TryParseExact(session, "D", out id) && id != Guid.Empty;
            return new Notice { source = "Codex", title = "Codex 已回答", state = "review",
                text = valid ? "点击下方按钮继续这段对话。" : "可以回到 Codex 查看这次回复。",
                threadId = valid ? id.ToString("D") : null };
        }

        internal static string Next(out Notice notice, ISet<string> deferred = null)
        {
            notice = null;
            Directory.CreateDirectory(Inbox);
            foreach (var file in Directory.GetFiles(Inbox, "*.json").OrderBy(p => p, StringComparer.Ordinal))
            {
                if (deferred != null && deferred.Contains(file)) continue;
                try
                {
                    notice = Read(file);
                    if (notice != null) return file;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return null;
        }

        internal static bool HasUnread()
        {
            foreach (var folder in new[] { Inbox, History })
                if (Directory.Exists(folder))
                    foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                        if (ReadEntry(file, Path.GetFileNameWithoutExtension(file)) != null) return true;
            return false;
        }

        internal static void MarkAsRead(string id)
        {
            string name = id + ".json";
            Directory.CreateDirectory(ReadHistory);
            var dest = Path.Combine(ReadHistory, name);
            if (File.Exists(dest)) return;
            var queued = Path.Combine(Inbox, name);
            var source = File.Exists(queued) ? queued : Path.Combine(History, name);
            File.Move(source, dest);
        }

        internal static void Archive(string file)
        {
            Directory.CreateDirectory(History);
            File.Move(file, Path.Combine(History, Path.GetFileName(file)));
        }

        internal static void SilencePending()
        {
            if (!Directory.Exists(Inbox)) return;
            foreach (string file in Directory.GetFiles(Inbox, "*.json"))
            {
                try { Archive(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        internal static List<HistoryEntry> Recent(int count)
        {
            var files = new[] { Inbox, History }.Where(Directory.Exists)
                .SelectMany(folder => Directory.GetFiles(folder, "*.json"))
                .OrderByDescending(path => Path.GetFileName(path), StringComparer.Ordinal);
            var found = new List<HistoryEntry>();
            var seen = new HashSet<string>();
            foreach (var file in files)
            {
                string key = Path.GetFileNameWithoutExtension(file);
                if (seen.Contains(key)) continue;
                var entry = ReadEntry(file, key);
                if (entry == null) continue;
                seen.Add(key);
                found.Add(entry);
                if (found.Count == count) break;
            }
            return found;
        }

        private static HistoryEntry ReadEntry(string file, string key)
        {
            try
            {
                var notice = Read(file);
                if (notice == null) return null;
                long ticks;
                int dash = key.IndexOf('-');
                var stamp = dash > 0 && long.TryParse(key.Substring(0, dash), out ticks) &&
                    ticks > 0 && ticks <= DateTime.MaxValue.Ticks
                    ? new DateTime(ticks, DateTimeKind.Utc) : File.GetLastWriteTimeUtc(file);
                return new HistoryEntry { Id = key, Notice = notice, ReceivedUtc = stamp };
            }
            catch (IOException) { return null; }
            catch (UnauthorizedAccessException) { return null; }
        }

        // Scan in lifecycle order so an atomic move never makes an entry disappear from a search.
        internal static List<HistoryEntry> LoadHistory(Dictionary<string, HistoryEntry> cache)
        {
            var entries = new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
            foreach (var folder in new[] { Inbox, History, ReadHistory })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                {
                    string key = Path.GetFileNameWithoutExtension(file);
                    HistoryEntry entry;
                    bool unread = folder != ReadHistory;
                    if (!cache.TryGetValue(key, out entry) || entry.Unread != unread)
                    {
                        entry = ReadEntry(file, key);
                        if (entry == null) continue;
                        entry.Unread = unread;
                    }
                    entries[key] = entry;
                }
            }
            cache.Clear();
            foreach (var item in entries) cache[item.Key] = item.Value;
            return entries.Values.OrderByDescending(e => e.ReceivedUtc).ThenByDescending(e => e.Id, StringComparer.Ordinal).ToList();
        }

        internal static bool Send(Notice notice)
        {
            if (!notice.Valid()) throw new ArgumentException("Invalid notification");
            bool silent = QuietUntil() > DateTime.UtcNow;
            var folder = silent ? History : Inbox;
            Directory.CreateDirectory(folder);
            string key = DateTime.UtcNow.Ticks.ToString("D19") + "-" + Guid.NewGuid().ToString("N");
            string file = Path.Combine(folder, key);
            try
            {
                File.WriteAllText(file + ".tmp", new JavaScriptSerializer().Serialize(notice), new UTF8Encoding(false));
                File.Move(file + ".tmp", file + ".json");
            }
            finally { if (File.Exists(file + ".tmp")) File.Delete(file + ".tmp"); }
            return !silent;
        }

        internal static Notice Read(string file)
        {
            Notice n = null;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                using (var reader = new StreamReader(stream, new UTF8Encoding(false, true)))
                {
                    if (stream.Length <= 32768)
                        n = Decode(new JavaScriptSerializer { RecursionLimit = 24 }
                            .DeserializeObject(reader.ReadToEnd()) as Dictionary<string, object>, true);
                }
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
            catch (InvalidCastException) { }
            if (n != null) return n;
            // Only a completed read with invalid data is quarantined. Transient IO errors propagate.
            try { File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".invalid"); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return null;
        }
    }

    internal sealed class HistoryEntry
    {
        internal string Id;
        internal Notice Notice;
        internal bool Unread = true;
        public string Badge { get { return (Unread ? "● 未读 · " : "") + Notice.Status; } }
        internal DateTime ReceivedUtc;
        public string Title { get { return Notice.title; } }
        public string Source { get { return Notice.source; } }
        public string Received { get { return ReceivedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture); } }
        public string Body { get { return Notice.text; } }
        public override string ToString() { return Source + " · " + Title; }

        internal bool Matches(string[] terms)
        {
            return terms.All(t => Source.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 ||
                Body.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
