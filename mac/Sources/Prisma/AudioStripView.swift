// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit
import PrismaCore

// Franja de audio bajo el vídeo: la forma de onda (canal izquierdo arriba, derecho abajo, con las
// notas, el In/Out y el cabezal) y el picómetro (nivel de pico de cada canal en dBFS). Cada una se
// muestra u oculta por separado. Clic o arrastrar sobre la onda mueve el cabezal. Como en Windows.
final class AudioStripView: NSView {
    static let wave = Theme.rgb(70, 112, 100), loop = Theme.rgb(128, 224, 193, 0.24)
    static let meterMid = Theme.marker, meterHigh = Theme.rgb(255, 120, 104)
    private static let floor = -60.0, mid = -18.0, hot = -6.0

    var showWave = true { didSet { needsDisplay = true } }
    var showMeter = true { didSet { needsDisplay = true } }
    var peaks: AudioPeaks? { didSet { waveCache = nil; needsDisplay = true } }
    var status = "" { didSet { needsDisplay = true } }
    var duration: Double = 0 { didSet { if oldValue != duration { waveCache = nil; needsDisplay = true } } }
    var inPoint: Double? { didSet { needsDisplay = true } }
    var outPoint: Double? { didSet { needsDisplay = true } }
    var markers: [Double] = [] { didSet { needsDisplay = true } }   // fracciones de la duración
    var clock: (() -> Double)?                                      // segundos del cabezal
    var playing: (() -> Bool)?
    var onSeek: ((Double, Bool) -> Void)?                           // fracción, final (al soltar)
    private(set) var dragging = false

    private var timer: Timer?
    private var waveCache: (size: NSSize, normal: NSImage, played: NSImage)?
    private var position = 0.0
    private var levelLeft = -96.0, levelRight = -96.0, holdLeft = -96.0, holdRight = -96.0

    override var isFlipped: Bool { true }
    override var acceptsFirstResponder: Bool { false }

    override func viewDidMoveToWindow() {
        super.viewDidMoveToWindow()
        timer?.invalidate(); timer = nil
        guard window != nil else { return }
        timer = Timer.scheduledTimer(withTimeInterval: 1.0 / 30, repeats: true) { [weak self] _ in self?.advance() }
    }

    func resetMeter() { levelLeft = -96; levelRight = -96; holdLeft = -96; holdRight = -96; needsDisplay = true }

    // 30 veces por segundo: el cabezal y el nivel del picómetro, con caída suave como en un medidor real.
    private func advance() {
        guard !isHidden else { return }
        let now = clock?() ?? 0
        let isPlaying = playing?() ?? false
        var left = -96.0, right = -96.0
        if isPlaying, let peaks {
            left = AudioPeaks.decibels(peaks.peak(channel: 0, from: now - 0.06, to: now))
            right = AudioPeaks.decibels(peaks.peak(channel: 1, from: now - 0.06, to: now))
        }
        levelLeft = max(left, levelLeft - 1.6); levelRight = max(right, levelRight - 1.6)
        holdLeft = max(levelLeft, holdLeft - 0.45); holdRight = max(levelRight, holdRight - 0.45)
        if abs(now - position) > 0.0005 || isPlaying || levelLeft > -96 || levelRight > -96 { position = now; needsDisplay = true }
    }

    private var meterWidth: CGFloat { showWave ? 200 : bounds.width - 32 }
    private var waveRect: NSRect {
        let right = showMeter ? bounds.width - meterWidth - 28 : bounds.width - 16
        return NSRect(x: 16, y: 6, width: max(1, right - 16), height: bounds.height - 12)
    }
    private var meterRect: NSRect { NSRect(x: bounds.width - meterWidth - 16, y: 6, width: meterWidth, height: bounds.height - 12) }

    override func draw(_ dirtyRect: NSRect) {
        Theme.panel.setFill(); bounds.fill()
        if showWave { drawWave(waveRect) }
        if showMeter { drawMeter(meterRect) }
    }

    private func box(_ r: NSRect) {
        let path = NSBezierPath(roundedRect: r.insetBy(dx: 0.5, dy: 0.5), xRadius: 6, yRadius: 6)
        Theme.background.setFill(); path.fill()
        Theme.border.setStroke(); path.lineWidth = 1; path.stroke()
    }

