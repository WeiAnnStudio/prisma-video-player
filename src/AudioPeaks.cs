// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.Collections.Generic;
using System.IO;

namespace Prisma
{
    // Envolvente del audio de un vídeo: el pico de cada canal (izquierdo y derecho) cada 10 ms,
    // de 0 a 1. Dibuja la forma de onda y alimenta el picómetro. Lo mismo que PrismaCore en el Mac.
    public sealed class AudioPeaks
    {
        public const int PerSecond = 100;
        public readonly float[] Left, Right;

        public AudioPeaks(float[] left, float[] right) { Left = left; Right = right; }

        public double Duration { get { return Left.Length / (double)PerSecond; } }

        // Pico de un canal (0 izquierdo, 1 derecho) entre dos instantes, en segundos.
        public float Peak(int channel, double from, double to)
        {
            float[] data = channel == 0 ? Left : Right;
            int a = Math.Max(0, (int)Math.Floor(from * PerSecond)), b = Math.Min(data.Length - 1, (int)Math.Ceiling(to * PerSecond));
            float peak = 0;
            for (int i = a; i <= b; i++) if (data[i] > peak) peak = data[i];
            return peak;
        }

        // Lee PCM de 16 bits con signo, intercalado (L R L R...), sin cabecera.
        public static AudioPeaks FromPcm16(Stream input, int rate, int channels)
        {
            int perBucket = Math.Max(1, rate / PerSecond), frameBytes = 2 * channels;
            List<float> left = new List<float>(), right = new List<float>();
            byte[] buffer = new byte[frameBytes * perBucket * 64];
            int filled = 0, inBucket = 0, read;
            float l = 0, r = 0;
            while ((read = input.Read(buffer, filled, buffer.Length - filled)) > 0)
            {
                filled += read;
                int usable = filled - filled % frameBytes;
                for (int at = 0; at < usable; at += frameBytes)
                {
                    float a = Math.Abs(BitConverter.ToInt16(buffer, at) / 32768f);
                    float b = channels > 1 ? Math.Abs(BitConverter.ToInt16(buffer, at + 2) / 32768f) : a;
                    if (a > l) l = a;
                    if (b > r) r = b;
                    if (++inBucket == perBucket) { left.Add(l); right.Add(r); l = r = 0; inBucket = 0; }
                }
                Buffer.BlockCopy(buffer, usable, buffer, 0, filled - usable);
                filled -= usable;
            }
            if (inBucket > 0) { left.Add(l); right.Add(r); }
            return new AudioPeaks(left.ToArray(), right.ToArray());
        }

        // Nivel en decibelios de pico (dBFS): 0 es el máximo; el silencio, -96.
        public static double Decibels(float peak) { return peak <= 0.0000158f ? -96 : 20 * Math.Log10(peak); }
    }
}
