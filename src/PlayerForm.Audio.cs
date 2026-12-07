// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Prisma
{
    // Audio de la revisión: la franja con la forma de onda y el picómetro, el análisis del audio
    // que los alimenta (en segundo plano, al abrir cada vídeo) y el sonido al avanzar fotograma a fotograma.
    internal sealed partial class PlayerForm
    {
        private readonly AudioStrip audioStrip = new AudioStrip();
        private readonly AudioScrubber scrubber = new AudioScrubber();
        private ToolStripMenuItem waveItem, meterItem, scrubItem;
        private int analysisToken;
        private string analysedPath = "";
        private const int AnalysisRate = 12000;   // Hz: de sobra para la envolvente, y el archivo temporal es pequeño

        private void InitializeAudio()
        {
            Controls.Add(audioStrip);
            audioStrip.Dpi = dpiScale;
            audioStrip.ShowWave = settings.ShowWaveform; audioStrip.ShowMeter = settings.ShowMeter;
            audioStrip.Clock = delegate { return engine == null ? 0 : engine.Number("time-pos"); };
            audioStrip.Playing = delegate { return engine != null && !engine.Flag("pause") && !engine.Flag("idle-active"); };
            audioStrip.Seek += delegate(double fraction, bool final)
            {
                if (engine == null || duration <= 0) return;
                if (final) SeekToFraction(fraction); else ScrubTo(fraction);
            };
            tips.SetToolTip(audioStrip, "Forma de onda (W) y picómetro (P) · Clic o arrastrar: mover el cabezal");
        }

        private void SeekToFraction(double fraction)
        {
            engine.Command("seek", P(review != null ? FrameAt(fraction * duration) / review.Fps : fraction * duration), "absolute+exact"); stopped = false;
        }

        private void AddAudioMenu(ToolStripMenuItem view)
        {
            waveItem = Item("Forma de onda    W", ToggleWave); waveItem.Checked = settings.ShowWaveform;
            meterItem = Item("Picómetro    P", ToggleMeter); meterItem.Checked = settings.ShowMeter;
            scrubItem = Item("Oír el audio al avanzar fotograma a fotograma", ToggleScrub); scrubItem.Checked = settings.ScrubAudio;
            view.DropDownItems.Add(waveItem); view.DropDownItems.Add(meterItem); view.DropDownItems.Add(scrubItem);
        }

        private bool AudioStripShown { get { return settings.ShowWaveform || settings.ShowMeter; } }

        private void ToggleWave()
        {
            settings.ShowWaveform = !settings.ShowWaveform; waveItem.Checked = settings.ShowWaveform;
            Notice(settings.ShowWaveform ? "Forma de onda visible" : "Forma de onda oculta", false);
            AudioLayoutChanged();
        }

        private void ToggleMeter()
        {
            settings.ShowMeter = !settings.ShowMeter; meterItem.Checked = settings.ShowMeter;
            Notice(settings.ShowMeter ? "Picómetro visible" : "Picómetro oculto", false);
            AudioLayoutChanged();
        }

        private void ToggleScrub()
        {
            settings.ScrubAudio = !settings.ScrubAudio; scrubItem.Checked = settings.ScrubAudio;
            Notice(settings.ScrubAudio ? "Se oye el audio al avanzar fotograma a fotograma" : "Fotograma a fotograma en silencio", false);
        }

        private void AudioLayoutChanged()
        {
            audioStrip.ShowWave = settings.ShowWaveform; audioStrip.ShowMeter = settings.ShowMeter;
            LayoutPlayer(); audioStrip.Invalidate();
            if (AudioStripShown) StartAnalysis();
        }

        // Al abrir un vídeo: el audio de la ráfaga y el análisis para la onda y el picómetro.
        private void AudioFileLoaded()
        {
            string path = engine.Get("path");
            scrubber.Load(path);
            audioStrip.InPoint = audioStrip.OutPoint = -1;
            audioStrip.ResetMeter();
            if (path != analysedPath) { audioStrip.Peaks = null; analysedPath = ""; }
            StartAnalysis();
        }

        private void StartAnalysis()
        {
            if (engine == null || !AudioStripShown) return;
            string path = engine.Get("path");
            if (path.Length == 0 || path == analysedPath || !File.Exists(path)) return;
            analysedPath = path;
            int token = ++analysisToken;
            audioStrip.Peaks = null; audioStrip.Status = "Analizando el audio…"; audioStrip.Invalidate();
            string temp = Path.Combine(Path.GetTempPath(), "prisma-onda-" + Guid.NewGuid().ToString("N") + ".pcm");
            Task.Factory.StartNew(() =>
            {
                try
                {
                    string error = AudioExtractor.Extract(path, temp, AnalysisRate, 2, false, () => token != analysisToken || closing,
                        p => BeginInvokeSafe(() => { if (token == analysisToken) { audioStrip.Status = "Analizando el audio… " + (int)(p * 100) + " %"; audioStrip.Invalidate(); } }));
                    if (error.Length > 0) return new Tuple<AudioPeaks, string>(null, error);
                    using (FileStream input = File.OpenRead(temp)) return new Tuple<AudioPeaks, string>(AudioPeaks.FromPcm16(input, AnalysisRate, 2), "");
                }
                catch (Exception ex) { return new Tuple<AudioPeaks, string>(null, ex.Message); }
                finally { try { File.Delete(temp); } catch { } }
            }, TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                if (token != analysisToken || closing) return;
                audioStrip.Peaks = t.Result.Item1;
                audioStrip.Status = t.Result.Item1 != null ? "" : t.Result.Item2 == "el vídeo no tiene audio" ? "Este vídeo no tiene audio" : "No se pudo analizar el audio: " + t.Result.Item2;
                if (t.Result.Item1 == null) analysedPath = t.Result.Item2 == "el vídeo no tiene audio" ? path : "";
                audioStrip.Invalidate();
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void BeginInvokeSafe(Action action)
        {
            try { if (IsHandleCreated && !closing) BeginInvoke(action); } catch (InvalidOperationException) { }
        }

        // Tras un paso de fotograma: suena el audio de ese fotograma, con el volumen del reproductor.
        private void ScrubAudio(int direction)
        {
            if (!settings.ScrubAudio || engine == null) return;
            double fps = review != null ? review.Fps : engine.Number("container-fps");
            if (fps <= 0) return;
            long frame = review != null ? CurrentFrame() : (long)Math.Round(engine.Number("time-pos") * fps);
            long target = Math.Max(0, frame + direction);
            scrubber.Play(target / fps, 1 / fps, (int)engine.Number("volume"), engine.Flag("mute"));
        }

        private void UpdateAudioStrip()
        {
            audioStrip.Duration = duration;
            audioStrip.Markers = seek.Markers;
        }
    }
}
