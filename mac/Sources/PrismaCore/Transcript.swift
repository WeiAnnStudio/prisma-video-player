// SPDX-License-Identifier: GPL-3.0-or-later
import Foundation

public struct TranscriptSegment: Equatable {
    public var start: Double   // segundos desde el principio del vídeo
    public var end: Double
    public var text: String
    public init(start: Double, end: Double, text: String) { self.start = start; self.end = end; self.text = text }
}

// La transcripción de un vídeo: frases con su momento. Se guarda junto a las notas, con el mismo
// nombre y «.transcripcion.json», en el mismo formato que en Windows.
public final class Transcript {
    public var version = 1
    public var language = ""
    public var engine = ""
    public var segments: [TranscriptSegment] = []
    static let maxBytes = 32 * 1024 * 1024

    public init(language: String = "", engine: String = "", segments: [TranscriptSegment] = []) {
        self.language = language; self.engine = engine; self.segments = segments
    }

    public static func storageURL(for media: String, in folder: URL = PrismaPaths.markersFolder) -> URL {
        let markers = ReviewDocument.storageURL(for: media, in: folder)
        return markers.deletingPathExtension().appendingPathExtension("transcripcion").appendingPathExtension("json")
    }

    public func json() -> String {
        func number(_ v: Double) -> String { String(format: "%.3f", v) }
        let list = segments.map { "{\"Start\":\(number($0.start)),\"End\":\(number($0.end)),\"Text\":\(JSON.string($0.text))}" }
        return "{\"Version\":\(version),\"Language\":\(JSON.string(language)),\"Engine\":\(JSON.string(engine)),\"Segments\":[" + list.joined(separator: ",") + "]}"
    }

    public func save(_ url: URL) throws {
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(json().utf8).write(to: url, options: .atomic)
    }

    public static func load(_ url: URL) throws -> Transcript {
        let data = try Data(contentsOf: url)
        if data.count > maxBytes { throw PrismaError("La transcripción guardada es demasiado grande.") }
        guard let root = try JSON.parse(data) as? [String: Any] else { throw PrismaError("La transcripción guardada está vacía.") }
        var keys: [String: Any] = [:]
        for (k, v) in root { keys[k.lowercased()] = v }
        let result = Transcript(language: keys["language"] as? String ?? "", engine: keys["engine"] as? String ?? "")
        for item in keys["segments"] as? [Any] ?? [] {
            guard let raw = item as? [String: Any] else { continue }
            var s: [String: Any] = [:]
            for (k, v) in raw { s[k.lowercased()] = v }
            guard let start = (s["start"] as? NSNumber)?.doubleValue, start >= 0 else { continue }
            let text = (s["text"] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
            if text.isEmpty { continue }
            let end = max(start, (s["end"] as? NSNumber)?.doubleValue ?? start)
            result.segments.append(TranscriptSegment(start: start, end: end, text: text))
        }
        result.segments.sort { $0.start < $1.start }
        return result
    }

    /// Índices de las frases que contienen todas las palabras buscadas, sin distinguir mayúsculas
    /// ni tildes («cancion» encuentra «Canción»). Sin texto: todas.
    public func search(_ query: String) -> [Int] {
        let words = Transcript.fold(query).split(separator: " ").map(String.init)
        return segments.indices.filter { i in
            let text = Transcript.fold(segments[i].text)
            return words.allSatisfy { text.contains($0) }
        }
    }

    /// La frase que se oye en ese segundo (o la última que empezó antes); nil si ninguna.
    public func segment(at seconds: Double) -> Int? {
        var found: Int?
        for (i, s) in segments.enumerated() {
            if s.start > seconds + 0.05 { break }
            found = i
        }
        return found
    }

    public static func fold(_ text: String) -> String {
        let folded = text.folding(options: [.caseInsensitive, .diacriticInsensitive], locale: Locale(identifier: "es"))
        return String(folded.map { $0.isWhitespace ? " " : $0 })
    }
}
