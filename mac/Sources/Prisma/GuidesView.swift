// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit

// Guías sobre la imagen: zona de acción al 93 %, zona de títulos al 90 % y una cruz en el centro,
// para ver márgenes de seguridad y si el encuadre está centrado. VideoStage la coloca justo encima
// de la imagen, así que sigue el zoom y el desplazamiento. Las mismas medidas que en Windows.
final class GuidesView: NSView {
    static let actionSafe: CGFloat = 0.93, titleSafe: CGFloat = 0.90, cross: CGFloat = 0.04
    static let actionColor = NSColor(white: 1, alpha: 0.62), titleColor = Theme.rgb(245, 194, 104, 0.75)

    override var isFlipped: Bool { true }
    override func hitTest(_ point: NSPoint) -> NSView? { nil }

    override func draw(_ dirtyRect: NSRect) {
        outline(GuidesView.actionSafe, GuidesView.actionColor)
        outline(GuidesView.titleSafe, GuidesView.titleColor)
        let arm = min(bounds.width, bounds.height) * GuidesView.cross
        NSColor(white: 1, alpha: 0.8).setFill()
        NSRect(x: bounds.midX - arm, y: bounds.midY - 0.75, width: arm * 2, height: 1.5).fill()
        NSRect(x: bounds.midX - 0.75, y: bounds.midY - arm, width: 1.5, height: arm * 2).fill()
    }

    private func outline(_ fraction: CGFloat, _ color: NSColor) {
        let r = bounds.insetBy(dx: bounds.width * (1 - fraction) / 2, dy: bounds.height * (1 - fraction) / 2)
        color.setStroke()
        let path = NSBezierPath(rect: r.insetBy(dx: 0.5, dy: 0.5))
        path.lineWidth = 1
        path.stroke()
    }
}
#endif
