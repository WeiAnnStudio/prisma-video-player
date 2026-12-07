// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AVFoundation
import PrismaCore

// Lee el audio de un vídeo (en segundo plano, al abrirlo) y saca su envolvente para la forma de
// onda y el picómetro. Lo decodifica AVFoundation, también en los vídeos AV1 que ve el motor mpv.
enum AudioAnalyzer {
    static let rate = 12000   // Hz: de sobra para la envolvente

    /// nil si el vídeo no tiene audio. progress recibe de 0 a 1 (desde otro hilo).
    static func peaks(for url: URL, progress: @escaping (Double) -> Void) async throws -> AudioPeaks? {
        let asset = AVURLAsset(url: url)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else { return nil }
        let duration = try await asset.load(.duration).seconds
        let formats = try await track.load(.formatDescriptions)
        let sourceChannels = formats.first.flatMap { CMAudioFormatDescriptionGetStreamBasicDescription($0)?.pointee.mChannelsPerFrame } ?? 2
        let channels = sourceChannels >= 2 ? 2 : 1
        let reader = try AVAssetReader(asset: asset)
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: [
            AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true,
            AVLinearPCMIsNonInterleaved: false, AVLinearPCMIsBigEndianKey: false,
            AVSampleRateKey: rate, AVNumberOfChannelsKey: channels])
        output.alwaysCopiesSampleData = false
        guard reader.canAdd(output) else { throw PrismaError("No se puede leer el audio de este vídeo.") }
        reader.add(output)
        guard reader.startReading() else { throw reader.error ?? PrismaError("No se puede leer el audio de este vídeo.") }
        let peaks = AudioPeaks(rate: rate)
        var samples: [Float] = []
        while let buffer = output.copyNextSampleBuffer() {
            if Task.isCancelled { reader.cancelReading(); throw CancellationError() }
            guard let block = CMSampleBufferGetDataBuffer(buffer) else { continue }
            let bytes = CMBlockBufferGetDataLength(block)
            let count = bytes / MemoryLayout<Float>.size
            if samples.count < count { samples = [Float](repeating: 0, count: count) }
            let copied = samples.withUnsafeMutableBytes { CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: count * MemoryLayout<Float>.size, destination: $0.baseAddress!) }
            guard copied == kCMBlockBufferNoErr else { continue }
            samples.withUnsafeBufferPointer { peaks.append(UnsafeBufferPointer(rebasing: $0[0..<count]), channels: channels) }
            if duration > 0 { progress(min(1, CMSampleBufferGetPresentationTimeStamp(buffer).seconds / duration)) }
        }
        if reader.status == .failed { throw reader.error ?? PrismaError("No se pudo leer el audio.") }
        peaks.finish()
        return peaks
    }
}
#endif
