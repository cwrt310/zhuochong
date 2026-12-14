using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace XiaobaDesktop
{
    internal sealed class RecentBubble : Window
    {
        private readonly StackPanel list = new StackPanel();
        private readonly DispatcherTimer refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly Action<string> open;
        private readonly Action<string> markRead;
        private string displayed;
        private bool reading, closed;
        private DateTime inboxStamp, historyStamp;

        internal RecentBubble(Window owner, Action<string> openMessage, Action<string> markMessageRead, Action allUnread)
        {
            open = openMessage;
            markRead = markMessageRead;
            Owner = owner; Title = "小巴 · 未读消息"; Width = 250;
            SizeToContent = SizeToContent.Height; WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false;
            var stack = new StackPanel();
            var header = new DockPanel();
            var close = ActionButton("收起", Close);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            header.Children.Add(new TextBlock { Text = "未读消息", FontWeight = FontWeights.SemiBold,
                FontSize = 14, VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(header);
            stack.Children.Add(list);
            var footer = new StackPanel { Orientation = Orientation.Horizontal };
            footer.Children.Add(ActionButton("全部未读", allUnread));
            footer.Children.Add(ActionButton("搜索全部消息", delegate { open(null); }));
            stack.Children.Add(footer);
            Foreground = Brushes.MidnightBlue;
            Content = new Border { Child = stack, Background = Brushes.White,
                BorderBrush = Brushes.LightSteelBlue, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(13), Padding = new Thickness(12,8,12,8) };
            Loaded += delegate { UpdateList(); refresh.Start(); };
            refresh.Tick += delegate { UpdateList(); };
            Closed += delegate { closed = true; refresh.Stop(); };
        }

        internal static Button ActionButton(string caption, Action action)
        {
            var b = new Button { Content = caption, Padding = new Thickness(5,3,5,3),
                Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                Foreground = Brushes.RoyalBlue, Cursor = System.Windows.Input.Cursors.Hand };
            b.Click += delegate { action(); };
            return b;
        }

        private async void UpdateList()
        {
            if (reading || closed) return;
            reading = true;
            try
            {
                var stamp = Directory.GetLastWriteTimeUtc(Messages.Inbox);
                var archiveStamp = Directory.GetLastWriteTimeUtc(Messages.History);
                if (displayed != null && stamp == inboxStamp && archiveStamp == historyStamp) return;
                var items = await Task.Run(() => Messages.Recent(3));
                if (closed) return;
                string ids = String.Join("/", items.Select(e => e.Id));
                inboxStamp = stamp;
                historyStamp = archiveStamp;
                if (displayed == ids) return;
                displayed = ids;
                list.Children.Clear();
                if (items.Count == 0) list.Children.Add(new TextBlock { Text = "暂无未读消息",
                    Foreground = Brushes.SlateGray, Margin = new Thickness(4,10,4,10) });
                foreach (var entry in items)
                {
                    var row = new StackPanel();
                    row.Children.Add(new TextBlock { Text = entry.Notice.Status + " · " + entry.Source + " · " + entry.ReceivedUtc.ToLocalTime().ToString("MM-dd HH:mm"),
                        FontSize = 11, Foreground = Brushes.SlateGray, TextTrimming = TextTrimming.CharacterEllipsis });
                    row.Children.Add(new TextBlock { Text = entry.Title, TextTrimming = TextTrimming.CharacterEllipsis,
                        FontWeight = FontWeights.SemiBold, Foreground = Brushes.MidnightBlue });
                    var button = ActionButton("", delegate { open(entry.Id); });
                    button.Content = row;
                    AutomationProperties.SetName(button, entry.ToString());
                    button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    button.Padding = new Thickness(4,6,4,6);
                    var line = new DockPanel();
                    var acknowledge = ActionButton("已读", delegate { markRead(entry.Id); UpdateList(); });
                    AutomationProperties.SetName(acknowledge, "标为已读 · " + entry.Title);
                    DockPanel.SetDock(acknowledge, Dock.Right);
                    line.Children.Add(acknowledge);
                    line.Children.Add(button);
                    list.Children.Add(line);
                }
            }
            catch (IOException) { displayed = null; }
            catch (UnauthorizedAccessException) { displayed = null; }
            finally { reading = false; }
        }
    }
}
