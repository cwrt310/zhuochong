using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Threading;

namespace XiaobaDesktop
{
    internal sealed class MessageCenter : Window
    {
        private readonly Grid layout;
        private readonly TextBox query;
        private readonly ComboBox sources;
        private readonly ComboBox mode;
        private readonly ListBox results;
        private readonly Action<string> markRead;
        private readonly FileSystemWatcher watcher;
        private readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly DispatcherTimer typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        private HistoryEntry viewed;
        private int filterId;
        private readonly Dictionary<string, HistoryEntry> cache = new Dictionary<string, HistoryEntry>();
        private List<HistoryEntry> entries = new List<HistoryEntry>();
        private bool loading, refreshAgain, closed, changingSources, filtering;
        private string requested;

        internal MessageCenter(Action<string> markMessageRead)
        {
            markRead = markMessageRead;
            Title = "小巴 · 消息中心";
            Width = 700; Height = 455; MinWidth = 490; MinHeight = 300;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI, Microsoft YaHei UI");
            FontSize = 14;
            using (var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("MessageCenter.xaml"))
                layout = (Grid)XamlReader.Load(input);
            Content = layout;
            query = (TextBox)layout.FindName("Query");
            sources = (ComboBox)layout.FindName("Sources");
            mode = (ComboBox)layout.FindName("Mode");
            results = (ListBox)layout.FindName("Results");
            ((Button)layout.FindName("BackToSource")).Click += delegate {
                if (viewed != null) viewed.Notice.OpenSource();
            };
            sources.Items.Add("全部来源"); sources.SelectedIndex = 0;
            typing.Tick += delegate { typing.Stop(); ApplyFilter(); };
            query.TextChanged += delegate { filterId++; typing.Stop(); typing.Start(); };
            sources.SelectionChanged += delegate { if (!changingSources) ApplyFilter(); };
            mode.SelectionChanged += delegate { if (!changingSources) ApplyFilter(); };
            results.SelectionChanged += delegate {
                if (filtering) return;
                var entry = results.SelectedItem as HistoryEntry;
                ShowDetail(entry);
                if (entry != null && entry.Unread) markRead(entry.Id);
            };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                { query.Focus(); query.SelectAll(); e.Handled = true; }
            };
            watcher = new FileSystemWatcher(Messages.Home, "*.json") { IncludeSubdirectories = true };
            watcher.Created += delegate { RequestRefresh(); };
            watcher.Renamed += delegate { RequestRefresh(); };
            watcher.Error += delegate { RequestRefresh(); };
            watcher.EnableRaisingEvents = true;
            debounce.Tick += delegate { debounce.Stop(); LoadEntries(); };
            Activated += delegate { LoadEntries(); };
            Loaded += delegate { query.Focus(); };
            Closed += delegate { closed = true; typing.Stop(); debounce.Stop(); watcher.Dispose(); };
        }

        internal void Present(string id, bool onlyUnread)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            requested = id;
            if (id != null || onlyUnread || !IsVisible)
            {
                changingSources = true;
                query.Clear(); sources.SelectedIndex = 0;
                changingSources = false;
            }
            mode.SelectedIndex = onlyUnread ? 1 : 0;
            Show();
            Activate();
            query.Focus();
            LoadEntries();
        }

        internal void RequestRefresh()
        {
            Dispatcher.BeginInvoke(new Action(delegate { if (!closed) debounce.Start(); }));
        }

        private async void LoadEntries()
        {
            if (closed) return;
            if (loading) { refreshAgain = true; return; }
            loading = true;
            try
            {
                entries = await Task.Run(() => Messages.LoadHistory(cache));
                if (closed) return;
                var source = sources.SelectedIndex > 0 ? (string)sources.SelectedItem : null;
                changingSources = true;
                sources.Items.Clear();
                sources.Items.Add("全部来源");
                foreach (var item in entries.Select(e => e.Source).Distinct().OrderBy(s => s)) sources.Items.Add(item);
                sources.SelectedIndex = source == null ? 0 : Math.Max(0, sources.Items.IndexOf(source));
                changingSources = false;
                ApplyFilter(true);
            }
            catch (IOException) { SetStatus("暂时无法读取本机消息记录。"); }
            catch (UnauthorizedAccessException) { SetStatus("当前用户无法读取消息目录。"); }
            finally
            {
                loading = false;
                if (refreshAgain && !closed) { refreshAgain = false; debounce.Start(); }
            }
        }

        private async void ApplyFilter(bool keepDetail = false)
        {
            int token = ++filterId;
            string source = sources.SelectedIndex > 0 ? (string)sources.SelectedItem : null;
            int choice = mode.SelectedIndex;
            var all = entries;
            var terms = query.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var items = await Task.Run(() => all.Where(e => (source == null || source == e.Source)
                && (choice != 1 || e.Unread) && (choice != 2 || e.Notice.state == "failed")
                && e.Matches(terms)).ToList());
            if (closed || token != filterId) return;
            var preferred = requested ?? (viewed == null ? null : viewed.Id);
            var match = items.Find(e => e.Id == preferred);
            filtering = true;
            try { results.ItemsSource = items; results.SelectedItem = match; }
            finally { filtering = false; }
            // An opened unread item leaves that list, but keep its text available for reading.
            if (match == null && keepDetail && choice == 1 && viewed != null)
                match = all.Find(e => e.Id == viewed.Id);
            ShowDetail(match);
            if (requested != null && match != null)
            {
                results.ScrollIntoView(match);
                requested = null;
                if (match.Unread) markRead(match.Id);
            }
            SetStatus(String.Format("显示 {0} 条   ·   未读 {1} 条   ·   共 {2} 条",
                items.Count, all.Count(e => e.Unread), all.Count));
        }

        private void SetStatus(string text) { ((TextBlock)layout.FindName("Count")).Text = text; }

        private void ShowDetail(HistoryEntry e)
        {
            if (e == null || viewed == null || e.Id != viewed.Id)
                ((ScrollViewer)layout.FindName("Reading")).ScrollToTop();
            viewed = e;
            ((Grid)layout.FindName("Detail")).Visibility = e == null ? Visibility.Collapsed : Visibility.Visible;
            var empty = (TextBlock)layout.FindName("Empty");
            empty.Text = entries.Count == 0 ? "收到的消息会保存在这里。" : results.Items.Count == 0
                ? "没有匹配的消息，试试其他关键词或来源。" : "点选一条消息，查看正文。";
            empty.Visibility = e == null ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)layout.FindName("Metadata")).Text = e == null ? "" : e.Source + "  ·  " + e.Notice.Status + "  ·  " + e.Received;
            ((TextBlock)layout.FindName("Headline")).Text = e == null ? "" : e.Title;
            ((TextBox)layout.FindName("Body")).Text = e == null ? "" : e.Body;
            var back = (Button)layout.FindName("BackToSource");
            var link = e == null ? null : e.Notice.SourceLink();
            back.Visibility = link == null ? Visibility.Collapsed : Visibility.Visible;
            ((TextBlock)layout.FindName("Destination")).Text = link == null ? "" : e.Notice.SourceCaption(link);
            back.ToolTip = link == null ? null : e.Notice.SourceCaption(link);
        }
    }
}
