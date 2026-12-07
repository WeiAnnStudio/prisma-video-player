// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Prisma
{
    // Panel de transcripción junto al vídeo: el botón para transcribir, un buscador y las frases
    // con su código de tiempo. Clic en una frase: el vídeo salta ahí. Mientras se reproduce, la
    // frase que suena queda marcada.
    internal sealed class TranscriptPanel : UserControl
    {
        private readonly Label heading = MakeLabel("Transcripción", 14, Theme.Ink), state = MakeLabel("", 9, Theme.Muted), found = MakeLabel("", 9, Theme.Accent);
        private readonly FlatButton start = new FlatButton("Transcribir vídeo", "Transcribir el audio del vídeo en este equipo", true);
        private readonly FlatButton cancel = new FlatButton("Cancelar", "Cancelar la transcripción", false);
        private readonly SurfacePanel searchBox = new SurfacePanel();
        private readonly TextBox search = new TextBox();
        private readonly ListBox list = new ListBox();
        private readonly Label empty = MakeLabel("", 10, Theme.Muted);
        private readonly Font codeFont = Typography.Mono(9f), bodyFont = Typography.Ui(9.5f);
        private Transcript transcript;
        private List<int> shown = new List<int>();
        private int current = -1;
        private float scale = 1;
        private bool busy;
        public Func<double, string> Timecode;
        public event Action Transcribe, Cancel;
        public event Action<double> Jump;

        private static Label MakeLabel(string text, float size, Color color)
        {
            return new Label { Text = text, Font = Typography.Ui(size), ForeColor = color, BackColor = Color.Transparent, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        }
        private int S(int n) { return (int)Math.Round(n * scale); }

        public TranscriptPanel()
        {
            AutoScaleMode = AutoScaleMode.None; DoubleBuffered = true; BackColor = Theme.Panel; ForeColor = Theme.Ink;
            heading.Font = Typography.Heading(14);
            start.Icon = Symbol.Transcript; cancel.Outlined = true; cancel.Visible = false;
            search.BorderStyle = BorderStyle.None; search.BackColor = Theme.Background; search.ForeColor = Theme.Ink; search.Font = Typography.Ui(10);
            search.AccessibleName = "Buscar en la transcripción"; searchBox.Controls.Add(search);
            search.Enter += delegate { searchBox.Highlight = true; searchBox.Invalidate(); };
            search.Leave += delegate { searchBox.Highlight = false; searchBox.Invalidate(); };
            search.TextChanged += delegate { Filter(); };
            search.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter) { NextResult(); e.Handled = e.SuppressKeyPress = true; }
                if (e.KeyCode == Keys.Escape) { search.Text = ""; e.Handled = e.SuppressKeyPress = true; }
            };
            list.BackColor = Theme.Panel; list.BorderStyle = BorderStyle.None; list.DrawMode = DrawMode.OwnerDrawVariable;
            list.IntegralHeight = false; list.AccessibleName = "Frases de la transcripción"; Theme.DarkScrollbars(list);
            list.MeasureItem += delegate(object sender, MeasureItemEventArgs e) { e.ItemHeight = Math.Min(255, MeasureRow(e.Index)); };
            list.DrawItem += DrawRow;
            list.MouseClick += delegate(object sender, MouseEventArgs e) { int i = list.IndexFromPoint(e.Location); if (i >= 0) Open(i); };
            list.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && list.SelectedIndex >= 0) { Open(list.SelectedIndex); e.Handled = true; } };
            empty.TextAlign = ContentAlignment.MiddleCenter;
            start.Click += delegate { if (Transcribe != null) Transcribe(); };
            cancel.Click += delegate { if (Cancel != null) Cancel(); };
            Controls.AddRange(new Control[] { heading, state, start, cancel, searchBox, found, list, empty });
            Resize += delegate { Arrange(); };
            SetTranscript(null, false);
        }

        public void SetScale(float value) { scale = value; Arrange(); }

        private void Arrange()
        {
            int pad = S(18), w = Math.Max(S(200), ClientSize.Width - 2 * pad), h = ClientSize.Height;
            heading.SetBounds(pad, S(16), w, S(30));
            state.SetBounds(pad, S(47), w, S(22));
            start.SetBounds(pad, S(78), busy ? w - S(104) : w, S(36));
            cancel.SetBounds(pad + w - S(94), S(78), S(94), S(36));
            searchBox.SetBounds(pad, S(126), w, S(36)); search.SetBounds(S(12), S(8), Math.Max(1, w - S(24)), S(22));
            found.SetBounds(pad, S(166), w, S(20));
            list.SetBounds(pad, S(190), w, Math.Max(0, h - S(200)));
            empty.Bounds = list.Bounds;
            Invalidate(); list.Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, 0, 0, Height);
        }

        // Una transcripción nueva (o ninguna). available: hay vídeo abierto.
        public void SetTranscript(Transcript value, bool available)
        {
            transcript = value; current = -1;
            start.Enabled = available && !busy;
            start.Text = value == null ? "Transcribir vídeo" : "Volver a transcribir";
            state.Text = !available ? "Abre un vídeo para transcribirlo" : value == null ? "Este vídeo aún no está transcrito" : value.Segments.Count + " frases" + (value.Language.Length > 0 ? " · idioma: " + value.Language : "");
            searchBox.Enabled = value != null;
            empty.Text = !available ? "Todo listo para transcribir\n\nAbre un vídeo." : value == null ? "Pulsa «Transcribir vídeo».\n\nSe hace en este equipo y el vídeo\nno sale de él. Luego puedes buscar\npalabras y saltar a cada frase." : "La transcripción está vacía:\nno se ha reconocido voz.";
            Filter();
        }

        public void SetBusy(bool value, string text)
        {
            busy = value; cancel.Visible = value; start.Enabled = !value; state.Text = text;
            Arrange();
        }

        public void SetProgress(string text) { state.Text = text; }

        // Marca la frase que suena en ese segundo y la deja a la vista.
        public void Follow(double seconds)
        {
            if (transcript == null) return;
            int now = transcript.SegmentAt(seconds);
            if (now == current) return;
            current = now;
            int row = shown.IndexOf(now);
            if (row >= 0 && !list.Focused && (row < list.TopIndex || row > list.TopIndex + Math.Max(1, list.Height / S(52)) - 2)) list.TopIndex = Math.Max(0, row - 1);
            list.Invalidate();
        }

        public void FocusSearch() { search.Focus(); search.SelectAll(); }

        private void Filter()
        {
            shown = transcript == null ? new List<int>() : transcript.Search(search.Text);
            list.BeginUpdate(); list.Items.Clear();
            foreach (int i in shown) list.Items.Add(i);
            list.EndUpdate();
            bool searching = search.Text.Trim().Length > 0;
            found.Text = transcript == null ? "" : searching ? (shown.Count == 0 ? "Sin resultados" : shown.Count == 1 ? "1 frase · Intro: ir a ella" : shown.Count + " frases · Intro: ir a la siguiente") : "";
            empty.Visible = list.Items.Count == 0 && !(transcript != null && searching);
        }

        private void NextResult()
        {
            if (list.Items.Count == 0) return;
            int next = (list.SelectedIndex + 1) % list.Items.Count;
            list.SelectedIndex = next; Open(next);
            search.Focus();
        }

        private void Open(int row)
        {
            if (transcript == null || row < 0 || row >= shown.Count || Jump == null) return;
            Jump(transcript.Segments[shown[row]].Start);
        }

        private int MeasureRow(int row)
        {
            if (transcript == null || row < 0 || row >= shown.Count) return S(40);
            int width = Math.Max(S(100), list.ClientSize.Width - S(24));
            Size size = TextRenderer.MeasureText(transcript.Segments[shown[row]].Text, bodyFont, new Size(width, 1000), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return S(34) + Math.Min(S(150), size.Height);
        }

        private void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || transcript == null || e.Index >= shown.Count) return;
            int index = shown[e.Index];
            TranscriptSegment segment = transcript.Segments[index];
            Graphics g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Brush b = new SolidBrush(Theme.Panel)) g.FillRectangle(b, e.Bounds);
            bool selected = (e.State & DrawItemState.Selected) != 0, playing = index == current;
            Rectangle card = new Rectangle(e.Bounds.X + 1, e.Bounds.Y + 2, e.Bounds.Width - 3, e.Bounds.Height - S(6));
            Theme.Box(g, card, S(8), playing ? Theme.AccentSoft : selected ? Color.FromArgb(32, 43, 43) : Theme.Card, playing || selected ? Color.FromArgb(72, 122, 106) : Theme.Border);
            string code = Timecode == null ? PlayerForm.Clock(segment.Start) : Timecode(segment.Start);
            TextRenderer.DrawText(g, code, codeFont, new Rectangle(card.X + S(10), card.Y + S(6), card.Width - S(20), S(18)), Theme.Accent, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, segment.Text, bodyFont, new Rectangle(card.X + S(10), card.Y + S(26), card.Width - S(20), card.Height - S(30)), Theme.Ink, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { codeFont.Dispose(); bodyFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
