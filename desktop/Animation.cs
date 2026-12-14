using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace XiaobaDesktop
{
    internal sealed class Animation
    {
        internal BitmapSource[] Frames;
        internal int Interval;
        private Matrix[] jump;

        // Leave ten logical pixels above the hair without expanding the hit area.
        internal static readonly Matrix Rest = new Matrix(.91, 0, 0, .91, 4.5, 9.72);
        internal Matrix Placement(int frame) { return jump == null ? Rest : jump[frame]; }

        private static byte[] Pixels(BitmapSource frame)
        {
            var source = new FormatConvertedBitmap(frame, PixelFormats.Pbgra32, null, 0);
            var data = new byte[frame.PixelWidth * frame.PixelHeight * 4];
            source.CopyPixels(data, 4 * frame.PixelWidth, 0);
            return data;
        }

        private void RegisterJump()
        {
            // Compensate for the baked-in change in apparent size. Match the supporting
            // foot to the ground, then follow a ballistic arc from push-off to landing.
            jump = new Matrix[Frames.Length];
            double ground = 0, restingArea = 0;
            for (int i = 0; i < Frames.Length; ++i)
            {
                byte[] p = Pixels(Frames[i]);
                int bottom = 0, area = 0;
                for (int j = 3; j < p.Length; j += 4)
                {
                    area += p[j];
                    if (p[j] >= 128) bottom = j / (Frames[i].PixelWidth * 4) + 1;
                }
                if (i == 0) { restingArea = area; ground = bottom; }
                double t = Math.Max(0, Math.Min(1, (i / (Frames.Length - 1.0) - .235) / .53));
                double lift = 4 * t * (1 - t);
                double scale = 1 + lift * (Math.Sqrt(restingArea / Math.Max(1, area)) - 1);
                double dy = (ground - bottom * scale - lift * 10) * 108 / Frames[i].PixelHeight;
                var m = Matrix.Identity;
                m.ScaleAt(scale, scale, 50, 0);
                m.Translate(0, dy);
                m.Append(Rest);
                jump[i] = m;
            }
        }

        // Limit abrupt changes between two consecutive leg poses to a shorter exposure.
        // Premultiplied alpha keeps the transparent edges clean over light and dark windows.
        private void SoftenSteps()
        {
            byte[] previous = Pixels(Frames[0]);
            for (int i = 1; i < Frames.Length; ++i)
            {
                byte[] current = Pixels(Frames[i]);
                int delta = 0;
                for (int j = 0; j < current.Length; ++j) delta += Math.Abs(current[j] - previous[j]);
                if (delta > 5 * current.Length)
                {
                    Frames[i - 1] = Exposure(Frames[i - 1], previous, current);
                    Frames[i] = Exposure(Frames[i], current, previous);
                }
                previous = current;
            }
        }

        private static BitmapSource Exposure(BitmapSource frame, byte[] a, byte[] b)
        {
            byte[] data = new byte[a.Length];
            for (int i = 0; i < a.Length; ++i) data[i] = (byte)((3 * a[i] + b[i] + 2) / 4);
            var result = BitmapSource.Create(frame.PixelWidth, frame.PixelHeight, 96, 96,
                PixelFormats.Pbgra32, null, data, frame.PixelWidth * 4);
            result.Freeze();
            return result;
        }

        // The render clock chooses the sample. A missed refresh never slows the rest of the action.
        internal long FrameAt(string name, long elapsed)
        {
            double stretch = name == "waving" ? 1.30 : name == "jumping" ? 1.12 :
                name == "idle" || name == "running-left" || name == "running-right" ? 1.0 : 1.16;
            return (long)(elapsed / (Interval * stretch));
        }

        internal static Dictionary<string, Animation> Load()
        {
            var motions = new Dictionary<string, Animation>();
            var resources = Assembly.GetExecutingAssembly();
            using (var catalog = new StreamReader(resources.GetManifestResourceStream("animations.txt")))
            {
                string line;
                while ((line = catalog.ReadLine()) != null)
                {
                    var v = line.Split(' ');
                    int width = int.Parse(v[2]), height = int.Parse(v[3]), columns = int.Parse(v[4]);
                    var frames = new BitmapSource[int.Parse(v[1])];
                    var indices = v[6].Split(',');
                    var tiles = new Dictionary<int, BitmapSource>();
                    using (var input = resources.GetManifestResourceStream(v[0] + ".png"))
                    {
                        var bitmap = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        bitmap.Freeze();
                        for (int i = 0; i < frames.Length; i++)
                        {
                            int index = int.Parse(indices[i]);
                            BitmapSource tile;
                            if (!tiles.TryGetValue(index, out tile))
                            {
                                tile = new CroppedBitmap(bitmap, new Int32Rect(index % columns * width,
                                    index / columns * height, width, height));
                                tile.Freeze();
                                tiles.Add(index, tile);
                            }
                            frames[i] = tile;
                        }
                    }
                    var animation = new Animation { Frames = frames, Interval = int.Parse(v[5]) };
                    if (v[0] == "jumping") animation.RegisterJump();
                    if (v[0] == "running-left" || v[0] == "running-right") animation.SoftenSteps();
                    motions.Add(v[0], animation);
                }
            }
            return motions;
        }
    }
}
