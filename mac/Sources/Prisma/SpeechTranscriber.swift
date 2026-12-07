// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AVFoundation
import PrismaCore
import Speech

// Transcripción con el reconocimiento de voz de Apple, siempre dentro del Mac: si el Mac no puede
// hacerlo sin conexión, Prisma lo explica y no envía el audio a ningún sitio. El audio se lee por
// trozos de hasta 50 s, cortados en el momento más silencioso del final de cada trozo para no
// partir palabras, y cada trozo se reconoce por separado con su desfase de tiempo.
enum SpeechTranscriber {
    static let rate = 16000.0
    private static let chunk = 50.0, searchWindow = 8.0, quietWindow = 0.2
    static let engineName = "Reconocimiento de voz de Apple (en este Mac)"

    static func transcribe(_ url: URL, progress: @escaping (Double) -> Void) async throws -> Transcript {
        guard await authorize() == .authorized else {
            throw PrismaError("Prisma no tiene permiso para reconocer voz. Actívalo en Ajustes del Sistema > Privacidad y seguridad > Reconocimiento de voz, y vuelve a transcribir.")
        }
        let recognizer = try makeRecognizer()
        let asset = AVURLAsset(url: url)
        guard let track = try await asset.loadTracks(withMediaType: .audio).first else { throw PrismaError("Este vídeo no tiene audio.") }
        let duration = try await asset.load(.duration).seconds
        let reader = try AVAssetReader(asset: asset)
        let output = AVAssetReaderTrackOutput(track: track, outputSettings: [
            AVFormatIDKey: kAudioFormatLinearPCM, AVLinearPCMBitDepthKey: 32, AVLinearPCMIsFloatKey: true,
            AVLinearPCMIsNonInterleaved: false, AVLinearPCMIsBigEndianKey: false,
            AVSampleRateKey: rate, AVNumberOfChannelsKey: 1])
        guard reader.canAdd(output) else { throw PrismaError("No se puede leer el audio de este vídeo.") }
        reader.add(output)
        guard reader.startReading() else { throw reader.error ?? PrismaError("No se puede leer el audio de este vídeo.") }

        var pending: [Float] = []
        var offset = 0.0                  // segundo del vídeo donde empieza pending
        var segments: [TranscriptSegment] = []
        while let buffer = output.copyNextSampleBuffer() {
            if Task.isCancelled { reader.cancelReading(); throw CancellationError() }
            guard let block = CMSampleBufferGetDataBuffer(buffer) else { continue }
            let count = CMBlockBufferGetDataLength(block) / MemoryLayout<Float>.size
            var samples = [Float](repeating: 0, count: count)
            let copied = samples.withUnsafeMutableBytes { CMBlockBufferCopyDataBytes(block, atOffset: 0, dataLength: count * MemoryLayout<Float>.size, destination: $0.baseAddress!) }
            if copied == kCMBlockBufferNoErr { pending += samples }
            while Double(pending.count) / rate >= chunk {
                let cut = quietestCut(pending)
                segments += try await recognize(Array(pending[0..<cut]), offset: offset, recognizer)
                pending.removeFirst(cut)
                offset += Double(cut) / rate
                if duration > 0 { progress(min(1, offset / duration)) }
            }
        }
        if reader.status == .failed { throw reader.error ?? PrismaError("No se pudo leer el audio.") }
        if !pending.isEmpty { segments += try await recognize(pending, offset: offset, recognizer) }
        progress(1)
        return Transcript(language: recognizer.locale.identifier, engine: engineName, segments: segments)
    }

    private static func authorize() async -> SFSpeechRecognizerAuthorizationStatus {
        let status = SFSpeechRecognizer.authorizationStatus()
        if status != .notDetermined { return status }
        return await withCheckedContinuation { continuation in
            SFSpeechRecognizer.requestAuthorization { continuation.resume(returning: $0) }
        }
    }

