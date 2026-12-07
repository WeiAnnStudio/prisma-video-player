// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace Prisma
{
    public sealed class TranscriptSegment
    {
        public double Start, End;   // segundos desde el principio del vídeo
        public string Text = "";
    }

    // La transcripción de un vídeo: frases con su momento. Se guarda junto a las notas, con el
    // mismo nombre y «.transcripcion.json», en el mismo formato que en el Mac.
    public sealed class Transcript
    {
        public int Version = 1;
        public string Language = "", Engine = "";
        public List<TranscriptSegment> Segments = new List<TranscriptSegment>();
        private const int MaxBytes = 32 * 1024 * 1024;

        public static string StoragePath(string dataFolder, string media)
        {
            string markers = ReviewDocument.StoragePath(dataFolder, media);
            return Path.Combine(Path.GetDirectoryName(markers), Path.GetFileNameWithoutExtension(markers) + ".transcripcion.json");
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            string temp = path + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer { MaxJsonLength = MaxBytes }.Serialize(this), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
        }

        public static Transcript Load(string path)
        {
            if (new FileInfo(path).Length > MaxBytes) throw new InvalidDataException("La transcripción guardada es demasiado grande.");
            Transcript t = new JavaScriptSerializer { MaxJsonLength = MaxBytes }.Deserialize<Transcript>(File.ReadAllText(path));
            if (t == null || t.Segments == null) throw new InvalidDataException("La transcripción guardada está vacía.");
            t.Segments = t.Segments.Where(s => s != null && !string.IsNullOrWhiteSpace(s.Text) && s.Start >= 0).OrderBy(s => s.Start).ToList();
            foreach (TranscriptSegment s in t.Segments) { s.Text = s.Text.Trim(); if (s.End < s.Start) s.End = s.Start; }
            return t;
        }

        // Índices de las frases que contienen todas las palabras buscadas, sin distinguir
        // mayúsculas ni tildes («cancion» encuentra «Canción»). Sin texto: todas.
        public List<int> Search(string query)
        {
            string[] words = Fold(query).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            List<int> found = new List<int>();
            for (int i = 0; i < Segments.Count; i++)
            {
                string text = Fold(Segments[i].Text);
                if (words.All(w => text.Contains(w))) found.Add(i);
            }
            return found;
        }

        // La frase que se oye en ese segundo (o la última que empezó antes); -1 si ninguna.
        public int SegmentAt(double seconds)
        {
            int found = -1;
            for (int i = 0; i < Segments.Count && Segments[i].Start <= seconds + 0.05; i++) found = i;
            return found;
        }

        public static string Fold(string text)
        {
            string decomposed = (text ?? "").ToLowerInvariant().Normalize(NormalizationForm.FormD);
            StringBuilder result = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) result.Append(char.IsWhiteSpace(c) ? ' ' : c);
            return result.ToString();
        }
    }
}
