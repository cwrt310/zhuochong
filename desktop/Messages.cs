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

        internal Uri SourceLink()
        {
            Uri link;
            return !String.IsNullOrWhiteSpace(url) && url.Length <= 2048 &&
                Uri.TryCreate(url, UriKind.Absolute, out link) &&
                (link.Scheme == Uri.UriSchemeHttps || link.Scheme == Uri.UriSchemeHttp) &&
                link.Host.Length > 0 && link.UserInfo.Length == 0 ? link : null;
        }

        internal void OpenSource()
        {
            var link = SourceLink();
            if (link == null) return;
            try { Process.Start(new ProcessStartInfo(link.AbsoluteUri) { UseShellExecute = true }); }
            catch (Win32Exception) { MessageBox.Show("Windows 未能打开这条消息的链接。", "小巴桌宠"); }
        }

        public bool Valid()
        {
            return !String.IsNullOrWhiteSpace(source) && source.Length <= 64 &&
                !String.IsNullOrWhiteSpace(title) && title.Length <= 120 &&
                text != null && text.Length <= 1500 &&
                new[] { "running", "waiting", "review", "failed" }.Contains(state);
        }
    }

    internal static class Messages
    {
        internal static readonly string Home = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "XiaobaDesktop");
        internal static readonly string Inbox = Path.Combine(Home, "inbox");
        internal static readonly string History = Path.Combine(Home, "history");

        internal static void Archive(string file)
        {
            Directory.CreateDirectory(History);
            File.Move(file, Path.Combine(History, Path.GetFileName(file)));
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
            catch (FileNotFoundException) { return null; }
        }

        // The inbox is enumerated first so a concurrent move into history cannot hide a message.
        internal static List<HistoryEntry> LoadHistory(Dictionary<string, HistoryEntry> cache)
        {
            var entries = new Dictionary<string, HistoryEntry>(StringComparer.Ordinal);
            foreach (var folder in new[] { Inbox, History })
            {
                if (!Directory.Exists(folder)) continue;
                foreach (var file in Directory.EnumerateFiles(folder, "*.json"))
                {
                    string key = Path.GetFileNameWithoutExtension(file);
                    HistoryEntry entry;
                    if (entries.ContainsKey(key)) continue;
                    if (!cache.TryGetValue(key, out entry))
                    {
                        entry = ReadEntry(file, key);
                        if (entry == null) continue;
                    }
                    entries[key] = entry;
                }
            }
            cache.Clear();
            foreach (var item in entries) cache[item.Key] = item.Value;
            return entries.Values.OrderByDescending(e => e.ReceivedUtc).ThenByDescending(e => e.Id, StringComparer.Ordinal).ToList();
        }

        internal static void Send(Notice notice)
        {
            if (!notice.Valid()) throw new ArgumentException("Invalid notification");
            Directory.CreateDirectory(Inbox);
            string key = DateTime.UtcNow.Ticks.ToString("D19") + "-" + Guid.NewGuid().ToString("N");
            string file = Path.Combine(Inbox, key);
            try
            {
                File.WriteAllText(file + ".tmp", new JavaScriptSerializer().Serialize(notice), new UTF8Encoding(false));
                File.Move(file + ".tmp", file + ".json");
            }
            finally { if (File.Exists(file + ".tmp")) File.Delete(file + ".tmp"); }
        }

        internal static Notice Read(string file)
        {
            if (new FileInfo(file).Length > 32768) return null;
            try
            {
                var notice = new JavaScriptSerializer().Deserialize<Notice>(File.ReadAllText(file, Encoding.UTF8));
                return notice != null && notice.Valid() ? notice : null;
            }
            catch (ArgumentException) { return null; }
            catch (InvalidOperationException) { return null; }
        }
    }

    internal sealed class HistoryEntry
    {
        internal string Id;
        internal Notice Notice;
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
