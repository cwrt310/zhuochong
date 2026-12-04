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
        private readonly ListBox results;
        private readonly FileSystemWatcher watcher;
        private readonly DispatcherTimer debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        private readonly Dictionary<string, HistoryEntry> cache = new Dictionary<string, HistoryEntry>();
        private List<HistoryEntry> entries = new List<HistoryEntry>();
        private bool loading, refreshAgain, closed, changingSources;
        private string requested;

        internal MessageCenter()
        {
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
            results = (ListBox)layout.FindName("Results");
            ((Button)layout.FindName("BackToSource")).Click += delegate {
                var entry = results.SelectedItem as HistoryEntry;
                if (entry != null) entry.Notice.OpenSource();
            };
            sources.Items.Add("全部来源"); sources.SelectedIndex = 0;
            query.TextChanged += delegate { ApplyFilter(); };
            sources.SelectionChanged += delegate { if (!changingSources) ApplyFilter(); };
            results.SelectionChanged += delegate { ShowDetail(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { Close(); e.Handled = true; }
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                { query.Focus(); query.SelectAll(); e.Handled = true; }
            };
            watcher = new FileSystemWatcher(Messages.Inbox, "*.json");
            watcher.Created += delegate { RequestRefresh(); };
            watcher.Renamed += delegate { RequestRefresh(); };
            watcher.Error += delegate { RequestRefresh(); };
            watcher.EnableRaisingEvents = true;
            debounce.Tick += delegate { debounce.Stop(); LoadEntries(); };
            Activated += delegate { LoadEntries(); };
            Loaded += delegate { query.Focus(); };
            Closed += delegate { closed = true; debounce.Stop(); watcher.Dispose(); };
        }

        internal void Present(string id)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            if (id != null) { requested = id; query.Clear(); sources.SelectedIndex = 0; }
            Show();
            Activate();
            query.Focus();
            LoadEntries();
        }

        private void RequestRefresh()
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
                ApplyFilter();
            }
            catch (IOException) { SetStatus("暂时无法读取本机消息记录。"); }
            catch (UnauthorizedAccessException) { SetStatus("当前用户无法读取消息目录。"); }
            finally
            {
                loading = false;
                if (refreshAgain && !closed) { refreshAgain = false; debounce.Start(); }
            }
        }

        private void ApplyFilter()
        {
            var terms = query.Text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            var items = entries.Where(e => (sources.SelectedIndex <= 0 || e.Source == (string)sources.SelectedItem)
                && e.Matches(terms)).ToList();
            var previous = results.SelectedItem as HistoryEntry;
            var preferred = requested ?? (previous == null ? null : previous.Id);
            results.ItemsSource = items;
            var match = items.Find(e => e.Id == preferred);
            results.SelectedItem = match ?? items.FirstOrDefault();
            if (requested != null && match != null) { results.ScrollIntoView(match); requested = null; }
            SetStatus(String.Format("显示 {0} 条，共 {1} 条", items.Count, entries.Count));
            ShowDetail();
        }

        private void SetStatus(string text) { ((TextBlock)layout.FindName("Count")).Text = text; }

        private void ShowDetail()
        {
            var e = results.SelectedItem as HistoryEntry;
            ((Grid)layout.FindName("Detail")).Visibility = e == null ? Visibility.Collapsed : Visibility.Visible;
            var empty = (TextBlock)layout.FindName("Empty");
            empty.Text = entries.Count == 0 ? "收到的消息会保存在这里。" : "没有匹配的消息，试试其他关键词或来源。";
            empty.Visibility = e == null ? Visibility.Visible : Visibility.Collapsed;
            ((TextBlock)layout.FindName("Metadata")).Text = e == null ? "" : e.Source + "  ·  " + e.Received;
            ((TextBlock)layout.FindName("Headline")).Text = e == null ? "" : e.Title;
            ((TextBox)layout.FindName("Body")).Text = e == null ? "" : e.Body;
            var back = (Button)layout.FindName("BackToSource");
            var link = e == null ? null : e.Notice.SourceLink();
            back.Visibility = link == null ? Visibility.Collapsed : Visibility.Visible;
            back.ToolTip = link == null ? null : link.Host;
        }
    }
}
