using System;
using System.Windows;
using System.Windows.Media;

namespace XiaobaDesktop
{
    // All mood data is session-local. Only interaction with this pet affects it.
    internal sealed class PetMood
    {
        private long lastTouch, happyUntil, inviteAt = 75000;
        internal void Touch(long now)
        {
            lastTouch = now;
            happyUntil = now + 30000;
            inviteAt = now + 90000;
        }
        internal string Describe(long now)
        {
            if (now < happyUntil) return "开心";
            if (now - lastTouch >= 240000) return "困了";
            if (now - lastTouch >= 60000) return "好奇";
            return "悠闲";
        }
        internal string Suggest(long now)
        {
            if (now < inviteAt) return null;
            if (now - lastTouch >= 240000)
            {
                inviteAt = now + 150000;
                return "nap";
            }
            inviteAt = now + 165000;
            return "invite";
        }
    }

    // Keep the line and fish inside the pet's normal 100 x 108 DIP viewport.
    internal sealed class PetActivity : FrameworkElement
    {
        private const double FishingSeconds = 8.1, NapSeconds = 7.6;
        private bool asleep;
        private string scene;
        private double releaseDirection;
        private double time;
        private ImageSource pose;
        private static readonly Brush Ink = Brushes.MidnightBlue;
        private static readonly Pen Ripple = new Pen(Brushes.LightSkyBlue, 1);
        private static readonly Pen Pole = new Pen(Brushes.SaddleBrown, 1.8);
        private static readonly Pen Line = new Pen(Brushes.SlateGray, .85);
        private static readonly Pen SleepInk = new Pen(Brushes.CornflowerBlue, 1.8);
        private static readonly Geometry SleepMark = Geometry.Parse("M 0,0 H 6 L 0,6 H 6");
        private static readonly Pen Edge = new Pen(Brushes.SteelBlue, 1.05);
        private static readonly Geometry FishTail = Geometry.Parse("M 4,0 L 9,-3.5 Q 8,0 9,3.5 Z");
        private static readonly Geometry Rod = Geometry.Parse("M 44,59 Q 28,43 9,39");

        private static readonly Geometry Heart = Geometry.Parse("M 0,4 C -11,-2 -4,-9 0,-5 C 4,-9 11,-2 0,4 Z");
        internal static double Duration(string name)
        {
            switch (name)
            {
                case "nap": return NapSeconds;
                case "fishing": return FishingSeconds;
                case "pat": return 2.35;
                case "invite": return 3.3;
                case "settle": return .76;
                default: return 0;
            }
        }

        internal void SetFrame(string name, double seconds, Animation idle, double direction = 0)
        {
            scene = name;
            releaseDirection = direction;
            asleep = name == "nap";
            time = name == "fishing" ? seconds * 6.8 / FishingSeconds : seconds;
            // Hold the closed-eye sample of the original blink, then play the shallow wake-up in reverse.
            double ms = asleep ? 2230 + 290 * Ease((Math.Min(time, NapSeconds - time) - .25) / .95)
                : seconds * 1000;
            if (name == "pat") ms = 2200 + 320 * Ease((Math.Min(seconds, Duration(name) - seconds) - .18) / .43);
            if (name == "invite") ms = seconds * 1300;
            pose = idle.Frames[(int)(ms / idle.Interval) % idle.Frames.Length];
            InvalidateVisual();
        }

