// SPDX-License-Identifier: GPL-3.0-or-later
import Foundation

// Envolvente del audio de un vídeo: el pico de cada canal (izquierdo y derecho) cada 10 ms, de 0 a 1.
// Dibuja la forma de onda y alimenta el picómetro. Lo mismo que AudioPeaks.cs en Windows.
public final class AudioPeaks {
    public static let perSecond = 100
    public private(set) var left: [Float] = []
    public private(set) var right: [Float] = []
    private let perBucket: Int
    private var bucketLeft: Float = 0, bucketRight: Float = 0, inBucket = 0

    /// rate: muestras por segundo de lo que se va a añadir.
    public init(rate: Int) { perBucket = max(1, rate / AudioPeaks.perSecond) }

    public init(left: [Float], right: [Float]) { self.left = left; self.right = right; perBucket = 1 }

    public var duration: Double { Double(left.count) / Double(AudioPeaks.perSecond) }

    /// Añade muestras intercaladas (L R L R... o una sola columna si es mono), de -1 a 1.
    public func append(_ samples: UnsafeBufferPointer<Float>, channels: Int) {
        guard channels > 0 else { return }
        var i = 0
        while i + channels <= samples.count {
            let a = abs(samples[i]), b = channels > 1 ? abs(samples[i + 1]) : a
            if a > bucketLeft { bucketLeft = a }
            if b > bucketRight { bucketRight = b }
            inBucket += 1
            if inBucket == perBucket { left.append(bucketLeft); right.append(bucketRight); bucketLeft = 0; bucketRight = 0; inBucket = 0 }
            i += channels
        }
    }

    /// Cierra el último trozo incompleto.
    public func finish() {
        if inBucket > 0 { left.append(bucketLeft); right.append(bucketRight); bucketLeft = 0; bucketRight = 0; inBucket = 0 }
    }

    /// Pico de un canal (0 izquierdo, 1 derecho) entre dos instantes, en segundos.
    public func peak(channel: Int, from: Double, to: Double) -> Float {
        let data = channel == 0 ? left : right
        guard !data.isEmpty else { return 0 }
        let a = max(0, Int((from * Double(AudioPeaks.perSecond)).rounded(.down)))
        let b = min(data.count - 1, Int((to * Double(AudioPeaks.perSecond)).rounded(.up)))
        guard a <= b else { return 0 }
        var top: Float = 0
        for i in a...b where data[i] > top { top = data[i] }
        return top
    }

    /// Nivel en decibelios de pico (dBFS): 0 es el máximo; el silencio, -96.
    public static func decibels(_ peak: Float) -> Double { peak <= 0.0000158 ? -96 : 20 * log10(Double(peak)) }
}
