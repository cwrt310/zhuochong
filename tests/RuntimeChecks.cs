using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using XiaobaDesktop;

internal static class RuntimeChecks
{
    private static void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            Directory.CreateDirectory(Profile.Home);
            if (args.Length == 0 || args[0] == "--start-with")
            {
                // A controllable stand-in for a long-running GUI. The sender must close its pipes.
                string done = Path.Combine(Profile.Home,"child.ready");
                File.WriteAllText(done, System.Diagnostics.Process.GetCurrentProcess().Id.ToString());
                for (int i = 0; i < 150 && !File.Exists(done+".release"); i++) Thread.Sleep(50);
                File.WriteAllText(done+".done", "done");
                return 0;
            }
            if (args[0] == "mail") CheckMail();
            else if (args[0] == "layout") CheckLayout(args.Length == 2 ? args[1] : null);
            else if (args[0] == "motion") CheckMotion(args.Length == 2 ? args[1] : null);
            else return Program.RunCli(args);
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    private static void CheckMail()
    {
        Directory.CreateDirectory(Messages.Inbox);
        Directory.CreateDirectory(Messages.History);
        File.WriteAllText(Path.Combine(Messages.History, "bad.json"),"{");
        Require(!Messages.HasUnread(), "no phantom unread flag");
        File.WriteAllText(Path.Combine(Messages.Inbox, "0000.json"),
            @"{""source"":{""a"":1},""title"":""t"",""text"":"""",""state"":""review""}");
        var msg = new Notice { source="Build", title="OK", text="ready", state="review" };
        Require(Messages.Send(msg), "sender asks for wake");
        Notice item;
        string next = Messages.Next(out item);
        Require(item != null && item.title == "OK" &&
            Directory.GetFiles(Messages.Inbox, "*.invalid").Length == 1, "isolate damaged record");
        Messages.Archive(next);
        var cache = new Dictionary<string,HistoryEntry>();
        Require(Messages.LoadHistory(cache).Single().Unread, "timeout remains unread");
        Messages.MarkAsRead(Path.GetFileNameWithoutExtension(next));
        Require(!Messages.LoadHistory(cache).Single().Unread && !Messages.HasUnread(), "history retained, unread removed");
        Messages.SetQuiet(DateTime.UtcNow.AddHours(1));
        Require(!Messages.Send(msg) && Messages.HasUnread() && Messages.Next(out item) == null, "silent delivery");
        Messages.SetQuiet(DateTime.MinValue);
        Require(Messages.Next(out item) == null && Messages.Recent(3).Count == 1, "no replay on resume");
    }

    private static RenderTargetBitmap Render(FrameworkElement view, int w, int h, string output, string name)
    {
        view.Measure(new Size(w,h));
        view.Arrange(new Rect(0,0,w,h));
        view.UpdateLayout();
        var bmp = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        if (output != null)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f=File.Create(Path.Combine(output,name+".png"))) png.Save(f);
        }
        return bmp;
    }

    private static void CheckLayout(string output)
    {
        foreach (int n in new[] {46,120})
        {
            Grid g;
            using (var s = typeof(Program).Assembly.GetManifestResourceStream("MessageCenter.xaml"))
                g = (Grid)XamlReader.Load(s);
            System.Windows.Documents.TextElement.SetFontFamily(g,new FontFamily("Segoe UI, Microsoft YaHei UI"));
            System.Windows.Documents.TextElement.SetFontSize(g,14);
            var back=(Button)g.FindName("BackToSource");
            var body=(TextBox)g.FindName("Body");
            var reading=(ScrollViewer)g.FindName("Reading");
            var sources=(ComboBox)g.FindName("Sources");
            sources.Items.Add("全部来源"); sources.SelectedIndex=0;
            ((ListBox)g.FindName("Results")).ItemsSource = new[] {
                new {Source="编译器", Badge="● 未读 · 失败",Title="构建需要检查",Received="2026-12-14 12:12"} };
            ((TextBlock)g.FindName("Metadata")).Text="编译器  ·  失败  ·  12:12";
            ((TextBlock)g.FindName("Headline")).Text=String.Concat(Enumerable.Repeat("自动构建测试记录",16)).Substring(0,n);
            body.Text="任务中止，请查看日志。"+new string('文',1400);
            back.Visibility=Visibility.Visible;
            Render(g,490,300,output,"layout-"+n);
            double y=back.TranslatePoint(new Point(),g).Y;
            Require(body.ActualHeight>0 && body.TranslatePoint(new Point(),reading).Y < reading.ViewportHeight &&
                reading.ViewportHeight>40 && reading.ScrollableHeight>0 &&
                y > 0 && y+back.ActualHeight<=300, "scrollable body and fixed link at "+n);
            reading.ScrollToBottom();
            Render(g,490,300,output,"scroll-"+n);
            Require(reading.VerticalOffset>0 && Math.Abs(y-back.TranslatePoint(new Point(),g).Y)<.1,
                "fixed link while scrolling at "+n);
        }
    }

    private static void CheckMotion(string output)
    {
        var mood=new PetMood();
        Require(mood.Suggest(75000)=="invite" && mood.Suggest(76000)==null,"invitation cooldown");
        Require(mood.Describe(250000)=="困了" && mood.Suggest(250000)=="nap","sleep after inactivity");
        mood.Touch(260000);
        Require(mood.Describe(260001)=="开心" && mood.Describe(299999)=="悠闲","emotion recovery");
        var motions=Animation.Load();
        var stage=new Grid { ClipToBounds=true };
        var actor=new Grid();
        var pose=new Image();
        var scene=new PetActivity();
        var placement=new MatrixTransform(Animation.Rest);
        actor.RenderTransform=placement;
        RenderOptions.SetBitmapScalingMode(actor,BitmapScalingMode.HighQuality);
        actor.Children.Add(pose); actor.Children.Add(scene); stage.Children.Add(actor);
        int total=0, top0=0, bottom0=0;
        long area0=0;
        foreach (var name in new[]{"pat","invite","running-right","settle","jumping","nap","fishing","waving"})
        {
            bool special=PetActivity.Duration(name)>0;
            pose.Visibility=special?Visibility.Hidden:Visibility.Visible;
            scene.Visibility=special?Visibility.Visible:Visibility.Collapsed;
            placement.Matrix=Animation.Rest;
            var a=special ? motions["idle"] : motions[name];
            Console.WriteLine("Start "+name+" "+total);
            for(int i=0;;i++)
            {
                double t=i/60.0;
                if(special)
                {
                    if(t>=PetActivity.Duration(name)) break;
                    scene.SetFrame(name,t,a,1);
                }
                else
                {
                    int idx=(int)a.FrameAt(name,(long)(t*1000));
                    if(idx>=a.Frames.Length) break;
                    pose.Source=a.Frames[idx]; placement.Matrix=a.Placement(idx);
                }
                if (name=="jumping" || output!=null)
                {
                    var bmp=Render(stage,100,108,output,total.ToString("D4"));
                    if (name=="jumping")
                    {
                        byte[] data=new byte[100*108*4]; bmp.CopyPixels(data,400,0);
                        int top=108,bottom=0; long area=0;
                        for(int j=3;j<data.Length;j+=4)
                        {
                            area+=data[j];
                            if(data[j]>=128){ top=Math.Min(top,j/400); bottom=j/400; }
                        }
                        if (top<1 || bottom>=107) throw new Exception("jump clipped at "+i);
                        if(i==0) { top0=top;bottom0=bottom;area0=area; }
                        if(i==58)
                        {
                            Console.WriteLine("Jump: top "+top0+" to "+top+", bottom "+bottom0+" to "+bottom+", coverage "+(100.0*area/area0).ToString("F1")+"%");
                            Require(top0-top>=6 && bottom0-bottom>=7 && area>=area0*.93 && area<=area0*1.07,"jump translates without shrinking");
                        }
                    }
                }
                total++;
            }
        }
        Console.WriteLine("Frames "+total);
    }
}