    // El idioma del Mac si el reconocimiento lo admite sin conexión; si no, español de España.
    private static func makeRecognizer() throws -> SFSpeechRecognizer {
        var tried: SFSpeechRecognizer?
        for id in Locale.preferredLanguages + ["es-ES"] {
            guard let recognizer = SFSpeechRecognizer(locale: Locale(identifier: id)) else { continue }
            if recognizer.supportsOnDeviceRecognition { return recognizer }
            if tried == nil { tried = recognizer }
        }
        let language = tried?.locale.identifier ?? "es-ES"
        throw PrismaError("Este Mac aún no puede reconocer voz sin conexión en \(language). Ve a Ajustes del Sistema > Teclado > Dictado, actívalo con ese idioma y espera a que se descargue; luego vuelve a transcribir. Prisma no envía el audio fuera del Mac.")
    }

    // El punto más silencioso (0,2 s) de los últimos 8 s del trozo: ahí no se corta ninguna palabra.
    private static func quietestCut(_ samples: [Float]) -> Int {
        let end = Int(chunk * rate), begin = Int((chunk - searchWindow) * rate), width = Int(quietWindow * rate), step = width / 4
        var best = end, quietest = Float.greatestFiniteMagnitude
        var at = begin
        while at + width <= min(end, samples.count) {
            var energy: Float = 0
            for i in at..<(at + width) { energy += samples[i] * samples[i] }
            if energy < quietest { quietest = energy; best = at + width / 2 }
            at += step
        }
        return min(best, samples.count)
    }

    // Guarda la tarea de reconocimiento mientras dura y evita contestar dos veces.
    private final class Recognition {
        var task: SFSpeechRecognitionTask?
        var finished = false
    }

    private static func recognize(_ samples: [Float], offset: Double, _ recognizer: SFSpeechRecognizer) async throws -> [TranscriptSegment] {
        guard !samples.isEmpty,
              let format = AVAudioFormat(commonFormat: .pcmFormatFloat32, sampleRate: rate, channels: 1, interleaved: false),
              let buffer = AVAudioPCMBuffer(pcmFormat: format, frameCapacity: AVAudioFrameCount(samples.count)),
              let channel = buffer.floatChannelData?[0] else { return [] }
        buffer.frameLength = AVAudioFrameCount(samples.count)
        samples.withUnsafeBufferPointer { channel.update(from: $0.baseAddress!, count: samples.count) }
        let request = SFSpeechAudioBufferRecognitionRequest()
        request.requiresOnDeviceRecognition = true      // el audio no sale del Mac
        request.shouldReportPartialResults = false
        request.addsPunctuation = true
        request.taskHint = .dictation
        request.append(buffer)
        request.endAudio()
        let state = Recognition()
        let transcription: SFTranscription? = try await withCheckedThrowingContinuation { continuation in
            state.task = recognizer.recognitionTask(with: request) { result, error in
                guard !state.finished else { return }
                if let result, result.isFinal {
                    state.finished = true; state.task = nil
                    continuation.resume(returning: result.bestTranscription)
                } else if let error {
                    state.finished = true; state.task = nil
                    // 1110: no se ha oído voz en este trozo (música, silencio). No es un fallo.
                    if (error as NSError).code == 1110 { continuation.resume(returning: nil) } else { continuation.resume(throwing: error) }
                }
            }
        }
        guard let transcription else { return [] }
        return sentences(transcription, offset: offset)
    }

    // Une las palabras en frases: corta en . ? ! o en una pausa, y nunca deja frases de más de 14 s.
    private static func sentences(_ transcription: SFTranscription, offset: Double) -> [TranscriptSegment] {
        var result: [TranscriptSegment] = []
        var words: [String] = []
        var start = 0.0, end = 0.0
        func close() {
            let text = words.joined(separator: " ").trimmingCharacters(in: .whitespaces)
            if !text.isEmpty { result.append(TranscriptSegment(start: offset + start, end: offset + max(start, end), text: text)) }
            words = []
        }
        for segment in transcription.segments {
            if !words.isEmpty && (segment.timestamp - end > 0.8 || segment.timestamp + segment.duration - start > 14) { close() }
            if words.isEmpty { start = segment.timestamp }
            words.append(segment.substring)
            end = segment.timestamp + segment.duration
            if let last = segment.substring.last, ".?!…".contains(last) { close() }
        }
        close()
        // Sin tiempos por palabra (ocurre en algunos idiomas): todo el trozo como una frase.
        if result.isEmpty, !transcription.formattedString.isEmpty {
            result.append(TranscriptSegment(start: offset, end: offset, text: transcription.formattedString))
        }
        return result
    }
}
#endif
