// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Prisma
{
    // Franja de audio bajo el vídeo: la forma de onda (canal izquierdo arriba, derecho abajo, con
    // las notas, el In/Out y el cabezal) y el picómetro (nivel de pico de cada canal en dBFS).
    // Cada una se muestra u oculta por separado. Clic o arrastrar sobre la onda mueve el cabezal.
    internal sealed class AudioStrip : Control
    {
        public static readonly Color Wave = Color.FromArgb(70, 112, 100), WavePlayed = Theme.Accent;
        public static readonly Color Marker = Color.FromArgb(245, 194, 104), Loop = Color.FromArgb(60, 128, 224, 193);
        public static readonly Color MeterLow = Theme.Accent, MeterMid = Color.FromArgb(245, 194, 104), MeterHigh = Color.FromArgb(255, 120, 104);
        private const double MeterFloor = -60, MeterMid1 = -18, MeterHot = -6;

        public bool ShowWave = true, ShowMeter = true;
        public AudioPeaks Peaks;
        public string Status = "";
        public double Duration, InPoint = -1, OutPoint = -1;
        public double[] Markers = new double[0];          // fracciones de la duración, como en la barra
        public Func<double> Clock;                        // segundos del cabezal
        public Func<bool> Playing;
        public event Action<double, bool> Seek;           // fracción, final (al soltar)

        private readonly Timer refresh = new Timer { Interval = 40 };
        private Bitmap waveCache, playedCache;
        private AudioPeaks cachedPeaks;
        private Size cachedSize;
        private double position, holdLeft = -96, holdRight = -96, levelLeft = -96, levelRight = -96;
        private bool dragging;

        public AudioStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Panel; Cursor = Cursors.Hand; AccessibleName = "Forma de onda y picómetro";
            refresh.Tick += delegate { Advance(); };
        }

        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); refresh.Enabled = Visible; }

        public float Dpi = 1;                             // escala de la pantalla (1 = 96 ppp)
        private Rectangle WaveArea { get { int pad = (int)(16 * Dpi); return new Rectangle(pad, (int)(6 * Dpi), Math.Max(1, (ShowMeter ? Width - MeterWidth - (int)(12 * Dpi) : Width) - 2 * pad), Height - (int)(12 * Dpi)); } }
        private int MeterWidth { get { return ShowWave ? (int)(200 * Dpi) : Width - (int)(32 * Dpi); } }
        private Rectangle MeterArea { get { int w = MeterWidth; return new Rectangle(Width - w - (int)(16 * Dpi), (int)(6 * Dpi), w, Height - (int)(12 * Dpi)); } }

        // Cada 40 ms: el cabezal y el nivel del picómetro, con caída suave como en un medidor real.
        private void Advance()
        {
            double now = Clock == null ? 0 : Clock();
            bool playing = Playing != null && Playing();
            double left = -96, right = -96;
            if (playing && Peaks != null)
            {
                left = AudioPeaks.Decibels(Peaks.Peak(0, now - 0.06, now));
                right = AudioPeaks.Decibels(Peaks.Peak(1, now - 0.06, now));
            }
            levelLeft = Math.Max(left, levelLeft - 1.2); levelRight = Math.Max(right, levelRight - 1.2);
            holdLeft = Math.Max(levelLeft, holdLeft - 0.35); holdRight = Math.Max(levelRight, holdRight - 0.35);
            if (Math.Abs(now - position) > 0.0005 || playing || levelLeft > -96 || levelRight > -96) { position = now; Invalidate(); }
        }

        public void ResetMeter() { levelLeft = levelRight = holdLeft = holdRight = -96; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias; g.Clear(BackColor);
            if (ShowWave) PaintWave(g, WaveArea);
            if (ShowMeter) PaintMeter(g, MeterArea);
        }

        private void PaintWave(Graphics g, Rectangle r)
        {
            Theme.Box(g, r, 6 * Dpi, Theme.Background, Theme.Border);
            if (Peaks == null || Duration <= 0)
            {
                TextRenderer.DrawText(g, Status.Length > 0 ? Status : "Forma de onda", Font, r, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }
            Rectangle inner = Rectangle.Inflate(r, -1, -2);
            BuildCache(inner.Size);
            float x = inner.X + (float)Math.Max(0, Math.Min(1, position / Duration)) * inner.Width;
            g.DrawImageUnscaled(waveCache, inner.Location);
            g.SetClip(new RectangleF(inner.X, inner.Y, x - inner.X, inner.Height));
            g.DrawImageUnscaled(playedCache, inner.Location);
            g.ResetClip();
            if (InPoint >= 0 || OutPoint >= 0)
            {
                float a = inner.X + (float)(Math.Max(0, InPoint) / Duration) * inner.Width;
                float b = inner.X + (float)((OutPoint >= 0 ? OutPoint : Duration) / Duration) * inner.Width;
                using (Brush shade = new SolidBrush(Loop)) g.FillRectangle(shade, a, inner.Y, Math.Max(1, b - a), inner.Height);
                using (Pen edge = new Pen(Theme.Accent, 1.5f * Dpi)) { if (InPoint >= 0) g.DrawLine(edge, a, inner.Y, a, inner.Bottom); if (OutPoint >= 0) g.DrawLine(edge, b, inner.Y, b, inner.Bottom); }
            }
            using (Pen marker = new Pen(Marker, 1.5f * Dpi)) foreach (double m in Markers) { float mx = inner.X + (float)m * inner.Width; g.DrawLine(marker, mx, inner.Y, mx, inner.Bottom); }
            using (Pen head = new Pen(Theme.Ink, 1.5f * Dpi)) g.DrawLine(head, x, r.Y, x, r.Bottom);
        }

        // La onda se dibuja una vez por tamaño: dos copias, la ya reproducida (color de acento) y la que falta.
        private void BuildCache(Size size)
        {
            if (waveCache != null && cachedPeaks == Peaks && cachedSize == size) return;
            if (waveCache != null) { waveCache.Dispose(); playedCache.Dispose(); }
            waveCache = DrawWave(size, Wave); playedCache = DrawWave(size, WavePlayed);
            cachedPeaks = Peaks; cachedSize = size;
        }

        private Bitmap DrawWave(Size size, Color color)
        {
            Bitmap image = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height));
            using (Graphics g = Graphics.FromImage(image))
            using (Pen pen = new Pen(color))
            {
                float lane = size.Height / 2f, perPixel = (float)(Duration / Math.Max(1, size.Width));
                for (int x = 0; x < size.Width; x++)
                {
                    double from = x * perPixel, to = from + perPixel;
                    float l = Peaks.Peak(0, from, to) * (lane / 2 - 1), rr = Peaks.Peak(1, from, to) * (lane / 2 - 1);
                    g.DrawLine(pen, x, lane / 2 - l, x, lane / 2 + l + 0.5f);
                    g.DrawLine(pen, x, lane + lane / 2 - rr, x, lane + lane / 2 + rr + 0.5f);
                }
            }
            return image;
        }

        private void PaintMeter(Graphics g, Rectangle r)
        {
            Theme.Box(g, r, 6 * Dpi, Theme.Background, Theme.Border);
            int label = (int)(18 * Dpi), pad = (int)(8 * Dpi);
            Rectangle bars = new Rectangle(r.X + label + pad, r.Y + pad, r.Width - label - 2 * pad, (int)((r.Height - 2 * pad) * 0.62));
            int barHeight = Math.Max(2, (bars.Height - (int)(4 * Dpi)) / 2);
            PaintBar(g, "I", new Rectangle(bars.X, bars.Y, bars.Width, barHeight), levelLeft, holdLeft, r.X + pad);
            PaintBar(g, "D", new Rectangle(bars.X, bars.Bottom - barHeight, bars.Width, barHeight), levelRight, holdRight, r.X + pad);
            using (Font small = Typography.Ui(7f))
                foreach (int db in new[] { -48, -36, -24, -18, -12, -6, 0 })
                {
                    float tx = bars.X + (float)Fraction(db) * bars.Width;
                    TextRenderer.DrawText(g, db.ToString(), small, new Point((int)tx - (int)(9 * Dpi), bars.Bottom + (int)(2 * Dpi)), Theme.Muted);
                }
        }

        private void PaintBar(Graphics g, string name, Rectangle bar, double level, double hold, int labelX)
        {
            using (Font small = Typography.Ui(7f)) TextRenderer.DrawText(g, name, small, new Rectangle(labelX, bar.Y - 2, (int)(14 * Dpi), bar.Height + 4), Theme.Muted, TextFormatFlags.VerticalCenter);
            using (Brush track = new SolidBrush(Theme.Card)) g.FillRectangle(track, bar);
            float w = (float)Fraction(level) * bar.Width;
            float mid = (float)Fraction(MeterMid1) * bar.Width, hot = (float)Fraction(MeterHot) * bar.Width;
            using (Brush low = new SolidBrush(MeterLow), middle = new SolidBrush(MeterMid), high = new SolidBrush(MeterHigh))
            {
                g.FillRectangle(low, bar.X, bar.Y, Math.Min(w, mid), bar.Height);
                if (w > mid) g.FillRectangle(middle, bar.X + mid, bar.Y, Math.Min(w, hot) - mid, bar.Height);
                if (w > hot) g.FillRectangle(high, bar.X + hot, bar.Y, w - hot, bar.Height);
            }
            if (hold > MeterFloor)
            {
                float hx = bar.X + (float)Fraction(hold) * bar.Width;
                using (Pen p = new Pen(hold > MeterHot ? MeterHigh : Theme.Ink, 2 * Dpi)) g.DrawLine(p, hx, bar.Y, hx, bar.Bottom);
            }
        }

        private static double Fraction(double db) { return Math.Max(0, Math.Min(1, (db - MeterFloor) / -MeterFloor)); }

        private double FractionAt(int x) { Rectangle r = WaveArea; return Math.Max(0, Math.Min(1, (x - r.X) / (double)Math.Max(1, r.Width))); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !ShowWave || Peaks == null || !WaveArea.Contains(e.Location)) return;
            dragging = true; Capture = true; if (Seek != null) Seek(FractionAt(e.X), false);
        }
        protected override void OnMouseMove(MouseEventArgs e) { if (dragging && Seek != null) Seek(FractionAt(e.X), false); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (!dragging) return;
            dragging = false; Capture = false; if (Seek != null) Seek(FractionAt(e.X), true);
        }
        public bool Dragging { get { return dragging; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { refresh.Dispose(); if (waveCache != null) { waveCache.Dispose(); playedCache.Dispose(); } }
            base.Dispose(disposing);
        }
    }
}
