using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace XiaobaDesktop
{
    internal sealed class PetWindow : Window
    {
        private readonly Dictionary<string, Animation> motions = Animation.Load();
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly Image character = new Image();
        private readonly MatrixTransform placement = new MatrixTransform(Animation.Rest);
        private readonly PetMood mood = new PetMood();
        private readonly Grid stage = new Grid { ClipToBounds = true };
        private string currentMood;
        private double dragDirection;
        private bool touchedHead;
        private readonly PetActivity activity = new PetActivity { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        private MessageCenter center;
        private RecentBubble recent;
        private readonly EventWaitHandle showCenter;
        private readonly EventWaitHandle recall;
        private readonly Dictionary<string, EventWaitHandle> signals;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly FileSystemWatcher inbox = new FileSystemWatcher(Messages.Inbox, "*.json");
        private readonly Button envelope;
        private readonly Random random = new Random();
        private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        private readonly string position = Path.Combine(Messages.Home, "position.txt");
        private readonly string[] idleGestures = { "fishing", "waving", "nap", "running", "jumping", "waiting", "review" };
        private string motion = "waving";
        private long started, nextPoll, nextGesture, dismissAt;
        private int gesture = -1;
        private bool reading, dirty = true, closed;
        private DateTime quietUntil = Messages.QuietUntil();
        private readonly MenuItem quiet = new MenuItem();
        private readonly HashSet<string> deferred = new HashSet<string>();
        private bool spontaneous = true;
        private Point pointerStart, windowStart;
        private bool pressed, dragged;
        private int clicks;
        private Window bubble;
        private string shownFile;

        internal PetWindow(EventWaitHandle recallEvent, EventWaitHandle centerEvent,
            Dictionary<string, EventWaitHandle> playSignals)
        {
            signals = playSignals;
            recall = recallEvent;
            showCenter = centerEvent;
            Title = "小巴桌宠";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowActivated = false;
            ShowInTaskbar = false;
            Width = 100;
            Height = 108;
            var actor = new Grid { RenderTransform = placement };
            stage.Children.Add(actor);
            RenderOptions.SetBitmapScalingMode(character, BitmapScalingMode.HighQuality);
            RenderOptions.SetBitmapScalingMode(activity, BitmapScalingMode.HighQuality);
            actor.Children.Add(character);
            actor.Children.Add(activity);
            envelope = RecentBubble.ActionButton("✉", ToggleRecent);
            AutomationProperties.SetName(envelope, "未读消息");
            envelope.ToolTip = "未读消息";
            envelope.Width = 25; envelope.Height = 22; envelope.Padding = new Thickness(0);
            envelope.Foreground = Brushes.MidnightBlue; envelope.Background = Brushes.AliceBlue;
            envelope.BorderBrush = Brushes.LightSteelBlue; envelope.BorderThickness = new Thickness(1);
            envelope.HorizontalAlignment = HorizontalAlignment.Right;
            envelope.VerticalAlignment = VerticalAlignment.Top;
            stage.Children.Add(envelope);
            Content = stage;
            AutomationProperties.SetName(character, "小巴");
            MouseLeftButtonDown += BeginDrag;
            MouseMove += MovePet;
            MouseLeftButtonUp += EndDrag;
            LostMouseCapture += delegate { pressed = false; };
            LocationChanged += delegate { PlaceBubble(); };
            inbox.Created += delegate { InboxChanged(); };
            inbox.Renamed += delegate { InboxChanged(); };
            inbox.Error += delegate { InboxChanged(); };
            Loaded += delegate {
                RestorePosition();
                Play("waving");
                inbox.EnableRaisingEvents = true;
                Poll();
                timer.Start();
                CompositionTarget.Rendering += RenderMotion;
            };
            Closed += delegate {
                closed = true;
                CompositionTarget.Rendering -= RenderMotion;
                timer.Stop();
                inbox.Dispose();
                tray.Visible = false;
                tray.Dispose();
            };
            timer.Interval = TimeSpan.FromMilliseconds(140);
            timer.Tick += delegate { Poll(); };

            var menu = new ContextMenu();
            var history = new MenuItem { Header = "消息中心" };
            history.Click += delegate { OpenCenter(null); };
            menu.Items.Add(history);
            var recentItem = new MenuItem { Header = "未读消息" };
            recentItem.Click += delegate { ToggleRecent(); };
            menu.Items.Insert(0, recentItem);
            var actions = new MenuItem { Header = "更多动作" };
            foreach (var action in Program.Actions)
            {
                string key = action.Key;
                var item = new MenuItem { Header = action.Value };
                item.Click += delegate { Play(key); };
                if (key == "fishing" || key == "nap" || key == "waving" || key == "pat") menu.Items.Add(item);
                else actions.Items.Add(item);
            }
            menu.Items.Add(actions);
            var automatic = new MenuItem { Header = "空闲时自己玩", IsCheckable = true, IsChecked = spontaneous };
            automatic.Click += delegate { spontaneous = automatic.IsChecked; Play("idle"); };
            menu.Items.Add(automatic);
            quiet.Click += delegate {
                try
                {
                    DateTime until = Quiet ? DateTime.MinValue : DateTime.UtcNow.AddHours(1);
                    Messages.SetQuiet(until);
                    quietUntil = until;
                    if (Quiet) Dismiss();
                    dirty = true;
                    UpdateQuietLabel();
                }
                catch (IOException) { MessageBox.Show("无法保存免打扰设置。", Title); }
                catch (UnauthorizedAccessException) { MessageBox.Show("无法写入免打扰设置。", Title); }
            };
            menu.Items.Add(quiet);
            menu.Opened += delegate { UpdateQuietLabel(); };
            var exit = new MenuItem { Header = "退出小巴" };
            exit.Click += delegate { Close(); };
            menu.Items.Add(exit);
            ContextMenu = menu;

            tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(
                System.Reflection.Assembly.GetExecutingAssembly().Location);
            tray.Text = "小巴桌宠";
            tray.ContextMenuStrip = new Forms.ContextMenuStrip();
            tray.ContextMenuStrip.Items.Add("消息中心", null, delegate { OpenCenter(null); });
            tray.ContextMenuStrip.Items.Add("找回小巴", null, delegate { RecallPet(); });
            tray.ContextMenuStrip.Items.Add("退出小巴", null, delegate { Close(); });
            tray.DoubleClick += delegate { RecallPet(); };
            tray.Visible = true;
        }

        private bool Quiet { get { return DateTime.UtcNow < quietUntil; } }

        private void UpdateQuietLabel()
        {
            quiet.Header = Quiet ? "恢复提醒（已暂停至 " + quietUntil.ToLocalTime().ToString("HH:mm") + "）" : "免打扰 1 小时";
        }

        private void OpenCenter(string id) { OpenCenter(id, false); }

        private void OpenCenter(string id, bool onlyUnread)
        {
            if (recent != null) recent.Close();
            if (center == null)
            {
                center = new MessageCenter(MarkRead);
                center.Closed += delegate { center = null; };
            }
            center.Present(id, onlyUnread);
        }

        private void ToggleRecent()
        {
            if (recent != null) { recent.Close(); return; }
            if (bubble != null) Dismiss();
            recent = new RecentBubble(this, OpenCenter, MarkRead, delegate { OpenCenter(null, true); }) { Left = Left, Top = Top };
            recent.Closed += delegate { recent = null; dirty = true; };
            recent.SizeChanged += delegate { PlaceBubble(); };
            recent.Show();
            PlaceBubble();
        }

        private Rect WorkArea()
        {
            var screen = Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle);
            var area = screen.WorkingArea;
            var source = PresentationSource.FromVisual(this);
            if (source == null) return SystemParameters.WorkArea;
            var transform = source.CompositionTarget.TransformFromDevice;
            return new Rect(transform.Transform(new Point(area.Left, area.Top)),
                transform.Transform(new Point(area.Right, area.Bottom)));
        }

        private void RecallPet()
        {
            var area = SystemParameters.WorkArea;
            Left = area.Right - Width - 28;
            Top = area.Bottom - Height - 24;
            SavePosition();
            Play("waving");
        }

        private void RestorePosition()
        {
            try
            {
                var values = File.ReadAllText(position).Split(' ');
                double x, y;
                if (values.Length == 2 && double.TryParse(values[0], NumberStyles.Float, CultureInfo.InvariantCulture, out x)
                    && double.TryParse(values[1], NumberStyles.Float, CultureInfo.InvariantCulture, out y)
                    && Math.Abs(x) < 100000 && Math.Abs(y) < 100000)
                {
                    Left = x;
                    Top = y;
                    if (WorkArea().Contains(new Point(x + Width / 2, y + Height / 2))) return;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            RecallPet();
        }

        private void SavePosition()
        {
            try { File.WriteAllText(position, String.Format(CultureInfo.InvariantCulture, "{0} {1}", Left, Top)); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void Play(string name)
        {
            motion = name;
            started = clock.ElapsedMilliseconds;
            if (name == "idle") nextGesture = started + random.Next(16000, 31001);
            bool scene = PetActivity.Duration(name) > 0;
            placement.Matrix = Animation.Rest;
            if (name == "pat") mood.Touch(started);
            activity.Visibility = scene ? Visibility.Visible : Visibility.Collapsed;
            character.Visibility = scene ? Visibility.Hidden : Visibility.Visible;
            AutomationProperties.SetItemStatus(character, name == "settle" ? "站稳" : Program.Actions[name]);
            if (scene) activity.SetFrame(name, 0, motions["idle"], dragDirection);
            else character.Source = motions[name].Frames[0];
        }

        private Point ScreenPointer(MouseEventArgs e)
        {
            return PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(
                PointToScreen(e.GetPosition(this)));
        }

        private void BeginDrag(object sender, MouseButtonEventArgs e)
        {
            pointerStart = ScreenPointer(e);
            var local = e.GetPosition(stage);
            touchedHead = local.Y < 53 && local.X >= 21 && local.X <= 79;
            dragDirection = 0;
            windowStart = new Point(Left, Top);
            pressed = true;
            dragged = false;
            clicks = e.ClickCount;
            CaptureMouse();
        }

        private void MovePet(object sender, MouseEventArgs e)
        {
            if (!pressed) return;
            var delta = ScreenPointer(e) - pointerStart;
            if (!dragged && delta.Length < 4) return;
            dragged = true;
            var x = windowStart.X + delta.X;
            var direction = x < Left ? "running-left" : "running-right";
            if (Math.Abs(x - Left) > 1)
            {
                dragDirection = Math.Sign(x - Left);
                if (motion != direction) Play(direction);
            }
            Left = x;
            Top = windowStart.Y + delta.Y;
        }

        private void EndDrag(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            pressed = false;
            ReleaseMouseCapture();
            if (dragged) SavePosition();
            mood.Touch(clock.ElapsedMilliseconds);
            Play(dragged ? "settle" : clicks > 1 ? "jumping" : touchedHead ? "pat" : "waving");
        }

        private void InboxChanged()
        {
            Dispatcher.BeginInvoke(new Action(delegate { dirty = true; }));
        }

        private void Poll()
        {
            long now = clock.ElapsedMilliseconds;
            string feeling = mood.Describe(now);
            if (currentMood != feeling)
            {
                currentMood = feeling;
                tray.Text = "小巴 · " + feeling;
                stage.ToolTip = tray.Text + "　点头顶摸摸，点身体挥手，双击跳跃，右键打开菜单";
            }
            if (recall.WaitOne(0)) RecallPet();
            if (showCenter.WaitOne(0)) OpenCenter(null);
            foreach (var pair in signals) if (pair.Value.WaitOne(0)) Play(pair.Key);
            if (bubble != null && now >= dismissAt && !bubble.IsMouseOver) Dismiss();
            if (!reading && (dirty || now >= nextPoll)) ReadNext();
        }

        private void RenderMotion(object sender, EventArgs e)
        {
            long now = clock.ElapsedMilliseconds;
            long elapsed = Math.Max(0, now - started);
            if (PetActivity.Duration(motion) > 0)
            {
                double t = elapsed / 1000.0;
                if (t >= PetActivity.Duration(motion)) Play("idle");
                else activity.SetFrame(motion, t, motions["idle"], dragDirection);
                return;
            }
            var animation = motions[motion];
            long frame = animation.FrameAt(motion, elapsed);
            if (frame >= animation.Frames.Length && motion != "idle" && !pressed)
            {
                Play("idle");
                return;
            }
            if (motion == "idle" && spontaneous && !Quiet && !pressed && bubble == null && recent == null &&
                !ContextMenu.IsOpen && now >= nextGesture)
            {
                string suggestion = mood.Suggest(now);
                if (suggestion != null) { Play(suggestion); return; }
                // Visit the whole repertoire in a shuffled order, avoiding back-to-back repeats.
                if (gesture < 0 || gesture == idleGestures.Length)
                {
                    string last = gesture < 0 ? null : idleGestures[gesture - 1];
                    for (int i = idleGestures.Length - 1; i > 0; i--)
                    {
                        int j = random.Next(i + 1);
                        string temp = idleGestures[i]; idleGestures[i] = idleGestures[j]; idleGestures[j] = temp;
                    }
                    if (last == idleGestures[0]) { idleGestures[0] = idleGestures[1]; idleGestures[1] = last; }
                    gesture = 0;
                }
                var choice = idleGestures[gesture++];
                if (currentMood == "困了" && (choice == "jumping" || choice == "running"))
                    choice = "waiting";
                Play(choice);
                return;
            }
            var next = animation.Frames[frame % animation.Frames.Length];
            if (motion == "jumping") placement.Matrix = animation.Placement((int)(frame % animation.Frames.Length));
            if (character.Source != next) character.Source = next;
        }

        private async void ReadNext()
        {
            if (closed) return;
            reading = true;
            dirty = false;
            nextPoll = clock.ElapsedMilliseconds + 5000;
            bool ready = bubble == null && recent == null;
            bool silent = Quiet;
            var pending = new HashSet<string>(deferred);
            Notice notice = null;
            string file = null;
            try
            {
                bool unread = await Task.Run(delegate
                {
                    foreach (string path in new List<string>(pending))
                    {
                        try { Messages.Archive(path); pending.Remove(path); }
                        catch (FileNotFoundException) { pending.Remove(path); }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                    if (silent) Messages.SilencePending();
                    else if (ready) file = Messages.Next(out notice, pending);
                    return file != null || Messages.HasUnread();
                });
                if (closed) return;
                if (ready) deferred.IntersectWith(pending);
                envelope.Background = unread ? Brushes.RoyalBlue : Brushes.AliceBlue;
                envelope.Foreground = unread ? Brushes.White : Brushes.MidnightBlue;
                envelope.ToolTip = (Quiet ? "免打扰中 · " : "") + (unread ? "你有未读消息" : "暂无未读消息");
                if (!Quiet && file != null && bubble == null && recent == null && File.Exists(file))
                {
                    shownFile = file;
                    ShowNotice(notice);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            finally { reading = false; }
        }

        private void ShowNotice(Notice n)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = n.Status + "  ·  " + n.source, FontSize = 11,
                Foreground = n.state == "failed" ? Brushes.Firebrick : Brushes.RoyalBlue,
                TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(new TextBlock { Text = n.title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) });
            if (n.text.Length > 0) stack.Children.Add(new TextBlock { Text = n.text, TextWrapping = TextWrapping.Wrap });
            var actions = new WrapPanel { Margin = new Thickness(0,5,0,0) };
            actions.Children.Add(RecentBubble.ActionButton("已读", MarkShownRead));
            actions.Children.Add(RecentBubble.ActionButton("未读消息", ToggleRecent));
            if (n.SourceLink() != null)
            {
                var link = n.SourceLink();
                var back = RecentBubble.ActionButton("", delegate { if (n.OpenSource()) MarkShownRead(); });
                back.Content = new TextBlock { Text = n.SourceCaption(link), MaxWidth = 186, TextTrimming = TextTrimming.CharacterEllipsis };
                back.ToolTip = n.SourceCaption(link);
                AutomationProperties.SetName(back, n.SourceCaption(link));
                actions.Children.Add(back);
            }
            var panel = new DockPanel();
            DockPanel.SetDock(actions, Dock.Bottom);
            panel.Children.Add(actions);
            panel.Children.Add(new ScrollViewer { MaxHeight = n.SourceLink() == null ? 155 : 128,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack });
            var card = new Border { CornerRadius = new CornerRadius(12), Background = Brushes.White,
                BorderBrush = Brushes.LightSteelBlue, BorderThickness = new Thickness(1), Padding = new Thickness(12),
                Child = panel };
            bubble = new Window { Title = "小巴消息 · " + n.source, Owner = this, Width = 236,
                SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                AllowsTransparency = true, Background = Brushes.Transparent, ShowActivated = false, ShowInTaskbar = false,
                Topmost = true, Content = card, Left = Left, Top = Top };
            bubble.MouseRightButtonUp += delegate { Dismiss(); };
            bubble.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (e.OriginalSource is TextBlock && shownFile != null)
                    OpenCenter(Path.GetFileNameWithoutExtension(shownFile));
            };
            bubble.SizeChanged += delegate { PlaceBubble(); };
            Play(n.state);
            dismissAt = clock.ElapsedMilliseconds + Math.Max(7000, Math.Min(25000, n.text.Length * 130));
            bubble.Show();
            PlaceBubble();
        }

        private void PlaceBubble()
        {
            Window attached = (Window)recent ?? bubble;
            if (attached == null || !attached.IsLoaded) return;
            var area = WorkArea();
            var x = Left + Width / 2 - attached.Width / 2;
            attached.Left = Math.Max(area.Left, Math.Min(area.Right - attached.Width, x));
            double above = Top - attached.ActualHeight - 5;
            attached.Top = above >= area.Top ? above : Math.Min(area.Bottom - attached.ActualHeight, Top + Height + 5);
        }

        private void Dismiss()
        {
            if (bubble == null) return;
            bubble.Close();
            bubble = null;
            dirty = true;
            if (shownFile == null) return;
            try { Messages.Archive(shownFile); }
            catch (FileNotFoundException) { }
            catch (IOException) { deferred.Add(shownFile); }
            catch (UnauthorizedAccessException) { deferred.Add(shownFile); }
            shownFile = null;
        }

        private void MarkShownRead()
        {
            if (shownFile != null) MarkRead(Path.GetFileNameWithoutExtension(shownFile));
        }

        private void MarkRead(string id)
        {
            try { Messages.MarkAsRead(id); }
            catch (IOException) { MessageBox.Show("未能保存已读状态，请稍后重试。", "小巴桌宠"); return; }
            catch (UnauthorizedAccessException) { MessageBox.Show("小巴无法写入本地已读记录。", "小巴桌宠"); return; }
            if (center != null) center.RequestRefresh();
            dirty = true;
            if (shownFile != null && Path.GetFileNameWithoutExtension(shownFile) == id)
            {
                shownFile = null;
                Dismiss();
            }
        }
    }
}
