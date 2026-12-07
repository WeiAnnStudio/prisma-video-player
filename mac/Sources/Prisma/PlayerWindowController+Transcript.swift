// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit
import AVFoundation
import PrismaCore

// Transcripción del vídeo (T): se hace en este Mac con el reconocimiento de voz de Apple, se guarda
// junto a las notas y se puede buscar y recorrer (⌘F busca).
extension PlayerWindowController {
    func setUpTranscript() {
        transcriptPanel.isHidden = true
        transcriptPanel.timecode = { [weak self] seconds in
            guard let self, let review = self.review else { return String(format: "%.1f s", seconds) }
            return review.timecode(review.clampFrame(Int64((seconds * review.fps).rounded(.down))))
        }
        transcriptPanel.onJump = { [weak self] seconds in
            guard let self else { return }
            self.stopReverseShuttle()
            if let review = self.review { self.seek(frame: review.clampFrame(Int64((seconds * review.fps).rounded(.down)))) }
            else { self.engine.seek(to: CMTime(seconds: seconds, preferredTimescale: 600), exact: true, completion: nil) }
        }
        transcriptPanel.onTranscribe = { [weak self] in self?.startTranscription() }
        transcriptPanel.onCancel = { [weak self] in self?.transcribeTask?.cancel(); self?.transcriptPanel.setProgress("Cancelando…") }
    }

    func toggleTranscript() {
        transcriptShown.toggle()
        if transcriptShown && notesShown { notesPanel.commitEdit(); notesShown = false; notesButton.active = false; UserDefaults.standard.set(false, forKey: "mostrarNotas") }
        transcriptButton.active = transcriptShown
        layoutPlayer()
        if transcriptShown && transcript != nil { transcriptPanel.focusSearch() } else { window?.makeFirstResponder(root) }
    }

    func searchTranscript() {
        if !transcriptShown { toggleTranscript() }
        transcriptPanel.focusSearch()
    }

    /// Al abrir un vídeo: su transcripción guardada, si la hay.
    func loadTranscript(_ url: URL) {
        transcript = nil
        let file = Transcript.storageURL(for: url.path)
        if FileManager.default.fileExists(atPath: file.path) {
            do { transcript = try Transcript.load(file) } catch { notice("No se pudo leer la transcripción guardada: " + error.localizedDescription, error: true) }
        }
        if transcribeTask == nil { transcriptPanel.setTranscript(transcript, available: true) }
    }

    func followTranscript(_ seconds: Double) {
        if transcriptShown, transcript != nil, seconds.isFinite { transcriptPanel.follow(seconds) }
    }

    func startTranscription() {
        guard transcribeTask == nil, let url = engine.url else { return }
        transcriptPanel.setBusy(true, "Preparando…")
        let panel = transcriptPanel
        transcribeTask = Task { @MainActor [weak self] in
            var result: Transcript?
            var failure = ""
            do {
                // transcribe no está atado al hilo principal: lee y reconoce fuera de él.
                let made = try await SpeechTranscriber.transcribe(url) { fraction in
                    DispatchQueue.main.async { panel.setProgress("Transcribiendo… \(Int(fraction * 100)) % · puede tardar varios minutos") }
                }
                try made.save(Transcript.storageURL(for: url.path))
                result = made
            } catch is CancellationError {
                failure = "cancelado"
            } catch {
                failure = error.localizedDescription
            }
            guard let self else { return }
            self.transcribeTask = nil
            panel.setBusy(false, "")
            let same = self.engine.url == url
            if same, let result { self.transcript = result }
            panel.setTranscript(self.transcript, available: self.engine.url != nil)
            if let result { self.notice("Transcripción lista: \(result.segments.count) frases") }
            else if failure == "cancelado" { self.notice("Transcripción cancelada") }
            else { self.notice("No se pudo transcribir: " + failure, error: true); Dialogs.message("No se pudo transcribir", failure) }
        }
    }
}
#endif
