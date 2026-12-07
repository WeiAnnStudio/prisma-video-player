// SPDX-License-Identifier: GPL-3.0-or-later
#if canImport(AppKit)
import AppKit
import PrismaCore

private final class SegmentCell: NSTableCellView {
    let code = Theme.label("", size: 12, color: Theme.accent)
    let text = NSTextField(wrappingLabelWithString: "")
    override init(frame: NSRect) {
        super.init(frame: frame)
        code.font = Theme.mono(12)
        text.font = .systemFont(ofSize: 12.5); text.textColor = Theme.ink
        text.maximumNumberOfLines = 3; text.lineBreakMode = .byTruncatingTail
        text.cell?.truncatesLastVisibleLine = true
        addSubview(code); addSubview(text)
    }
    required init?(coder: NSCoder) { fatalError() }
    override var isFlipped: Bool { true }
    override func layout() {
        super.layout()
        code.frame = NSRect(x: 14, y: 8, width: bounds.width - 28, height: 16)
        text.frame = NSRect(x: 14, y: 26, width: bounds.width - 28, height: bounds.height - 32)
    }
}

private final class SegmentRow: NSTableRowView {
    var isCurrent = false { didSet { needsDisplay = true } }
    override func drawBackground(in dirtyRect: NSRect) {
        Theme.panel.setFill(); bounds.fill()
        let card = bounds.insetBy(dx: 8, dy: 3)
        (isCurrent || isSelected ? Theme.accentSoft : Theme.card).setFill()
        NSBezierPath(roundedRect: card, xRadius: 8, yRadius: 8).fill()
    }
    override func drawSelection(in dirtyRect: NSRect) {}
}

// Panel de transcripción junto al vídeo: el botón para transcribir, un buscador y las frases con su
// código de tiempo. Clic en una frase: el vídeo salta ahí. Mientras se reproduce, la frase que suena
// queda marcada. Como en Prisma para Windows.
final class TranscriptPanel: FlippedView, NSTableViewDataSource, NSTableViewDelegate, NSSearchFieldDelegate {
    var onTranscribe: (() -> Void)?
    var onCancel: (() -> Void)?
    var onJump: ((Double) -> Void)?
    var timecode: ((Double) -> String)?

    private(set) var transcript: Transcript?
    private var shown: [Int] = []
    private var current: Int?
    private var busy = false
    private var available = false

    private let heading = Theme.label("Transcripción", size: 18, weight: .semibold)
    private let state = Theme.label("", size: 12, color: Theme.muted)
    private let found = Theme.label("", size: 11, color: Theme.accent)
    private lazy var start: FlatButton = FlatButton("Transcribir vídeo", symbol: "text.quote", style: .accent, tip: "Transcribir el audio del vídeo en este Mac") { [weak self] in self?.onTranscribe?() }
    private lazy var cancel: FlatButton = FlatButton("Cancelar", style: .outlined, tip: "Cancelar la transcripción") { [weak self] in self?.onCancel?() }
    private let search = NSSearchField()
    private let table = NSTableView()
    private let scrollView = NSScrollView()
    private let empty = NSTextField(wrappingLabelWithString: "")

    override init(frame: NSRect) {
        super.init(frame: frame)
        fill = Theme.panel
        let column = NSTableColumn(identifier: NSUserInterfaceItemIdentifier("frase"))
        table.addTableColumn(column)
        table.headerView = nil
        table.rowHeight = 70
        table.intercellSpacing = .zero
        table.backgroundColor = Theme.panel
        table.dataSource = self; table.delegate = self
        table.refusesFirstResponder = true   // las teclas siguen siendo del reproductor
        table.target = self; table.action = #selector(rowClicked)
        scrollView.documentView = table
        scrollView.hasVerticalScroller = true
        scrollView.drawsBackground = false
        scrollView.borderType = .noBorder
        scrollView.scrollerStyle = .overlay
        search.placeholderString = "Buscar en lo que se dice"
        search.delegate = self
        search.sendsSearchStringImmediately = true
        search.target = self; search.action = #selector(searchChanged)
        empty.alignment = .center; empty.textColor = Theme.muted; empty.font = .systemFont(ofSize: 13)
        cancel.isHidden = true
        for v in [heading, state, start, cancel, search, found, scrollView, empty] as [NSView] { addSubview(v) }
        setTranscript(nil, available: false)
    }
    required init?(coder: NSCoder) { fatalError() }

