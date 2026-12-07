// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit
import PrismaCore

// Audio de la revisión: la franja con la forma de onda (W) y el picómetro (P), el análisis del audio
// que los alimenta (en segundo plano, al abrir cada vídeo) y el sonido al avanzar fotograma a fotograma.
extension PlayerWindowController {
    var showWave: Bool { UserDefaults.standard.object(forKey: "mostrarOnda") as? Bool ?? true }
    var showMeter: Bool { UserDefaults.standard.object(forKey: "mostrarPicometro") as? Bool ?? true }
    var scrubAudioOn: Bool { UserDefaults.standard.object(forKey: "audioFotograma") as? Bool ?? true }
    var audioStripShown: Bool { showWave || showMeter }

    func setUpAudio() {
        audioStrip.showWave = showWave
        audioStrip.showMeter = showMeter
        audioStrip.clock = { [weak self] in self?.engine.seconds ?? 0 }
        audioStrip.playing = { [weak self] in (self?.engine.rate ?? 0) > 0 }
        audioStrip.onSeek = { [weak self] fraction, final in self?.seek(fraction: fraction, exact: final) }
        audioStrip.toolTip = "Forma de onda (W) y picómetro (P) · Clic o arrastrar: mover el cabezal"
    }

    func toggleWave() {
        UserDefaults.standard.set(!showWave, forKey: "mostrarOnda")
        notice(showWave ? "Forma de onda visible" : "Forma de onda oculta")
        audioLayoutChanged()
    }

    func toggleMeter() {
        UserDefaults.standard.set(!showMeter, forKey: "mostrarPicometro")
        notice(showMeter ? "Picómetro visible" : "Picómetro oculto")
        audioLayoutChanged()
    }

    func toggleScrubAudio() {
        UserDefaults.standard.set(!scrubAudioOn, forKey: "audioFotograma")
        notice(scrubAudioOn ? "Se oye el audio al avanzar fotograma a fotograma" : "Fotograma a fotograma en silencio")
    }

    private func audioLayoutChanged() {
        audioStrip.showWave = showWave
        audioStrip.showMeter = showMeter
        layoutPlayer()
        if audioStripShown, let url = engine.url { analyzeAudio(url) }
    }

    /// Al abrir un vídeo: el audio de la ráfaga, el análisis para la onda y el picómetro, y su transcripción.
    func mediaLoaded(_ url: URL) {
        scrubber.load(url)
        audioStrip.resetMeter()
        audioStrip.inPoint = nil; audioStrip.outPoint = nil
        if url != analyzedURL { audioStrip.peaks = nil; analyzedURL = nil }
        if audioStripShown { analyzeAudio(url) }
        loadTranscript(url)
    }

    func analyzeAudio(_ url: URL) {
        guard url != analyzedURL else { return }
        analyzedURL = url
        analysisTask?.cancel()
        audioStrip.peaks = nil
        audioStrip.status = "Analizando el audio…"
        let strip = audioStrip
        analysisTask = Task { @MainActor [weak self] in
            do {
                // peaks no está atado al hilo principal: lee el audio fuera de él.
                let peaks = try await AudioAnalyzer.peaks(for: url) { fraction in
                    DispatchQueue.main.async { if strip.peaks == nil { strip.status = "Analizando el audio… \(Int(fraction * 100)) %" } }
                }
                guard let self, self.analyzedURL == url, !Task.isCancelled else { return }
                strip.peaks = peaks
                strip.status = peaks == nil ? "Este vídeo no tiene audio" : ""
            } catch is CancellationError {
            } catch {
                guard let self, self.analyzedURL == url else { return }
                self.analyzedURL = nil
                strip.status = "No se pudo analizar el audio: " + error.localizedDescription
            }
        }
    }

    /// Tras un paso de fotograma: suena el audio de ese fotograma, con el volumen del reproductor.
    func scrubAudio(_ direction: Int) {
        guard scrubAudioOn, let review else { return }
        let target = max(0, currentFrame + Int64(direction))
        scrubber.play(at: Double(target) / review.fps, length: 1 / review.fps, volume: engine.volume, muted: engine.isMuted)
    }
}
#endif
