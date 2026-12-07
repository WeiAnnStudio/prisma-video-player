// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit
import AVFoundation

// In / Out para repetir un tramo en bucle (I, O, ⌥X para quitarlos; ⇧I / ⇧O para ir a ellos) y las
// guías de seguridad sobre la imagen (G): zona de acción al 93 %, títulos al 90 % y cruz en el centro.
extension PlayerWindowController {
    /// Con In y Out puestos, el tramo se repite en bucle hasta quitarlos.
    func setLoopPoint(isIn: Bool) {
        guard engine.hasMedia else { return }
        let now = review.map { Double(currentFrame) / $0.fps } ?? engine.seconds
        if isIn { loopIn = now } else { loopOut = now }
        if let a = loopIn, let b = loopOut, b < a { loopIn = b; loopOut = a }
        applyLoop()
        let place = review.map { $0.timecode(currentFrame) } ?? String(format: "%.2f s", now)
        notice((isIn ? "Entrada (In) en " : "Salida (Out) en ") + place + (loopActive ? " · el tramo se repite en bucle" : ""))
    }

    var loopActive: Bool { if let a = loopIn, let b = loopOut { return b > a } else { return false } }

    func goToLoopPoint(isIn: Bool) {
        guard let target = isIn ? loopIn : loopOut else { notice(isIn ? "No hay entrada (In) marcada." : "No hay salida (Out) marcada."); return }
        stopReverseShuttle()
        engine.seek(to: CMTime(seconds: target, preferredTimescale: 600), exact: true, completion: nil)
    }

    func clearLoop() {
        guard loopIn != nil || loopOut != nil else { return }
        loopIn = nil; loopOut = nil
        applyLoop()
        notice("In y Out quitados")
    }

    func resetLoop() { loopIn = nil; loopOut = nil; applyLoop() }

    private func applyLoop() {
        engine.setLoop(start: loopActive ? loopIn : nil, end: loopActive ? loopOut : nil)
        audioStrip.inPoint = loopIn; audioStrip.outPoint = loopOut
        let duration = engine.duration
        let valid = duration.isFinite && duration > 0
        seekBar.inPoint = valid ? loopIn.map { $0 / duration } : nil
        seekBar.outPoint = valid ? loopOut.map { $0 / duration } : nil
    }

    func toggleGuides() {
        stage.guidesShown.toggle()
        UserDefaults.standard.set(stage.guidesShown, forKey: "mostrarGuias")
        notice(stage.guidesShown ? "Guías: acción 93 %, títulos 90 % y centro" : "Guías ocultas")
    }
}
#endif
