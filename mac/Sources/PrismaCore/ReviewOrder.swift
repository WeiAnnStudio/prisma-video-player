// SPDX-License-Identifier: GPL-3.0-or-later
import Foundation

// Orden de las notas en el tiempo: nombres «Nota N» que siguen la posición, mover una nota y
// pasar a la anterior o la siguiente. Lo mismo que ReviewOrder.cs en Windows.
extension ReviewDocument {
    /// Las notas por orden de aparición en el vídeo (a igual fotograma, por orden de creación).
    public var ordered: [ReviewMarker] {
        markers.enumerated().sorted { ($0.element.frame, $0.offset) < ($1.element.frame, $1.offset) }.map { $0.element }
    }

    /// Las notas que siguen llamándose «Nota N» se renumeran según su orden en el vídeo: al borrar
    /// la 2 la 3 pasa a ser la 2, y nunca quedan dos «Nota 3». Los títulos escritos a mano no cambian.
    public func renumberDefaultNames() {
        for (i, marker) in ordered.enumerated() where ReviewDocument.isDefaultName(marker.name) {
            marker.name = "Nota \(i + 1)"
        }
    }

    public static func isDefaultName(_ name: String) -> Bool {
        if name == "Nota" { return true }
        guard name.hasPrefix("Nota "), name.count > 5 else { return false }
        return name.dropFirst(5).allSatisfy { $0.isASCII && $0.isNumber }
    }

    /// Nombre para una nota nueva en ese fotograma, según el lugar que ocupará.
    public func defaultName(at frame: Int64) -> String {
        "Nota \(markers.filter { $0.frame <= frame }.count + 1)"
    }

    /// La nota anterior (direction -1) o siguiente (+1) en el vídeo; nil si no hay.
    /// Vale también para una nota nueva que aún no está en la lista (se mira su fotograma).
    public func neighbor(of marker: ReviewMarker, frame: Int64, direction: Int) -> ReviewMarker? {
        let list = ordered
        if let index = list.firstIndex(where: { $0 === marker }) {
            let next = index + (direction < 0 ? -1 : 1)
            return next >= 0 && next < list.count ? list[next] : nil
        }
        return direction > 0 ? list.first(where: { $0.frame > frame }) : list.last(where: { $0.frame <= frame })
    }

    public func clampFrame(_ frame: Int64) -> Int64 { max(0, min(max(0, durationFrames - 1), frame)) }
}