    override func layout() {
        super.layout()
        let w = bounds.width, h = bounds.height, pad: CGFloat = 18, inner = w - pad * 2
        heading.frame = NSRect(x: pad, y: 18, width: inner, height: 26)
        state.frame = NSRect(x: pad, y: 46, width: inner, height: 16)
        start.frame = NSRect(x: pad, y: 72, width: busy ? inner - 104 : inner, height: 34)
        cancel.frame = NSRect(x: pad + inner - 94, y: 72, width: 94, height: 34)
        search.frame = NSRect(x: pad, y: 118, width: inner, height: 26)
        found.frame = NSRect(x: pad, y: 150, width: inner, height: 16)
        scrollView.frame = NSRect(x: 0, y: 172, width: w, height: max(40, h - 180))
        empty.frame = NSRect(x: pad, y: 200, width: inner, height: 120)
    }

    /// Una transcripción nueva (o ninguna). available: hay vídeo abierto.
    func setTranscript(_ value: Transcript?, available: Bool) {
        transcript = value; current = nil; self.available = available
        start.isEnabled = available && !busy
        start.setLabel(value == nil ? "Transcribir vídeo" : "Volver a transcribir")
        if !busy {
            state.stringValue = !available ? "Abre un vídeo para transcribirlo" : value.map { "\($0.segments.count) frases" + ($0.language.isEmpty ? "" : " · idioma: \($0.language)") } ?? "Este vídeo aún no está transcrito"
        }
        search.isEnabled = value != nil
        empty.stringValue = !available ? "Todo listo para transcribir\n\nAbre un vídeo." : value == nil ? "Pulsa «Transcribir vídeo».\n\nSe hace en este Mac y el vídeo no sale\nde él. Luego puedes buscar palabras\ny saltar a cada frase." : "La transcripción está vacía:\nno se ha reconocido voz."
        filter()
    }

    func setBusy(_ value: Bool, _ text: String) {
        busy = value
        cancel.isHidden = !value
        start.isEnabled = !value && available
        state.stringValue = text
        needsLayout = true
    }

    func setProgress(_ text: String) { state.stringValue = text }

    func focusSearch() { window?.makeFirstResponder(search) }

    /// Marca la frase que suena en ese segundo y la deja a la vista.
    func follow(_ seconds: Double) {
        guard let transcript else { return }
        let now = transcript.segment(at: seconds)
        guard now != current else { return }
        current = now
        for row in 0..<shown.count { (table.rowView(atRow: row, makeIfNecessary: false) as? SegmentRow)?.isCurrent = shown[row] == now }
        if let now, let row = shown.firstIndex(of: now) { table.scrollRowToVisible(row) }
    }

    @objc private func searchChanged() { filter() }

    // Intro en el buscador: la siguiente frase encontrada.
    func control(_ control: NSControl, textView: NSTextView, doCommandBy selector: Selector) -> Bool {
        guard selector == #selector(NSResponder.insertNewline(_:)), !shown.isEmpty else { return false }
        let next = (table.selectedRow + 1) % shown.count
        table.selectRowIndexes(IndexSet(integer: next), byExtendingSelection: false)
        table.scrollRowToVisible(next)
        open(next)
        return true
    }

    private func filter() {
        shown = transcript?.search(search.stringValue) ?? []
        table.reloadData()
        let searching = !search.stringValue.trimmingCharacters(in: .whitespaces).isEmpty
        found.stringValue = transcript == nil || !searching ? "" : shown.isEmpty ? "Sin resultados" : shown.count == 1 ? "1 frase · ↩ para ir a ella" : "\(shown.count) frases · ↩ para ir a la siguiente"
        empty.isHidden = !shown.isEmpty || (transcript != nil && searching)
    }

    @objc private func rowClicked() { open(table.clickedRow) }

    private func open(_ row: Int) {
        guard let transcript, row >= 0, row < shown.count else { return }
        onJump?(transcript.segments[shown[row]].start)
    }

    // MARK: Tabla

    func numberOfRows(in tableView: NSTableView) -> Int { shown.count }

    func tableView(_ tableView: NSTableView, rowViewForRow row: Int) -> NSTableRowView? {
        let view = SegmentRow()
        view.isCurrent = row < shown.count && shown[row] == current
        return view
    }

    func tableView(_ tableView: NSTableView, viewFor tableColumn: NSTableColumn?, row: Int) -> NSView? {
        let id = NSUserInterfaceItemIdentifier("frase")
        let cell = tableView.makeView(withIdentifier: id, owner: nil) as? SegmentCell ?? {
            let c = SegmentCell(frame: .zero); c.identifier = id; return c
        }()
        guard let transcript, row < shown.count else { return cell }
        let segment = transcript.segments[shown[row]]
        cell.code.stringValue = timecode?(segment.start) ?? String(format: "%.1f s", segment.start)
        cell.text.stringValue = segment.text
        return cell
    }
}
#endif
