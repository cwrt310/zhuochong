using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;

namespace XiaobaDesktop
{
    internal sealed class Animation
    {
        internal BitmapSource[] Frames;
        internal int Interval;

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
                    using (var input = resources.GetManifestResourceStream(v[0] + ".png"))
                    {
                        var bitmap = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        bitmap.Freeze();
                        for (int i = 0; i < frames.Length; i++)
                        {
                            frames[i] = new CroppedBitmap(bitmap, new Int32Rect(i % columns * width, i / columns * height, width, height));
                            frames[i].Freeze();
                        }
                    }
                    motions.Add(v[0], new Animation { Frames = frames, Interval = int.Parse(v[5]) });
                }
            }
            return motions;
        }
    }
}
