using System;
using System.Windows;
using System.Windows.Media;

namespace XiaobaDesktop
{
    // Keep the line and fish inside the pet's normal 100 x 108 DIP viewport.
    internal sealed class PetActivity : FrameworkElement
    {
        internal const double FishingSeconds = 6.8;
        private double time;
        private ImageSource pose;
        private static readonly Brush Ink = Brushes.MidnightBlue, Water = Brushes.LightSkyBlue;
        private static readonly Pen Edge = new Pen(Brushes.SteelBlue, 1.05);
        private static readonly Geometry FishTail = Geometry.Parse("M 4,0 L 9,-3.5 Q 8,0 9,3.5 Z");
        private static readonly Geometry Rod = Geometry.Parse("M 44,59 Q 28,43 9,39");

        internal void SetFrame(double seconds, ImageSource frame)
        {
            time = seconds; pose = frame; InvalidateVisual();
        }

        private static double Ease(double v)
        {
            v = Math.Max(0, Math.Min(1, v));
            return v * v * (3 - 2 * v);
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (pose == null) return;
            double amount = Ease(time / .65) * Ease((FishingSeconds - time) / .72);
            double lift = Ease((time - 3.65) / .55) * Ease((5.9 - time) / .85);
            double tilt = -3.0 + 6 * lift;
            dc.PushTransform(new RotateTransform(tilt * amount, 50, 99));
            dc.DrawImage(pose, new Rect(0, 0, 100, 108));
            dc.Pop();
            dc.PushOpacity(amount);
            DrawFishing(dc, lift);
            dc.Pop();
        }

        private void DrawFishing(DrawingContext dc, double lift)
        {
            double nibble = Math.Max(0, 1 - Math.Abs(time - 2.98) / .65);
            double dip = nibble * 4 * (1 - Math.Cos((time - 2.33) * 11));
            var rotate = new RotateTransform(29 * lift, 44, 59);
            Point tip = rotate.Transform(new Point(9, 39));
            Point floatAt = new Point(10 + 3 * lift + Math.Sin(time * 2) * 1.4, 84 + dip - 27 * lift);
            dc.DrawEllipse(null, new Pen(Water, 1), new Point(12, 88), 6 + nibble * 3, 1.6);
            dc.PushTransform(rotate);
            dc.DrawGeometry(null, new Pen(Brushes.SaddleBrown, 1.8), Rod);
            dc.Pop();
            dc.DrawLine(new Pen(Brushes.SlateGray, .85), tip, floatAt);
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
