// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Prisma
{
    // Orden de las notas en el tiempo: nombres «Nota N» que siguen la posición, mover una nota
    // y pasar a la anterior o la siguiente. Lo mismo que PrismaCore en el Mac.
    public sealed partial class ReviewDocument
    {
        private static readonly Regex DefaultName = new Regex(@"^Nota( \d+)?$");

        // Las notas por orden de aparición en el vídeo (a igual fotograma, por orden de creación).
        public List<ReviewMarker> Ordered()
        {
            return Markers.Select((m, i) => new { m, i }).OrderBy(x => x.m.Frame).ThenBy(x => x.i).Select(x => x.m).ToList();
        }

        // Las notas que siguen llamándose «Nota N» se renumeran según su orden en el vídeo: al borrar
        // la 2 la 3 pasa a ser la 2, y nunca quedan dos «Nota 3». Los títulos escritos a mano no cambian.
        public void RenumberDefaultNames()
        {
            List<ReviewMarker> ordered = Ordered();
            for (int i = 0; i < ordered.Count; i++)
                if (IsDefaultName(ordered[i].Name)) ordered[i].Name = "Nota " + (i + 1);
        }

        public static bool IsDefaultName(string name) { return DefaultName.IsMatch(name ?? ""); }

        // Nombre para una nota nueva en ese fotograma, según el lugar que ocupará.
        public string DefaultNameAt(long frame)
        {
            return "Nota " + (Markers.Count(m => m.Frame <= frame) + 1);
        }

        // La nota anterior (direction -1) o siguiente (+1) en el vídeo; null si no hay.
        public ReviewMarker Neighbor(ReviewMarker marker, int direction)
        {
            List<ReviewMarker> ordered = Ordered();
            int index = ordered.IndexOf(marker);
            if (index < 0) return null;
            int next = index + Math.Sign(direction);
            return next >= 0 && next < ordered.Count ? ordered[next] : null;
        }

        public long ClampFrame(long frame) { return Math.Max(0, Math.Min(Math.Max(0, DurationFrames - 1), frame)); }
    }
}
