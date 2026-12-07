// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace Prisma
{
    // Vuelca el audio de un vídeo a un archivo, con el mismo motor (libmpv) y sin imagen, tan rápido
    // como se pueda decodificar. Para la forma de onda (PCM sin cabecera) y para la transcripción
    // (WAV de 16 kHz en mono, lo que pide whisper). Se llama desde un hilo aparte.
    internal static class AudioExtractor
    {
        // Devuelve "" si todo fue bien, o el motivo del fallo. progress recibe de 0 a 1.
        public static string Extract(string media, string output, int rate, int channels, bool waveHeader, Func<bool> cancelled, Action<double> progress)
        {
            Dictionary<string, string> options = new Dictionary<string, string>
            {
                { "ao", "pcm" }, { "ao-pcm-file", output }, { "ao-pcm-waveheader", waveHeader ? "yes" : "no" },
                { "audio-format", "s16" }, { "audio-samplerate", rate.ToString(CultureInfo.InvariantCulture) },
                { "audio-channels", channels == 1 ? "mono" : "stereo" }, { "untimed", "yes" },
                { "keep-open", "no" }, { "idle", "yes" }, { "volume", "100" }, { "replaygain", "no" }
            };
            using (MpvEngine engine = new MpvEngine(IntPtr.Zero, AppDomain.CurrentDomain.BaseDirectory, false, "auto", true, options))
            {
                bool loaded = false, ended = false;
                engine.Event += delegate(int id, string detail)
                {
                    if (id == 8) loaded = true;
                    if (id == 7) ended = true;
                };
                engine.Command("loadfile", media, "replace");
                engine.Set("pause", "no");
                DateTime started = DateTime.Now;
                while (!ended)
                {
                    if (cancelled()) return "cancelado";
                    Thread.Sleep(50);
                    engine.Pump();
                    if (!loaded && (DateTime.Now - started).TotalSeconds > 30) return "el archivo no se abre";
                    double duration = engine.Number("duration");
                    if (loaded && duration > 0 && progress != null) progress(Math.Min(1, engine.Number("time-pos") / duration));
                }
            }
            // Sin pista de audio, libmpv termina sin escribir nada.
            System.IO.FileInfo file = new System.IO.FileInfo(output);
            if (!file.Exists || file.Length <= (waveHeader ? 44 : 0)) return "el vídeo no tiene audio";
            return "";
        }
    }
}