        private static double Ease(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            return v * v * (3 - 2 * v);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (pose == null) return;
            if (scene == "pat" || scene == "invite" || scene == "settle")
            {
                double left = Duration(scene) - time;
                double amountIn = Ease(time / .46) * Ease(left / .56);
                double angle = 0, dip = 0;
                if (scene == "settle")
                {
                    double impulse = Math.Sin(14 * time) * Math.Exp(-5 * time) * Ease(left / .22);
                    angle = 7 * releaseDirection * impulse;
                    dip = 6 * impulse;
                }
                else if (scene == "pat")
                {
                    angle = -4 * amountIn;
                    dip = amountIn * (3 + 1.4 * Math.Sin(6 * time));
                }
                else angle = amountIn * (5 * Math.Cos(1.7 * time) - 1.5);
                dc.PushTransform(new RotateTransform(angle, 50, 103));
                dc.DrawImage(pose, new Rect(0, dip, 100, 108 - dip));
                dc.Pop();
                if (scene == "pat")
                {
                    dc.PushOpacity(amountIn);
                    dc.PushTransform(new TranslateTransform(17 + 2 * Math.Sin(4 * time), 30 - 10 * time));
                    dc.DrawGeometry(Brushes.HotPink, null, Heart);
                    dc.Pop(); dc.Pop();
                }
                return;
            }
            if (asleep)
            {
                double settle = Ease(time / 1.4) * Ease((NapSeconds - time) / 1.3);
                double breath = Math.Sin(time * 2.5);
                dc.PushTransform(new RotateTransform((4 + breath) * settle, 50, 100));
                dc.DrawImage(pose, new Rect(0, (3 + breath) * settle, 100, 108 - (3 + breath) * settle));
                dc.Pop();
                for (int i = 0; i < 2; i++)
                {
                    double phase = (time / 2.6 + i * .5) % 1;
                    dc.PushOpacity(settle * Math.Sin(phase * Math.PI));
                    dc.PushTransform(new TranslateTransform(17 - 10 * phase, 39 - 25 * phase));
                    dc.PushTransform(new ScaleTransform(.65 + phase * .6, .65 + phase * .6));
                    dc.DrawGeometry(null, SleepInk, SleepMark);
                    dc.Pop(); dc.Pop(); dc.Pop();
                }
                return;
            }
            double amount = Ease(time / .65) * Ease((6.8 - time) / .72);
            double lift = Ease((time - 3.65) / .55) * Ease((5.9 - time) / .85);
            double tilt = -3.0 + 6 * lift;
            dc.PushTransform(new RotateTransform(tilt * amount, 50, 99));
            dc.DrawImage(pose, new Rect(0, 0, 100, 108));
            dc.PushOpacity(amount);
            DrawFishing(dc, lift);
            dc.Pop();
            dc.Pop();
        }

        private void DrawFishing(DrawingContext dc, double lift)
        {
            double nibble = Math.Max(0, 1 - Math.Abs(time - 2.98) / .65);
            double dip = nibble * 4 * (1 - Math.Cos((time - 2.33) * 11));
            var rotate = new RotateTransform(29 * lift, 44, 59);
            Point tip = rotate.Transform(new Point(9, 39));
            Point floatAt = new Point(10 + 3 * lift + Math.Sin(time * 2) * 1.4, 84 + dip - 27 * lift);
            dc.DrawEllipse(null, Ripple, new Point(12, 88), 6 + nibble * 3, 1.6);
            dc.PushTransform(rotate);
            dc.DrawGeometry(null, Pole, Rod);
            dc.Pop();
            dc.DrawLine(Line, tip, floatAt);
            dc.DrawEllipse(Brushes.Coral, null, floatAt, 2, 3);
            dc.DrawEllipse(Brushes.WhiteSmoke, null, new Point(floatAt.X, floatAt.Y + 1), 1.8, 1.4);
            if (lift <= .025) return;
            dc.PushOpacity(Ease(lift * 4));
            dc.PushTransform(new TranslateTransform(floatAt.X + 2, floatAt.Y + 8));
            dc.PushTransform(new RotateTransform(-53 + 20 * Math.Sin(time * 12)));
            dc.DrawGeometry(Brushes.DeepSkyBlue, Edge, FishTail);
            dc.DrawEllipse(Brushes.LightSkyBlue, Edge, new Point(), 5.8, 3.2);
            dc.DrawEllipse(Ink, null, new Point(-3, -.6), .8, .8);
            dc.Pop(); dc.Pop(); dc.Pop();
        }

    }
}
