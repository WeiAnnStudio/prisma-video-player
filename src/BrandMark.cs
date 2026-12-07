// SPDX-License-Identifier: GPL-3.0-or-later
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;

namespace Prisma
{
    internal static class BrandMark
    {
        private static readonly Bitmap Mark = Load();

        private static Bitmap Load()
        {
            using (Stream stream = typeof(BrandMark).Assembly.GetManifestResourceStream("Prisma.BrandMark.png"))
            using (var image = new Bitmap(stream))
                return new Bitmap(image);
        }

        public static void Draw(Graphics graphics, RectangleF bounds)
        {
            GraphicsState state = graphics.Save();
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(Mark, bounds);
            graphics.Restore(state);
        }
    }
}
