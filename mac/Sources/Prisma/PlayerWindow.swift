// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit

// La ventana de Prisma. Mientras se escribe en un cuadro de texto (nota, búsqueda, código de
// tiempo) las teclas son texto; un clic en cualquier otra parte devuelve los atajos al reproductor,
// aunque la nota siga abierta sin guardar. El clic sigue su camino: un botón se pulsa igual.
final class PlayerWindow: NSWindow {
    override func sendEvent(_ event: NSEvent) {
        if event.type == .leftMouseDown || event.type == .rightMouseDown || event.type == .otherMouseDown {
            releaseTextFocus(event)
        }
        super.sendEvent(event)
    }

    private func releaseTextFocus(_ event: NSEvent) {
        guard firstResponder is NSText, let content = contentView else { return }
        let point = content.convert(event.locationInWindow, from: nil)
        guard let hit = content.hitTest(point), !PlayerWindow.isTextArea(hit) else { return }
        makeFirstResponder(content)
    }

    // Un cuadro de texto o algo suyo (su barra de desplazamiento, por ejemplo).
    private static func isTextArea(_ view: NSView) -> Bool {
        var current: NSView? = view
        while let v = current {
            if v is NSText || v is NSTextField { return true }
            if let scroll = v as? NSScrollView, scroll.documentView is NSTextView { return true }
            current = v.superview
        }
        return false
    }
}
#endif
