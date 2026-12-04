using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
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
        private readonly PetActivity activity = new PetActivity { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        private MessageCenter center;
        private RecentBubble recent;
        private readonly EventWaitHandle showCenter;
        private readonly EventWaitHandle recall;
        private readonly DispatcherTimer timer = new DispatcherTimer();
        private readonly Forms.NotifyIcon tray = new Forms.NotifyIcon();
        private readonly string position = Path.Combine(Messages.Home, "position.txt");
        private readonly string[] idleGestures = { "fishing", "waving", "running", "jumping", "waiting" };
        private string motion = "waving";
        private long started, nextPoll, nextGesture = 18000, dismissAt;
        private int gesture;
        private Point pointerStart, windowStart;
        private bool pressed, dragged;
        private int clicks;
        private Window bubble;
        private string shownFile;

        internal PetWindow(EventWaitHandle recallEvent, EventWaitHandle centerEvent)
        {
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
            var stage = new Grid { ClipToBounds = true };
            stage.Children.Add(character);
            stage.Children.Add(activity);
            var envelope = RecentBubble.ActionButton("✉", ToggleRecent);
            AutomationProperties.SetName(envelope, "最近消息");
            envelope.ToolTip = "最近消息";
            envelope.Width = 25; envelope.Height = 22; envelope.Padding = new Thickness(0);
            envelope.Foreground = Brushes.MidnightBlue; envelope.Background = Brushes.AliceBlue;
            envelope.BorderBrush = Brushes.LightSteelBlue; envelope.BorderThickness = new Thickness(1);
            envelope.HorizontalAlignment = HorizontalAlignment.Right;
            envelope.VerticalAlignment = VerticalAlignment.Top;
            stage.Children.Add(envelope);
            Content = stage;
            AutomationProperties.SetName(character, "小巴");
            stage.ToolTip = "小巴 · 单击挥手，双击跳跃，右键查看消息和动作";
            MouseLeftButtonDown += BeginDrag;
            MouseMove += MovePet;
            MouseLeftButtonUp += EndDrag;
            LostMouseCapture += delegate { pressed = false; };
            LocationChanged += delegate { PlaceBubble(); };
            Loaded += delegate { RestorePosition(); Tick(); timer.Start(); };
            Closed += delegate { timer.Stop(); tray.Visible = false; tray.Dispose(); };
            timer.Interval = TimeSpan.FromMilliseconds(30);
            timer.Tick += delegate { Tick(); };

            var menu = new ContextMenu();
            var history = new MenuItem { Header = "消息中心" };
            history.Click += delegate { OpenCenter(null); };
            menu.Items.Add(history);
            var recentItem = new MenuItem { Header = "最近消息" };
            recentItem.Click += delegate { ToggleRecent(); };
            menu.Items.Insert(0, recentItem);
            var fishing = new MenuItem { Header = "摸鱼" };
            fishing.Click += delegate { Play("fishing"); };
            menu.Items.Add(fishing);
            var greet = new MenuItem { Header = "挥挥手" };
            greet.Click += delegate { Play("waving"); };
            var exit = new MenuItem { Header = "退出小巴" };
            exit.Click += delegate { Close(); };
            menu.Items.Add(greet);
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

        private void OpenCenter(string id)
        {
            if (recent != null) recent.Close();
            if (center == null)
            {
                center = new MessageCenter();
                center.Closed += delegate { center = null; };
            }
            center.Present(id);
        }

        private void ToggleRecent()
        {
            if (recent != null) { recent.Close(); return; }
            if (bubble != null) Dismiss();
            recent = new RecentBubble(this, OpenCenter) { Left = Left, Top = Top };
            recent.Closed += delegate { recent = null; };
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
            if (File.Exists(position))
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
            bool scene = name == "fishing";
            activity.Visibility = scene ? Visibility.Visible : Visibility.Collapsed;
            character.Visibility = scene ? Visibility.Hidden : Visibility.Visible;
            if (scene) activity.SetFrame(0, motions["idle"].Frames[0]);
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
            if (Math.Abs(x - Left) > 1 && motion != direction) Play(direction);
            Left = x;
            Top = windowStart.Y + delta.Y;
        }

        private void EndDrag(object sender, MouseButtonEventArgs e)
        {
            if (!pressed) return;
            pressed = false;
            ReleaseMouseCapture();
            if (dragged) SavePosition();
            Play(dragged ? "idle" : clicks > 1 ? "jumping" : "waving");
        }

        private void Tick()
        {
            long now = clock.ElapsedMilliseconds;
            if (now >= nextPoll)
            {
                nextPoll = now + 500;
                if (recall.WaitOne(0)) RecallPet();
                if (showCenter.WaitOne(0)) OpenCenter(null);
                if (bubble != null && now >= dismissAt && !bubble.IsMouseOver) Dismiss();
                if (bubble == null && recent == null) ReadNext();
            }
            if (motion == "fishing")
            {
                double t = Math.Max(0, now - started) / 1000.0;
                if (t >= PetActivity.FishingSeconds)
                { Play("idle"); return; }
                var idle = motions["idle"];
                activity.SetFrame(t, idle.Frames[(int)(t * 1000 / idle.Interval) % idle.Frames.Length]);
                return;
            }
            var animation = motions[motion];
            long frame = (now - started) / animation.Interval;
            if (frame >= animation.Frames.Length && motion != "idle" && !pressed)
            {
                Play("idle");
                return;
            }
            if (motion == "idle" && !pressed && bubble == null && now >= nextGesture)
            {
                nextGesture = now + 22000;
                Play(idleGestures[gesture++ % idleGestures.Length]);
                return;
            }
            character.Source = animation.Frames[Math.Max(0, frame) % animation.Frames.Length];
        }

        private void ReadNext()
        {
            try
            {
                foreach (var file in Directory.GetFiles(Messages.Inbox, "*.json").OrderBy(p => p, StringComparer.Ordinal))
                {
                    var notice = Messages.Read(file);
                    if (notice == null)
                    {
                        File.Move(file, file + "." + Guid.NewGuid().ToString("N") + ".invalid");
                        continue;
                    }
                    ShowNotice(notice);
                    shownFile = file;
                    break;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        private void ShowNotice(Notice n)
        {
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock { Text = n.source, FontSize = 11, Foreground = Brushes.RoyalBlue,
                TextTrimming = TextTrimming.CharacterEllipsis });
            stack.Children.Add(new TextBlock { Text = n.title, FontSize = 14, FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 2) });
            if (n.text.Length > 0) stack.Children.Add(new TextBlock { Text = n.text, TextWrapping = TextWrapping.Wrap });
            var actions = new WrapPanel { Margin = new Thickness(0,5,0,0) };
            actions.Children.Add(RecentBubble.ActionButton("最近消息", ToggleRecent));
            if (n.SourceLink() != null)
            {
                var back = RecentBubble.ActionButton("回到来源", n.OpenSource);
                back.ToolTip = n.SourceLink().Host;
                actions.Children.Add(back);
            }
            stack.Children.Add(actions);
            var card = new Border { CornerRadius = new CornerRadius(12), Background = Brushes.White,
                BorderBrush = Brushes.LightSteelBlue, BorderThickness = new Thickness(1), Padding = new Thickness(12),
                Child = new ScrollViewer { MaxHeight = 192, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = stack } };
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
            if (shownFile == null) return;
            try { Messages.Archive(shownFile); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            shownFile = null;
        }
    }
}
