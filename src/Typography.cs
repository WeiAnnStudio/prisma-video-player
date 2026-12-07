// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;

namespace Prisma
{
    internal static class Typography
    {
        private static readonly string UiFamily, HeadingFamily, DisplayFamily, MonoFamily;

        static Typography()
        {
            var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var fonts = new InstalledFontCollection())
                foreach (FontFamily family in fonts.Families)
                    using (family) installed.Add(family.Name);

            UiFamily = installed.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            HeadingFamily = installed.Contains("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";
            DisplayFamily = installed.Contains("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI";
            MonoFamily = installed.Contains("Cascadia Mono") ? "Cascadia Mono" : "Consolas";
        }

        public static Font Ui(float size) { return new Font(UiFamily, size); }
        public static Font Heading(float size) { return new Font(HeadingFamily, size); }
        public static Font Display(float size) { return new Font(DisplayFamily, size, FontStyle.Bold); }
        public static Font Mono(float size) { return new Font(MonoFamily, size); }
    }
}