    private func drawWave(_ r: NSRect) {
        box(r)
        guard let peaks, duration > 0 else {
            let text = status.isEmpty ? "Forma de onda" : status
            let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 11), .foregroundColor: Theme.muted]
            let size = (text as NSString).size(withAttributes: attributes)
            (text as NSString).draw(at: NSPoint(x: r.midX - size.width / 2, y: r.midY - size.height / 2), withAttributes: attributes)
            return
        }
        let inner = r.insetBy(dx: 1, dy: 2)
        let cache = images(for: inner.size, peaks)
        let x = inner.minX + CGFloat(min(1, max(0, position / duration))) * inner.width
        cache.normal.draw(in: inner)
        NSGraphicsContext.saveGraphicsState()
        NSBezierPath.clip(NSRect(x: inner.minX, y: inner.minY, width: max(0, x - inner.minX), height: inner.height))
        cache.played.draw(in: inner)
        NSGraphicsContext.restoreGraphicsState()
        if inPoint != nil || outPoint != nil {
            let a = inner.minX + CGFloat(max(0, inPoint ?? 0) / duration) * inner.width
            let b = inner.minX + CGFloat((outPoint ?? duration) / duration) * inner.width
            AudioStripView.loop.setFill(); NSRect(x: a, y: inner.minY, width: max(1, b - a), height: inner.height).fill()
            Theme.accent.setFill()
            if inPoint != nil { NSRect(x: a - 0.75, y: inner.minY, width: 1.5, height: inner.height).fill() }
            if outPoint != nil { NSRect(x: b - 0.75, y: inner.minY, width: 1.5, height: inner.height).fill() }
        }
        Theme.marker.setFill()
        for m in markers { NSRect(x: inner.minX + CGFloat(m) * inner.width - 0.75, y: inner.minY, width: 1.5, height: inner.height).fill() }
        Theme.ink.setFill(); NSRect(x: x - 0.75, y: r.minY, width: 1.5, height: r.height).fill()
    }

    // La onda se dibuja una vez por tamaño: dos copias, la ya reproducida (color de acento) y la que falta.
    private func images(for size: NSSize, _ peaks: AudioPeaks) -> (size: NSSize, normal: NSImage, played: NSImage) {
        if let cache = waveCache, cache.size == size { return cache }
        let made = (size: size, normal: waveImage(size, peaks, AudioStripView.wave), played: waveImage(size, peaks, Theme.accent))
        waveCache = made
        return made
    }

    private func waveImage(_ size: NSSize, _ peaks: AudioPeaks, _ color: NSColor) -> NSImage {
        NSImage(size: size, flipped: true) { [duration] rect in
            color.setFill()
            let lane = rect.height / 2
            let columns = max(1, Int(rect.width))
            let perColumn = duration / Double(columns)
            for x in 0..<columns {
                let from = Double(x) * perColumn
                let l = CGFloat(peaks.peak(channel: 0, from: from, to: from + perColumn)) * (lane / 2 - 1)
                let r = CGFloat(peaks.peak(channel: 1, from: from, to: from + perColumn)) * (lane / 2 - 1)
                NSRect(x: CGFloat(x), y: lane / 2 - l, width: 1, height: max(0.5, l * 2)).fill()
                NSRect(x: CGFloat(x), y: lane + lane / 2 - r, width: 1, height: max(0.5, r * 2)).fill()
            }
            return true
        }
    }

    private func drawMeter(_ r: NSRect) {
        box(r)
        let pad: CGFloat = 8, label: CGFloat = 16
        let bars = NSRect(x: r.minX + label + pad, y: r.minY + pad, width: r.width - label - 2 * pad, height: (r.height - 2 * pad) * 0.62)
        let barHeight = max(2, (bars.height - 4) / 2)
        drawBar("I", NSRect(x: bars.minX, y: bars.minY, width: bars.width, height: barHeight), levelLeft, holdLeft, r.minX + pad)
        drawBar("D", NSRect(x: bars.minX, y: bars.maxY - barHeight, width: bars.width, height: barHeight), levelRight, holdRight, r.minX + pad)
        let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 8.5), .foregroundColor: Theme.muted]
        for db in [-48, -36, -24, -18, -12, -6, 0] {
            let text = "\(db)" as NSString
            let x = bars.minX + CGFloat(AudioStripView.fraction(Double(db))) * bars.width
            text.draw(at: NSPoint(x: x - text.size(withAttributes: attributes).width / 2, y: bars.maxY + 2), withAttributes: attributes)
        }
    }

    private func drawBar(_ name: String, _ bar: NSRect, _ level: Double, _ hold: Double, _ labelX: CGFloat) {
        let attributes: [NSAttributedString.Key: Any] = [.font: NSFont.systemFont(ofSize: 9), .foregroundColor: Theme.muted]
        (name as NSString).draw(at: NSPoint(x: labelX, y: bar.midY - 6), withAttributes: attributes)
        Theme.card.setFill(); bar.fill()
        let w = CGFloat(AudioStripView.fraction(level)) * bar.width
        let mid = CGFloat(AudioStripView.fraction(AudioStripView.mid)) * bar.width, hot = CGFloat(AudioStripView.fraction(AudioStripView.hot)) * bar.width
        Theme.accent.setFill(); NSRect(x: bar.minX, y: bar.minY, width: min(w, mid), height: bar.height).fill()
        if w > mid { AudioStripView.meterMid.setFill(); NSRect(x: bar.minX + mid, y: bar.minY, width: min(w, hot) - mid, height: bar.height).fill() }
        if w > hot { AudioStripView.meterHigh.setFill(); NSRect(x: bar.minX + hot, y: bar.minY, width: w - hot, height: bar.height).fill() }
        if hold > AudioStripView.floor {
            (hold > AudioStripView.hot ? AudioStripView.meterHigh : Theme.ink).setFill()
            NSRect(x: bar.minX + CGFloat(AudioStripView.fraction(hold)) * bar.width - 1, y: bar.minY, width: 2, height: bar.height).fill()
        }
    }

    private static func fraction(_ db: Double) -> Double { max(0, min(1, (db - AudioStripView.floor) / -AudioStripView.floor)) }

    private func fraction(at event: NSEvent) -> Double {
        let p = convert(event.locationInWindow, from: nil), r = waveRect
        return Double(min(1, max(0, (p.x - r.minX) / max(1, r.width))))
    }

    override func mouseDown(with event: NSEvent) {
        guard showWave, peaks != nil, waveRect.contains(convert(event.locationInWindow, from: nil)) else { return }
        dragging = true; onSeek?(fraction(at: event), false)
    }
    override func mouseDragged(with event: NSEvent) { if dragging { onSeek?(fraction(at: event), false) } }
    override func mouseUp(with event: NSEvent) { if dragging { dragging = false; onSeek?(fraction(at: event), true) } }
}
#endif
