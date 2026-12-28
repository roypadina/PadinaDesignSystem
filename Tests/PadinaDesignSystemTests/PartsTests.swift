import AppKit
import SwiftUI
import XCTest
@testable import Gallery
@testable import PadinaDesignSystem

/// Sizes, words and the pure parts behind the views.
@MainActor final class PartsTests: XCTestCase {
    private func size(_ view: some View, width: CGFloat? = nil) -> CGSize {
        NSHostingView(rootView: view.frame(width: width).fixedSize(horizontal: width == nil, vertical: true)).fittingSize
    }

    func test_sizes() {
        XCTAssertEqual(size(Button("Go") {}.pdButton(.filled, tip: "Go")).height, 26)
        XCTAssertEqual(size(Button("Go") {}.pdButton(.tinted, small: true, tip: "Go")).height, 22)
        XCTAssertEqual(size(PDPill("Overdue", symbol: "clock", role: .fix)).height, 19)
        XCTAssertEqual(size(PDChip("Mine", count: 3)).height, 27)
        XCTAssertEqual(size(PDCircle(.turn, icon: "bell")), CGSize(width: 28, height: 28))
        XCTAssertEqual(size(Sample.header(), width: 430).height, PDHeaderHeight.full)
        XCTAssertEqual(size(Sample.header(PDScroll(offset: 9999)), width: 430).height, PDHeaderHeight.compact)
        for style in PDNoticeStyle.allCases {
            let whole = size(PDNoticeView(Sample.group, style: style, onDismiss: {}))
            XCTAssertEqual(whole, style.windowSize, "\(style): the window never changes its size")
        }
        let slim = size(PDRow(Sample.backup, size: .slim), width: 400).height, dense = size(PDRow(Sample.backup, size: .dense), width: 400).height, roomy = size(PDRow(Sample.backup), width: 400).height
        XCTAssertTrue(slim < dense && dense < roomy, "\(slim) \(dense) \(roomy)")
    }

    /// In a window: a row is as high as a panel's, a long name never pushes its buttons out, and a banner may say all of it.
    func test_windowParts() {
        XCTAssertEqual(size(PDListRow(Sample.backup), width: 400).height, size(PDRow(Sample.backup), width: 400).height)
        var long = Sample.message
        (long.title, long.place) = (String(repeating: "A very long title ", count: 9), String(repeating: "A long place ", count: 9))
        XCTAssertLessThanOrEqual(leastWidth(PDListRow(long) { Button("Remove…") {}.pdButton(tip: "Remove it") }), 300)
        let words = String(repeating: "This warning is long and says all of it. ", count: 6)
        XCTAssertGreaterThan(size(PDBanner(words, lines: nil) { EmptyView() }, width: 400).height, size(PDBanner(words) { EmptyView() }, width: 400).height)
        XCTAssertEqual(size(PDCircle(.turn, icon: .letters("Harbor"))), CGSize(width: 28, height: 28))
        guard case .letters("HA") = PDIcon.letters("Harbor").kind else { return XCTFail("two capital letters at most") }
    }

    /// A notification's menu, in a window with the system's own.
    func test_theSystemsMenu() {
        var picked = ""
        let menu = systemMenu([.header("Show it again:"), PDMenuItem("In 1 Hour") { picked = "hour" }, .divider, PDMenuItem("Tomorrow") { picked = "tomorrow" }])
        XCTAssertEqual(menu.items.map(\.isSeparatorItem), [false, false, true, false])
        menu.performActionForItem(at: 3)
        XCTAssertEqual(picked, "tomorrow")
    }

