// SPDX-License-Identifier: GPL-3.0-or-later
using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Prisma
{
    // Transcripción del vídeo (T): se hace en este equipo con whisper.cpp, se guarda junto a las
    // notas y se puede buscar y recorrer. La primera vez descarga el programa y el modelo, con permiso.
    internal sealed partial class PlayerForm
    {
        private readonly TranscriptPanel transcriptPanel = new TranscriptPanel();
        private readonly FlatButton transcriptButton = new FlatButton("Texto", "Transcripción del vídeo (T)", false);
        private bool transcriptShown, transcribing, cancelTranscription;
        private Transcript transcript;
        private string transcriptFile = "";

        private string TranscriberFolder { get { return Path.Combine(Path.GetDirectoryName(settingsPath), "transcripcion"); } }

        private void InitializeTranscript()
        {
            Controls.Add(transcriptPanel); transcriptPanel.Visible = false; header.Controls.Add(transcriptButton);
            transcriptButton.Icon = Symbol.Transcript;
            transcriptButton.Click += delegate { ToggleTranscript(); };
            tips.SetToolTip(transcriptButton, "Transcripción: buscar y saltar por lo que se dice (T)");
            transcriptPanel.SetScale(dpiScale);
            transcriptPanel.Timecode = delegate(double seconds) { return review != null ? review.Timecode(FrameAt(seconds)) : Clock(seconds); };
            transcriptPanel.Jump += delegate(double seconds)
            {
                if (engine == null) return;
                StopReverseShuttle(); engine.Command("seek", P(review != null ? FrameAt(seconds) / review.Fps : seconds), "absolute+exact"); stopped = false;
            };
            transcriptPanel.Transcribe += StartTranscription;
            transcriptPanel.Cancel += delegate { cancelTranscription = true; transcriptPanel.SetProgress("Cancelando…"); };
        }

        private void ToggleTranscript()
        {
            transcriptShown = !transcriptShown;
            if (transcriptShown) { notesShown = false; queueShown = false; }
            LayoutPlayer();
            if (transcriptShown && transcript != null) transcriptPanel.FocusSearch();
        }

        // Al abrir un vídeo: su transcripción guardada, si la hay.
        private void LoadTranscript()
        {
            transcript = null; transcriptFile = "";
            string media = engine.Get("path");
            if (media.Length > 0)
            {
                transcriptFile = Transcript.StoragePath(Path.GetDirectoryName(settingsPath), media);
                if (File.Exists(transcriptFile))
                {
                    try { transcript = Transcript.Load(transcriptFile); }
                    catch (Exception ex) { Notice("No se pudo leer la transcripción guardada: " + ex.Message, true); }
                }
            }
            if (!transcribing) transcriptPanel.SetTranscript(transcript, media.Length > 0);
        }

        private void StartTranscription()
        {
            if (engine == null || transcribing) return;
            string media = engine.Get("path"), target = transcriptFile, folder = TranscriberFolder;
            if (media.Length == 0 || !File.Exists(media)) { Notice("Abre un vídeo para transcribirlo.", false); return; }
            if (!Transcriber.IsInstalled(folder))
            {
                string body = "La transcripción se hace en este equipo: el vídeo y su audio no salen de él.\r\n\r\n" +
                    "Para ello Prisma necesita, una sola vez, el programa whisper.cpp y su modelo de voz «small» (unos 490 MB). " +
                    "Se descargan de sus webs oficiales (GitHub y Hugging Face) y se comprueban con su huella antes de usarlos. " +
                    "Quedan en la carpeta «datos\\transcripcion» de Prisma.\r\n\r\n" +
                    "Es la única vez que Prisma se conecta a internet, y solo si aceptas.";
                if (Dialogs.Show(this, dpiScale, "Transcribir en este equipo", body, "Descargar y transcribir", null, "Cancelar", null) != Choice.Accept) return;
            }
            transcribing = true; cancelTranscription = false;
            transcriptPanel.SetBusy(true, "Preparando…");
            string wav = Path.Combine(Path.GetTempPath(), "prisma-voz-" + Guid.NewGuid().ToString("N") + ".wav");
            Func<bool> cancelled = () => cancelTranscription || closing;
            Action<string> show = text => BeginInvokeSafe(() => transcriptPanel.SetProgress(text));
            Task.Factory.StartNew(() =>
            {
                string error = Transcriber.Install(folder, cancelled, (step, p) => show(step + "… " + (int)(p * 100) + " %"));
                if (error.Length > 0) return new Tuple<Transcript, string>(null, error);
                try
                {
                    error = AudioExtractor.Extract(media, wav, 16000, 1, true, cancelled, p => show("Preparando el audio… " + (int)(p * 100) + " %"));
                    if (error.Length > 0) return new Tuple<Transcript, string>(null, error);
                    Transcript result = Transcriber.Run(folder, wav, cancelled, p => show("Transcribiendo… " + (int)(p * 100) + " % · puede tardar varios minutos"), out error);
                    if (result != null && target.Length > 0) result.Save(target);
                    return new Tuple<Transcript, string>(result, error);
                }
                finally { try { File.Delete(wav); } catch { } }
            }, TaskCreationOptions.LongRunning).ContinueWith(t =>
            {
                transcribing = false;
                if (closing) return;
                Transcript result = t.IsFaulted ? null : t.Result.Item1;
                string error = t.IsFaulted ? t.Exception.GetBaseException().Message : t.Result.Item2;
                transcriptPanel.SetBusy(false, "");
                bool same = engine != null && engine.Get("path") == media;
                if (result != null && same) transcript = result;
                transcriptPanel.SetTranscript(transcript, engine != null && engine.Get("path").Length > 0);
                if (result != null) Notice("Transcripción lista: " + result.Segments.Count + " frases", false);
                else if (error != "cancelado") Notice("No se pudo transcribir: " + error, true);
                else Notice("Transcripción cancelada", false);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        private void TickTranscript()
        {
            if (transcriptShown && transcript != null && engine != null) transcriptPanel.Follow(engine.Number("time-pos"));
        }
    }
}
