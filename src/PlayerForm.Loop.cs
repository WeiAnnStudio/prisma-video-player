// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Globalization;
using System.Text;
using System.Windows.Forms;

namespace Prisma
{
    // In / Out para repetir un tramo en bucle (I, O, Alt+X para quitarlos) y las guías de seguridad
    // sobre la imagen (G): zona de acción al 93 %, zona de títulos al 90 % y cruz en el centro.
    internal sealed partial class PlayerForm
    {
        private double loopIn = -1, loopOut = -1;
        private ToolStripMenuItem guidesItem;
        private string guidesSignature = "";
        private const double ActionSafe = 0.93, TitleSafe = 0.90, CrossSize = 0.04;
        private const int GuidesOverlay = 7;   // número del dibujo de Prisma sobre la imagen de libmpv

        private void AddLoopMenu(ToolStripMenuItem playback)
        {
            playback.DropDownItems.Add(new ToolStripSeparator());
            playback.DropDownItems.Add(Item("Marcar entrada (In)    I", delegate { SetLoopPoint(true); }));
            playback.DropDownItems.Add(Item("Marcar salida (Out)    O", delegate { SetLoopPoint(false); }));
            playback.DropDownItems.Add(Item("Ir a la entrada    Mayús+I", delegate { GoToLoopPoint(true); }));
            playback.DropDownItems.Add(Item("Ir a la salida    Mayús+O", delegate { GoToLoopPoint(false); }));
            playback.DropDownItems.Add(Item("Quitar In y Out    Alt+X", ClearLoop));
        }

        private void AddGuidesMenu(ToolStripMenuItem view)
        {
            guidesItem = Item("Guías de seguridad y centro    G", ToggleGuides); guidesItem.Checked = settings.ShowGuides;
            view.DropDownItems.Add(guidesItem);
        }

        // Con In y Out puestos, el tramo se repite en bucle hasta quitarlos.
        private void SetLoopPoint(bool isIn)
        {
            if (engine == null || engine.Flag("idle-active")) return;
            double now = review != null ? CurrentFrame() / review.Fps : engine.Number("time-pos");
            if (isIn) loopIn = now; else loopOut = now;
            if (loopIn >= 0 && loopOut >= 0 && loopOut < loopIn) { double t = loopIn; loopIn = loopOut; loopOut = t; }
            ApplyLoop();
            string where = review != null ? review.Timecode(CurrentFrame()) : Clock(now);
            Notice((isIn ? "Entrada (In) en " : "Salida (Out) en ") + where + (LoopActive ? " · el tramo se repite en bucle" : ""), false);
        }

        private bool LoopActive { get { return loopIn >= 0 && loopOut > loopIn; } }

        private void GoToLoopPoint(bool isIn)
        {
            double target = isIn ? loopIn : loopOut;
            if (engine == null || target < 0) { Notice(isIn ? "No hay entrada (In) marcada." : "No hay salida (Out) marcada.", false); return; }
            StopReverseShuttle(); engine.Command("seek", P(target), "absolute+exact"); stopped = false;
        }

        private void ClearLoop()
        {
            if (loopIn < 0 && loopOut < 0) return;
            loopIn = loopOut = -1; ApplyLoop(); Notice("In y Out quitados", false);
        }

        private void ResetLoop() { loopIn = loopOut = -1; ApplyLoop(); }

        private void ApplyLoop()
        {
            if (engine != null)
            {
                engine.Set("ab-loop-a", LoopActive ? P(loopIn) : "no");
                engine.Set("ab-loop-b", LoopActive ? P(loopOut) : "no");
            }
            audioStrip.InPoint = loopIn; audioStrip.OutPoint = loopOut; audioStrip.Invalidate();
            seek.InPoint = duration > 0 && loopIn >= 0 ? loopIn / duration : -1;
            seek.OutPoint = duration > 0 && loopOut >= 0 ? loopOut / duration : -1;
            seek.Invalidate();
        }

        private void ToggleGuides()
        {
            settings.ShowGuides = !settings.ShowGuides; guidesItem.Checked = settings.ShowGuides;
            guidesSignature = "";
            Notice(settings.ShowGuides ? "Guías: acción 93 %, títulos 90 % y centro" : "Guías ocultas", false);
            UpdateGuides();
        }

        // Cada tick: si cambió el tamaño de la ventana o el zoom, se vuelven a dibujar en su sitio.
        // libmpv dice dónde queda la imagen dentro de la ventana (osd-dimensions), con zoom incluido.
        private void UpdateGuides()
        {
            if (engine == null) return;
            bool show = settings.ShowGuides && !video.Empty;
            double w = engine.Number("osd-dimensions/w"), h = engine.Number("osd-dimensions/h");
            double left = engine.Number("osd-dimensions/ml"), top = engine.Number("osd-dimensions/mt");
            double right = engine.Number("osd-dimensions/mr"), bottom = engine.Number("osd-dimensions/mb");
            string signature = show ? string.Join(",", new[] { w, h, left, top, right, bottom }) : "";
            if (signature == guidesSignature) return;
            guidesSignature = signature;
            if (!show || w <= 0 || h <= 0) { engine.Command("osd-overlay", GuidesOverlay.ToString(CultureInfo.InvariantCulture), "none", ""); return; }
            double x = left, y = top, vw = w - left - right, vh = h - top - bottom;
            StringBuilder ass = new StringBuilder();
            ass.Append(Outline(x, y, vw, vh, ActionSafe, "FFFFFF", "60")).Append('\n');
            ass.Append(Outline(x, y, vw, vh, TitleSafe, "68C2F5", "40")).Append('\n');
            double cx = x + vw / 2, cy = y + vh / 2, arm = Math.Min(vw, vh) * CrossSize;
            ass.Append("{\\an7\\pos(0,0)\\bord0\\shad0\\1c&HFFFFFF&\\1a&H30&\\p1}")
               .Append(Rect(cx - arm, cy - 0.75, cx + arm, cy + 0.75)).Append(' ').Append(Rect(cx - 0.75, cy - arm, cx + 0.75, cy + arm)).Append("{\\p0}");
            engine.Command("osd-overlay", GuidesOverlay.ToString(CultureInfo.InvariantCulture), "ass-events", ass.ToString(), N(w), N(h), "0", "no", "no");
        }

        // Rectángulo centrado en la imagen, al porcentaje indicado, solo el borde. Color en BGR de ASS.
        private static string Outline(double x, double y, double w, double h, double fraction, string bgr, string alpha)
        {
            double mx = w * (1 - fraction) / 2, my = h * (1 - fraction) / 2;
            return "{\\an7\\pos(0,0)\\bord1\\shad0\\1a&HFF&\\3c&H" + bgr + "&\\3a&H" + alpha + "&\\p1}" + Rect(x + mx, y + my, x + w - mx, y + h - my) + "{\\p0}";
        }

        private static string Rect(double x0, double y0, double x1, double y1)
        {
            return "m " + N(x0) + " " + N(y0) + " l " + N(x1) + " " + N(y0) + " " + N(x1) + " " + N(y1) + " " + N(x0) + " " + N(y1);
        }

        private static string N(double v) { return Math.Round(v).ToString(CultureInfo.InvariantCulture); }
    }
}
