// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Forms;

namespace Prisma
{
    // El sonido al avanzar fotograma a fotograma: un segundo motor, solo de audio, con el mismo
    // vídeo. Salta al fotograma nuevo, suena lo que dura ese fotograma y se calla. El motor de la
    // imagen no se toca, así que el fotograma sigue siendo exacto.
    internal sealed class AudioScrubber : IDisposable
    {
        private MpvEngine engine;
        private string media = "";
        private readonly Timer silence = new Timer();
        // Lo que tarda la tarjeta de sonido en empezar a sonar: se suma para que se oiga el fotograma entero.
        private const int StartDelayMs = 50, ShortestMs = 45;

        public AudioScrubber()
        {
            silence.Tick += delegate { silence.Stop(); if (engine != null) engine.Command("set", "pause", "yes"); };
        }

        public void Load(string path)
        {
            if (path == media) return;
            media = path ?? "";
            try
            {
                if (engine == null)
                {
                    Dictionary<string, string> options = new Dictionary<string, string> { { "ao", "wasapi" }, { "pause", "yes" }, { "audio-buffer", "0.1" } };
                    engine = new MpvEngine(IntPtr.Zero, AppDomain.CurrentDomain.BaseDirectory, false, "auto", true, options);
                }
                if (media.Length > 0) engine.Command("loadfile", media, "replace"); else engine.Command("stop");
            }
            catch { Release(); }   // sin la ráfaga de audio Prisma sigue funcionando igual
        }

        // Suena desde seconds durante length segundos (lo que dura un fotograma).
        public void Play(double seconds, double length, int volume, bool muted)
        {
            if (engine == null || media.Length == 0) return;
            engine.Pump();   // vacía sus avisos; aquí no se usan
            silence.Stop();
            engine.Command("set", "volume", volume.ToString(CultureInfo.InvariantCulture));
            engine.Command("set", "mute", muted ? "yes" : "no");
            // Las órdenes se ejecutan en orden: primero el salto exacto y luego el sonido.
            engine.Command("seek", seconds.ToString("0.######", CultureInfo.InvariantCulture), "absolute+exact");
            engine.Command("set", "pause", "no");
            silence.Interval = Math.Max(ShortestMs, (int)Math.Round(length * 1000)) + StartDelayMs;
            silence.Start();
        }

        private void Release()
        {
            silence.Stop();
            if (engine != null) { engine.Dispose(); engine = null; }
            media = "";
        }

        public void Dispose() { Release(); silence.Dispose(); }
    }
}
