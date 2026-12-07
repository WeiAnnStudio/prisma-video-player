// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AVFoundation

// El sonido al avanzar fotograma a fotograma: un segundo reproductor de Apple, solo de audio, con
// el mismo vídeo. Salta al fotograma nuevo, suena lo que dura ese fotograma y se calla. El motor de
// la imagen no se toca, así que el fotograma sigue siendo exacto. Sirve también con el motor AV1:
// el audio de esos vídeos sí lo reproduce el Mac.
final class AudioScrubber {
    private let player = AVPlayer()
    private var silence: DispatchWorkItem?
    private(set) var url: URL?
    // Lo que tarda el Mac en empezar a sonar: se suma para que se oiga el fotograma entero.
    private static let startDelay = 0.05, shortest = 0.045

    init() {
        player.actionAtItemEnd = .pause
        player.automaticallyWaitsToMinimizeStalling = false
    }

    func load(_ newURL: URL?) {
        guard newURL != url else { return }
        url = newURL
        silence?.cancel()
        player.pause()
        player.replaceCurrentItem(with: newURL.map { AVPlayerItem(asset: AVURLAsset(url: $0)) })
    }

    /// Suena desde seconds durante length segundos (lo que dura un fotograma).
    func play(at seconds: Double, length: Double, volume: Double, muted: Bool) {
        guard let item = player.currentItem, item.status == .readyToPlay else { return }
        // Solo audio: la imagen de este segundo reproductor no se usa.
        for track in item.tracks where track.assetTrack?.mediaType == .video { track.isEnabled = false }
        silence?.cancel()
        player.pause()
        player.volume = Float(volume)
        player.isMuted = muted
        let target = CMTime(seconds: max(0, seconds), preferredTimescale: 600)
        player.seek(to: target, toleranceBefore: .zero, toleranceAfter: .zero) { [weak self] finished in
            guard finished else { return }
            DispatchQueue.main.async {
                guard let self else { return }
                self.player.play()
                let work = DispatchWorkItem { [weak self] in self?.player.pause() }
                self.silence = work
                DispatchQueue.main.asyncAfter(deadline: .now() + max(AudioScrubber.shortest, length) + AudioScrubber.startDelay, execute: work)
            }
        }
    }
}
#endif