    /// Nothing under 11 pt is text (symbols may be smaller).
    func test_noSmallText() throws {
        let sources = URL(fileURLWithPath: #filePath).deletingLastPathComponent().appendingPathComponent("../../Sources/PadinaDesignSystem").standardized
        let size = try Regex(#"[ .]font\((?:small \? )?([0-9][0-9.]*)"#, as: (Substring, Substring).self)
        var found = 0
        for case let file as URL in try XCTUnwrap(FileManager.default.enumerator(at: sources, includingPropertiesForKeys: nil)) where file.pathExtension == "swift" {
            for match in try String(contentsOf: file, encoding: .utf8).matches(of: size) {
                found += 1
                XCTAssertGreaterThanOrEqual(try XCTUnwrap(Double(match.1)), 11, "\(file.lastPathComponent): \(match.0)")
            }
        }
        XCTAssertGreaterThan(found, 15)
    }

    func test_theSentence() {
        XCTAssertEqual(PDSentence.needsYou(3, of: 9), "3 of 9 need you")
        XCTAssertEqual(PDSentence.needsYou(1, of: 9), "1 of 9 needs you")
        XCTAssertEqual(PDSentence.needsYou(0, of: 9), "Nothing needs you")
        XCTAssertEqual(PDSentence.needsYou(0, of: 0), "Nothing open")
    }

    // MARK: Ring

    /// With something to do, only that is coloured; the calm roles close the ring when nothing is.
    func test_ringShowsWhatNeedsYou() {
        XCTAssertEqual(PDRing.colored([PDCount(.fix, 1), PDCount(.turn, 8), PDCount(.waiting, 5), PDCount(.quiet, 2)]).map(\.role), [.fix, .turn])
        XCTAssertEqual(PDRing.colored([PDCount(.waiting, 5), PDCount(.quiet, 2)]).map(\.role), [.waiting, .quiet])
    }

    /// The arcs fill the circle in order, and a small share still shows.
    func test_ringArcs() {
        let arcs = PDRing.arcs([1, 200, 3])
        XCTAssertEqual(arcs.count, 3)
        XCTAssertTrue(arcs.allSatisfy { $0.to - $0.from > 0.01 })
        XCTAssertTrue(zip(arcs, arcs.dropFirst()).allSatisfy { $0.to < $1.from })
        XCTAssertLessThanOrEqual(arcs.last!.to, 1)
        XCTAssertTrue(PDRing.arcs([]).isEmpty)
        XCTAssertEqual(PDRing.arcs([4]).first?.to, 1, "one role: a closed ring")
    }

    // MARK: Row

    func test_aRowInWords() {
        var row = Sample.message
        XCTAssertEqual(row.words, "Message, New, Can you bring the blue folder tomorrow?, Sam Rivers, Personal, Waiting for your answer, Delivered, sam wrote twice, 5m")
        XCTAssertEqual(row.circleTip, "Message: your turn. Dot: something new")
        XCTAssertEqual(row.shown.map(\.filled), [true, false], "why it needs you is filled")
        row.role = .waiting
        XCTAssertFalse(row.shown[0].filled)
        row.spoken = "Said otherwise"
        XCTAssertEqual(row.words, "Said otherwise")
        XCTAssertEqual(row.lead, 0, "the pill that is not quiet")
        row.pills.reverse()
        XCTAssertEqual(row.lead, 1)
        row.pills = []
        XCTAssertNil(row.lead)
    }

    func test_aPillGetsShorter() {
        let pill = PDPill("Overdue since Monday", symbol: "clock", role: .fix, shorter: ["Overdue"])
        XCTAssertEqual([0, 1, 5].map { pill.form($0).text }, ["Overdue since Monday", "Overdue", "Overdue"])
        XCTAssertNil(pill.form(0).full)
        XCTAssertEqual(pill.form(1).full, "Overdue since Monday", "the words it lost are its tooltip")
        XCTAssertFalse(PDPill("Delivered", symbol: "checkmark", role: .quiet, iconOnly: true).worded.iconOnly)
    }

    // MARK: Notifications

    func test_aNoticeInWords() {
        XCTAssertEqual(Sample.call.spoken, "Question, Sam asked you a question, Sam · 4 min, Can you bring the blue folder tomorrow?, Messages, Next: Answer before tomorrow morning")
        XCTAssertEqual(Sample.note.spoken, "Work was signed out", "said once")
    }

    /// At most five rows, the rest under "+N more"; the block grows a row at a time.
    func test_blockRowsAndOverflow() {
        typealias L = PDNoticeLayout
        XCTAssertEqual(L.shown(Array(repeating: L.row, count: 6), room: .greatestFiniteMagnitude), 5)
        XCTAssertEqual(L.shown(Array(repeating: L.row, count: 2), room: .greatestFiniteMagnitude), 2)
        XCTAssertEqual(L.height([L.row, L.row], shown: 2), 36 + 2 * 72 + 44)
        XCTAssertEqual(L.shown([200, 200, 200], room: 36 + 2 * 200 + 44), 2, "only what fits")
        XCTAssertEqual(L.shown([200, 200], room: 10), 1, "at least one row")
        XCTAssertEqual(PDNoticeStyle.group.expandedHeight, L.maxHeight)
        // Open: the title's lines, who said it where, the quote's lines, "+N more", the buttons.
        var row = PDNotice("Question", role: .turn, symbol: "questionmark.bubble")
        (row.title, row.quote) = ("Short", "One line")
        XCTAssertEqual(L.openHeight(row), 109, "72 + 15 + 12 around the quote + 10; no buttons, no room for them")
        row.context = "Sam wrote in Messages"
        row.others = ["Delivered"]
        row.title = String(repeating: "A long title of a message ", count: 7)
        row.quote = String(repeating: "word ", count: 300)
        XCTAssertEqual(L.titleLines(row, open: false), 2, "closed, two lines at most")
        XCTAssertGreaterThan(L.titleLines(row), 2, "open, all of it")
        XCTAssertEqual(L.quoteLines(row), L.maxQuoteLines, "only a runaway quote is cut")
        row.quoteLines = 0
        XCTAssertEqual(L.quoteLines(row), 0, "0 hides it")
        row.quoteLines = 3
        let open = L.openHeight(row)
        row.code = .init("QB-204417", symbol: "number")
        XCTAssertEqual(L.openHeight(row), open + L.codeLine, "and the code, open rows only")
        XCTAssertEqual(L.top(row, open: false), L.row + L.titleLine, "the closed row grows for the title's second line")
        XCTAssertEqual(L.lines(nil, font: .systemFont(ofSize: 12), width: 300, max: 5), 0)
        XCTAssertNil(L.cut("Short", shown: 1, width: L.titleWidth))
        XCTAssertEqual(L.cut(row.title!, shown: 1, width: L.titleWidth), row.title, "a cut title says itself in a tooltip")
    }

    /// The chevron is there only when opening adds something; a row without more is never open.
    func test_hasMore() {
        typealias L = PDNoticeLayout
        var row = PDNotice("Backed up", role: .done, symbol: "checkmark")
        row.title = "Notes"
        row.close = PDNoticeAction("Close", tip: "x", run: {})
        XCTAssertFalse(L.hasMore(row, compact: false))
        XCTAssertFalse(PDNoticeBlock(always: true).isOpen(row), "nothing to open, even with every row open")
        row.primary = PDNoticeAction("Commit", prominent: true, tip: "x", short: "Commit", run: {})
        XCTAssertFalse(L.hasMore(row, compact: false), "the closed row has that button already")
        row.primary?.short = nil
        XCTAssertTrue(L.hasMore(row, compact: false), "a button the closed row does not show")
        row.primary = nil
        row.place = "Print shop"
        XCTAssertFalse(L.hasMore(row, compact: false))
        XCTAssertTrue(L.hasMore(row, compact: true), "a compact closed row has no place")
        row.place = nil
        row.quote = "One line"
        XCTAssertTrue(L.hasMore(row, compact: false))
        row.quote = nil
        row.title = Self.long
        XCTAssertTrue(L.hasMore(row, compact: false), "a title cut at two lines")
        row.title = "Notes"
        row.place = Self.long
        XCTAssertTrue(L.hasMore(row, compact: false), "a place cut at two lines")
    }

    static let long = String(repeating: "Quarterly planning review with the design and platform teams ", count: 3)
    static let texts = [
        "Short", long,
        "סקירת תכנון רבעונית עם צוותי העיצוב והפלטפורמה: החלטות, סיכונים ולוחות זמנים לרבעון הבא, כולל כל מה שנשאר פתוח",
        "🚀 Release 2.0 — ships Friday 🎉 (please read the notes before approving anything at all today)",
        "feature/customer-integrations-service-with-a-very-long-branch-name-that-never-breaks-anywhere",
    ]

    /// The computed row heights against what SwiftUI lays out: too low and texts overlap, too high and there is empty space.
    func test_rowHeightsFitTheirText() {
        typealias L = PDNoticeLayout
        let view = PDNoticeView(Sample.group, style: .group, onDismiss: {})
        for compact in [false, true] {
            for text in Self.texts {
                for open in [false, true] {
                    var row = PDNotice("Question", role: .turn, symbol: "questionmark.bubble")
                    (row.title, row.place, row.id) = (text, text, "1")
                    row.close = PDNoticeAction("Close", tip: "x", run: {})
                    let lines = open ? L.openLines : L.closedLines
                    let column = view.itemLines(row, titleFont: PDType.rowTitle, titleLines: lines, code: open, place: !compact || open, metaLines: compact ? L.openLines : lines,
                                                titleWidth: L.textWidth(row, open: open, compact: compact))
                    let drawn = size(column, width: L.textWidth(row, open: open, compact: compact)).height
                    // A regular row: 10 pt around, the 18 pt state line, 1 pt. A compact one: 7 pt around, the 22 pt top line, 2 pt.
                    let spare = L.top(row, open: open, compact: compact) - drawn - (compact ? 38 : 39)
                    XCTAssertGreaterThanOrEqual(spare, compact && open ? -6 : -1, "cut: compact \(compact) open \(open) \(text.prefix(20))")
                    XCTAssertLessThanOrEqual(spare, 12, "empty space: compact \(compact) open \(open) \(text.prefix(20))")
                }
            }
        }
    }

    /// Buttons that a menu beside them has too go first; then the rest takes a second line. The main one stays whole.
    func test_crowdedButtons() {
        var row = Sample.call
        row.primary = PDNoticeAction("Answer with the usual words", symbol: "play.fill", prominent: true, tip: "x", short: "Answer", run: {})
        let extra = PDNoticeAction("Another way", symbol: "eye", display: .icon, tip: "x", inMenu: true, run: {})
        row.actions += [extra, extra, extra, extra]
        let buttons = PDNoticeLayout.rowButtons(row)
        XCTAssertEqual(buttons.first?.title, "Answer with the usual words")
        XCTAssertFalse(buttons.contains { $0.inMenu })
        XCTAssertEqual(PDNoticeLayout.buttons(row), 26)
        row.primary?.title = "Answer with a very long name that somebody gave to this rule"
        XCTAssertEqual(PDNoticeLayout.buttons(row), 58, "two lines")
        XCTAssertTrue(PDNoticeLayout.rowButtons(Sample.call).dropFirst().allSatisfy { $0.display == .icon }, "the others are icons in a group row")
    }

    /// A click opens a row and closes the one a click opened before. An urgent row starts open and a click closes it. `always`: every row is open.
    func test_accordion() {
        let rows = Sample.group.rows, state = PDNoticeBlock()
        func opened() -> [Bool] { rows.map { state.isOpen($0) } }
        let start = state.height(rows)
        XCTAssertEqual(opened(), [true, false, false])
        state.toggle(rows[1])
        XCTAssertEqual(opened(), [true, true, false])
        XCTAssertEqual(state.height(rows), start + PDNoticeLayout.openHeight(rows[1]) - PDNoticeLayout.row)
        state.toggle(rows[2])
        XCTAssertEqual(opened(), [true, false, true], "the open one closes")
        state.toggle(rows[2])
        XCTAssertEqual(state.height(rows), start)
        state.toggle(rows[0])
        XCTAssertEqual(opened(), [false, false, false])
        state.toggle(rows[0])
        XCTAssertEqual(opened(), [true, false, false])
        state.always = true
        XCTAssertEqual(opened(), [true, true, true])
    }

    /// "Dismiss All" runs every row's ✕ and leaves a row without one alone.
    func test_closeAll() {
        var gone: [String] = []
        var rows = Sample.group.rows
        for i in rows.indices { let id = rows[i].id; rows[i].close = PDNoticeAction("Dismiss", tip: "x", run: { gone.append(id) }) }
        rows[1].close = nil
        PDNoticeView.closeAll(rows)
        XCTAssertEqual(gone, ["1", "3"])
        rows[0].close?.disabled = true
        PDNoticeView.closeAll(rows)
        XCTAssertEqual(gone, ["1", "3", "3"], "one that cannot be closed now stays")
    }

    /// A compact group: lower rows, and the footer comes with "+N more".
    func test_compactGroup() {
        let rows = Array(Sample.group.rows.dropFirst()), regular = PDNoticeBlock(), compact = PDNoticeBlock(compact: true)
        XCTAssertEqual(regular.height(rows) - compact.height(rows), 2 * (PDNoticeLayout.row - PDNoticeLayout.compactRow) + PDNoticeLayout.footer - PDNoticeLayout.footer(more: 0, compact: true))
        let seven = (0..<7).map { i in var row = rows[0]; row.id = "\(i)"; return row }
        XCTAssertEqual(compact.height(seven), PDNoticeLayout.header + 5 * PDNoticeLayout.compactRow + PDNoticeLayout.footer(more: 2, compact: true))
        for (i, row) in rows.enumerated() {  // open, the row grows downward and its buttons are inside it
            compact.expanded = row.id
            XCTAssertGreaterThan(compact.rowHeight(row), PDNoticeLayout.compactRow + PDNoticeLayout.buttons(row), "\(i)")
        }
        XCTAssertLessThan(PDNoticeLayout.openHeight(Sample.group.rows[0], compact: true), PDNoticeLayout.openHeight(Sample.group.rows[0]))
    }

    /// Only the card takes clicks: the window around it is transparent.
    func test_theWindowIsEmptyAroundTheCard() throws {
        for (style, below) in [(PDNoticeStyle.capsule, CGFloat(140)), (.group, PDNoticeBlock().height(Sample.group.rows) + 40)] {
            let host = NSHostingView(rootView: PDNoticeView(style == .group ? Sample.group : Sample.call, style: style, onDismiss: {}))
            host.frame = NSRect(origin: .zero, size: style.windowSize)
            let window = NSWindow(contentRect: host.frame, styleMask: [.borderless], backing: .buffered, defer: false)
            window.isReleasedWhenClosed = false
            window.contentView = host
            host.layoutSubtreeIfNeeded()
            let rep = try XCTUnwrap(host.bitmapImageRepForCachingDisplay(in: host.bounds))
            host.cacheDisplay(in: host.bounds, to: rep)
            let scale = CGFloat(rep.pixelsWide) / host.bounds.width, middle = Int(host.bounds.width / 2 * scale)
            XCTAssertEqual(rep.colorAt(x: middle, y: Int(below * scale))?.alphaComponent, 0, "\(style): empty below the card")
            XCTAssertGreaterThan(rep.colorAt(x: middle, y: Int(5 * scale))?.alphaComponent ?? 0, 0.9, "\(style): the card")
        }
    }

    /// A child window brings its parent on screen: a tooltip whose wait ended after its window closed must not show that window again.
    func test_aLateTooltipNeverBringsAClosedWindowBack() {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 40, height: 40), styleMask: .borderless, backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        (window.alphaValue, window.ignoresMouseEvents) = (0, true)
        let floats = PDFloatPanels(), tip = floats.floats.tip
        window.orderBack(nil)
        floats.attach(window)
        window.orderOut(nil)
        tip("Late", CGRect(x: 1, y: 1, width: 5, height: 5))
        XCTAssertFalse(window.isVisible)
        XCTAssertEqual(window.childWindows?.count ?? 0, 0)
        window.close()
    }

    /// Rows without ids, or with the same one, are still told apart; a row's own id stays.
    func test_rowsAreToldApart() {
        var rows = [Sample.call, Sample.note, Sample.note, Sample.call]
        (rows[0].id, rows[1].id, rows[2].id, rows[3].id) = ("a", "", "", "a")
        XCTAssertEqual(PDNoticeView.told(rows).map(\.id), ["a", "row 1", "row 2", "row 3"])
    }

    /// Long names never push a button out: what is drawn stays inside the width it was given.
    func test_longNamesStayInside() throws {
        var row = Sample.message
        (row.place, row.shortPlace, row.owner) = (String(repeating: "A place with a very long name ", count: 4), nil, "Alexandra Constantinopoulou-Montgomery Smith")
        for size in [PDRowSize.roomy, .dense, .slim] {
            XCTAssertLessThanOrEqual(leastWidth(PDRow(row, size: size, action: Sample.reply, open: Sample.open, dismiss: Sample.dismiss)), 400, "\(size)")
        }
        var notice = Sample.call
        notice.who = "Alexandra Constantinopoulou-Montgomery Smith · 12 min"
        for style in [PDNoticeStyle.island, .hairline] { XCTAssertTrue(try drawsAt(notice, style, x: 420 + 24 - 23, y: 20), "\(style): the ✕ is there") }
    }

    /// The narrowest a view can be.
    private func leastWidth(_ view: some View) -> CGFloat { NSHostingController(rootView: view).sizeThatFits(in: CGSize(width: 1, height: 1000)).width }

    /// Something other than the card's own colour within 6 pt of the point.
    private func drawsAt(_ notice: PDNotice, _ style: PDNoticeStyle, x: CGFloat, y: CGFloat) throws -> Bool {
        let sample = Sample("probe", style.windowSize.width, style.windowSize.height, desktop: true) { PDNoticeView(notice, style: style, onDismiss: {}) }
        let picture = try XCTUnwrap(Render.picture(sample, .aqua))
        var seen = Set<[Int]>()
        for dx in -12...12 { for dy in -12...12 { var p = [0, 0, 0, 0]; picture.getPixel(&p, atX: Int(x * 2) + dx, y: Int(y * 2) + dy); seen.insert(p.map { $0 / 40 }) } }
        return seen.count > 2
    }

    /// On a low screen the window is lower: the card stays at its top.
    func test_aLowWindowKeepsTheCardAtItsTop() throws {
        let block = PDNoticeBlock(), style = PDNoticeStyle.group
        block.room = 300
        let host = NSHostingView(rootView: PDNoticeView(Sample.group, style: style, block: block, onDismiss: {}))
        host.sizingOptions = []
        host.frame = NSRect(x: 0, y: 0, width: style.windowSize.width, height: 324)
        let window = NSWindow(contentRect: host.frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        XCTAssertEqual(host.frame.height, 324)
        let rep = try XCTUnwrap(host.bitmapImageRepForCachingDisplay(in: host.bounds))
        host.cacheDisplay(in: host.bounds, to: rep)
        let scale = CGFloat(rep.pixelsWide) / host.bounds.width
        XCTAssertGreaterThan(rep.colorAt(x: Int(host.bounds.width / 2 * scale), y: Int(2 * scale))?.alphaComponent ?? 0, 0.9, "the card starts at the top")
        XCTAssertLessThanOrEqual(block.height(Sample.group.rows), 300, "and fits")
    }

    /// Tooltips and menus open only beside a window that is on screen.
    func test_floatsNeedAVisibleWindow() {
        let window = NSWindow(contentRect: NSRect(x: 0, y: 0, width: 100, height: 100), styleMask: [.borderless], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        let panels = PDFloatPanels()
        panels.attach(window)
        panels.floats.tip("Hidden window", CGRect(x: 1, y: 1, width: 20, height: 20))
        XCTAssertTrue((window.childWindows ?? []).isEmpty)
    }

    /// A tooltip or menu sits under its button, above it when there is no room below, inside the screen.
    func test_floatPlacement() {
        let visible = NSRect(x: 0, y: 0, width: 1470, height: 919), button = NSRect(x: 1400, y: 620, width: 60, height: 26)
        let tip = PDFloatPanels.below(CGSize(width: 200, height: 24), button, in: visible)
        XCTAssertEqual(tip.maxY, button.minY - 6)
        XCTAssertEqual(tip.maxX, visible.maxX - 8, "pulled in from the right edge")
        XCTAssertEqual(PDFloatPanels.below(CGSize(width: 200, height: 24), NSRect(x: 100, y: 10, width: 60, height: 26), in: visible).minY, 36 + 6, "above when no room")
    }

    /// A notification's button pressed by keyboard opens the system's menu (arrows, Return, Esc); the drawn one stays for the mouse.
    func test_aMenuPressedByKeyboardIsTheSystems() throws {
        final class Shown: NSWindow { override var isVisible: Bool { true } }  // never ordered in
        func event(_ type: NSEvent.EventType) -> NSEvent? {
            type == .keyDown
                ? NSEvent.keyEvent(with: .keyDown, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: 0, context: nil, characters: " ", charactersIgnoringModifiers: " ", isARepeat: false, keyCode: 49)
                : NSEvent.mouseEvent(with: type, location: .zero, modifierFlags: [], timestamp: 0, windowNumber: 0, context: nil, eventNumber: 0, clickCount: 1, pressure: 0)
        }
        XCTAssertFalse(PDFloatPanels.isKey(event(.leftMouseUp)))
        XCTAssertFalse(PDFloatPanels.isKey(nil))
        let window = Shown(contentRect: NSRect(x: 100, y: 100, width: 300, height: 200), styleMask: [.borderless], backing: .buffered, defer: false)
        let panels = PDFloatPanels()
        var hover: [Bool] = [], opened: [String] = [], ran = false
        panels.attach(window) { hover.append($0) }
        panels.event = { event(.keyDown) }
        panels.popUp = { menu, _ in
            opened = menu.items.map(\.title)
            menu.performActionForItem(at: 0)
        }
        panels.floats.menu([PDMenuItem("In 1 Hour") { ran = true }, PDMenuItem("Tomorrow") {}], CGRect(x: 10, y: 10, width: 60, height: 22))
        XCTAssertEqual(opened, ["In 1 Hour", "Tomorrow"])
        XCTAssertTrue(ran)
        XCTAssertEqual(hover, [true, false], "the notification waits while it is open")
        XCTAssertNil(window.childWindows?.first, "no drawn menu")
    }
}
