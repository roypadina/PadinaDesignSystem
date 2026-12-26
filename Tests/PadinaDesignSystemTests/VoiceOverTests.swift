import AppKit
import SwiftUI
import XCTest
@testable import Gallery
@testable import PadinaDesignSystem

/// What VoiceOver gets from every part of the gallery, read from windows that are never shown.
@MainActor final class VoiceOverTests: XCTestCase {
    private struct Element { let role: String, label: String, help: String, value: String, actions: [String], selected: Bool }

    /// SwiftUI builds its accessibility tree only for a client; this is how one asks.
    private func elements(_ name: String) throws -> [Element] { try elements(XCTUnwrap(Sample.all.first { $0.name == name }, name)) }

    private func elements(_ sample: Sample) throws -> [Element] {
        let view = Render.host(sample, .aqua), ask = NSSelectorFromString("accessibilitySetValue:forAttribute:")
        if NSApplication.shared.responds(to: ask) { NSApplication.shared.perform(ask, with: true as NSNumber, with: "AXEnhancedUserInterface") }
        _ = view.accessibilityHitTest(NSPoint(x: 100, y: 100))
        RunLoop.main.run(until: Date().addingTimeInterval(0.3))
        var out: [Element] = []
        func walk(_ any: Any, _ depth: Int) {
            guard depth < 60, let object = any as? NSObject else { return }
            func value(_ name: String) -> Any? {
                let get = NSSelectorFromString(name)
                return object.responds(to: get) ? object.perform(get)?.takeUnretainedValue() : nil
            }
            func text(_ names: String...) -> String { names.lazy.compactMap { value($0) as? String }.first { !$0.isEmpty } ?? "" }
            let isSelected = NSSelectorFromString("isAccessibilitySelected")
            let selected = object.responds(to: isSelected) && unsafeBitCast(object.method(for: isSelected), to: (@convention(c) (NSObject, Selector) -> Bool).self)(object, isSelected)
            out.append(Element(role: text("accessibilityRole"), label: text("accessibilityLabel", "accessibilityTitle", "accessibilityValue"), help: text("accessibilityHelp"), value: text("accessibilityValue", "accessibilityValueDescription"),
                               actions: (value("accessibilityCustomActions") as? [NSAccessibilityCustomAction] ?? []).map(\.name), selected: selected))
            for child in value("accessibilityChildren") as? [Any] ?? [] { walk(child, depth + 1) }
        }
        walk(view, 0)
        return out
    }

    /// Every button of every part has words, and a hint that says what it does (its tooltip).
    func test_everyButtonSaysWhatItDoes() throws {
        var buttons = 0
        for sample in Sample.all {
            for e in try elements(sample.name) where e.role.hasSuffix("Button") && !["AXPopUpButton", "AXRadioButton"].contains(e.role) && e.actions.isEmpty && !(e.label.isEmpty && e.help.isEmpty) {  // a card has its actions; a scroll bar's parts have nothing; a pop-up and a radio button say their value
                buttons += 1
                XCTAssertFalse(e.label.isEmpty && e.role != "AXMenuButton", "\(sample.name): \(e)")
                XCTAssertFalse(e.help.isEmpty, "\(sample.name): \(e)")
            }
        }
        XCTAssertGreaterThan(buttons, 60)
    }

    func test_theHeaderIsSpoken() throws {
        let header = try elements("header")
        XCTAssertTrue(header.contains { $0.label == "3 of 9 need you" })
        XCTAssertTrue(header.contains { $0.label == "1 to fix, 2 your turn, 4 waiting, 2 quiet. 1 to pay · 2 to answer" }, "what the ring shows, in words")
        XCTAssertTrue(header.contains { $0.label == "Refresh" && $0.value == "2 min ago · 3 new" && $0.help == "Refresh now (⌘R)" })
    }

    /// A closed row is one element: its words, its state, and its buttons as actions.
    func test_aRowIsOneElement() throws {
        let rows = try elements("rows")
        let invoice = try XCTUnwrap(rows.first { $0.label.contains("Invoice from the print shop") && $0.role == "AXButton" })
        XCTAssertEqual(invoice.label, "Invoice, New, Invoice from the print shop is overdue, Print shop #1042, Work, Overdue since Monday, 2d. First: Pay it, or ask for a new date")
        XCTAssertEqual(invoice.value, "Collapsed")
        XCTAssertEqual(Set(invoice.actions), ["Open", "Pay Invoice", "Dismiss"])
        let state = try elements("rows-dense")
        XCTAssertTrue(state.contains { $0.label.hasSuffix("3h. Starts at 02:00") }, "what goes on is said")
        let ended = try elements("rows-ended")
        XCTAssertTrue(ended.contains { $0.label.hasSuffix("5m. Answer sent 13:53") && $0.actions.contains("Reply") }, "and how it ended")
    }

    /// A chip says it is chosen, and that something in it is new. A row that does nothing on a click is no button.
    func test_chipsAndPlainRows() throws {
        let chips = try elements("chips")
        XCTAssertTrue(chips.contains { $0.label == "Messages, 5, something new" }, "\(chips.map(\.label))")
        XCTAssertEqual(chips.filter(\.selected).map(\.label), ["Need Me, 3"])
        let plain = try elements(Sample("plain", 400, 90) { PDRow(Sample.backup) })
        let row = try XCTUnwrap(plain.first { $0.label.hasPrefix("Job, Back up the photo library") })
        XCTAssertNotEqual(row.role, "AXButton")
        XCTAssertEqual(row.value, "")
    }

    /// A problem's strip says it is a warning; its button stays its own element.
    func test_aBannerSaysWarning() throws {
        let banner = try elements("banner")
        XCTAssertTrue(banner.contains { $0.label == "Warning" }, "\(banner.map(\.label))")
        XCTAssertTrue(banner.contains { $0.role == "AXButton" && $0.label == "Sign In…" })
        let note = try elements(Sample("note", 430, 60) { PDBanner("Two new lists", role: .waiting) { EmptyView() } })
        XCTAssertFalse(note.contains { $0.label == "Warning" }, "only a problem is a warning")
    }

    /// A notification's code and quote are buttons only when the app says how to copy them.
    func test_aNoticesCodeAndQuoteCanBeCopied() throws {
        func buttons(copy: Bool) throws -> [String] {
            var n = PDNotice("Question", role: .turn, symbol: "questionmark")
            (n.title, n.code, n.codeLabel, n.quote) = ("Seeds", .init("A1B2", symbol: "number"), "Order", "Which one?")
            if copy { n.copy = { _ in } }
            return try elements(Sample("copy", 468, 260) { PDNoticeView(n, style: .island, onDismiss: {}) }).filter { $0.role == "AXButton" && $0.help.hasPrefix("Copy") }.map(\.help)
        }
        XCTAssertEqual(Set(try buttons(copy: true)), ["Copy", "Copy this text"])
        XCTAssertEqual(try buttons(copy: false), [])
    }

    /// A window's row is one element for its words, its buttons follow; a row that opens a window is not "collapsed".
    func test_aWindowsRow() throws {
        let cards = try elements("list-card")
        XCTAssertTrue(cards.contains { $0.label == "Person, Sam Rivers, Two open chats" })
        XCTAssertEqual(cards.filter { $0.role == "AXButton" }.map(\.label), ["Rename…", "Remove…", "Rename…"])
        XCTAssertTrue(try elements("sheet").contains { $0.label == "Copied. Paste it into the chat." })
        let opens = try XCTUnwrap(try elements(Sample("opens", 400, 90) { PDRow(Sample.backup, expands: false) {} }).first { $0.label.hasPrefix("Job, Back up the photo library") })
        XCTAssertEqual(opens.role, "AXButton")
        XCTAssertEqual(opens.value, "")
    }

    /// An open row holds its details: the main button first.
    func test_anOpenRow() throws {
        let open = try elements("row-open")
        XCTAssertEqual(open.filter { $0.role == "AXButton" || $0.role == "AXMenuButton" }.map(\.label).filter { ["Reply", "More answers", "Open", "Mark as Read", "Remind…"].contains($0) },
                       ["Reply", "More answers", "Open", "Mark as Read", "Remind…"])
        XCTAssertTrue(open.contains { $0.label == "Sam asked for the blue folder, 5 min ago." })
    }

    /// The main step is there on a closed notification too, in every style.
    func test_noticesKeepTheMainStep() throws {
        for name in ["notice-island", "notice-hairline", "notice-capsule", "notice-capsule-open"] {
            let found = try elements(name)
            XCTAssertTrue(found.contains { $0.role == "AXButton" && $0.label == "Reply" && $0.help == "Write an answer to Sam" }, name)
            XCTAssertTrue(found.contains { $0.label == "Close" }, name)
        }
        let group = try elements("notice-group")
        XCTAssertTrue(group.contains { $0.label == "Send Mail" }, "a closed row's step")
        XCTAssertTrue(group.contains { $0.label == "Close Parcel with the new lamp" })
    }

    /// A setting is said once, by its control, with its value and the words under it; pages, groups and steps are headings.
    func test_aSettingIsSaidOnce() throws {
        let page = try elements("settings")
        for name in ["Open at Login", "Show in the Menu Bar", "Look for news", "First", "Address", "Key"] {
            XCTAssertEqual(page.filter { $0.label == name && $0.role != "AXGroup" }.count, 1, "\(name): \(page.filter { $0.label == name })")
        }
        XCTAssertTrue(page.contains { $0.label == "Show in the Menu Bar" && $0.help == "Off: open Harbor from Applications" }, "\(page.filter { $0.label.hasPrefix("Show") })")
        XCTAssertTrue(page.contains { $0.label == "First" && $0.value == "80%" }, "\(page.filter { $0.label == "First" })")
        for name in ["General", "Checking", "Warnings", "Server"] { XCTAssertTrue(page.contains { $0.role == "AXHeading" && $0.label == name }, "\(name) is a heading") }
        XCTAssertTrue(page.contains { $0.label.hasPrefix("The key is kept in the Keychain") && $0.label.hasSuffix("says so in the panel.") }, "a folded explanation is read whole")
        XCTAssertTrue(try elements("settings-states").contains { $0.label == "Problem: The shop did not accept this key" })
        let steps = try elements("setup-sheet")
        XCTAssertTrue(steps.contains { $0.label == "Step 1, done: Install the tool" })
        XCTAssertTrue(steps.contains { $0.label == "Step 2: Sign in once, in Terminal" })
        let people = try elements("settings-list")
        XCTAssertTrue(people.contains { $0.role == "AXMenuButton" && $0.help == "Add Person" })
        XCTAssertTrue(people.contains { $0.label == "Remove Person" })
    }

    /// Every picture has something on it, light and dark, and the two differ.
    /// Where closing does more than close, the ✕ and "Close All" say what.
    func test_theCloseButtonsOwnWords() throws {
        let lone = try elements("notice-own-close")
        XCTAssertTrue(lone.contains { $0.label == "Decline Question" && $0.help == "Decline: Sam is told you will not answer" }, "\(lone.map(\.label))")
        XCTAssertFalse(lone.contains { $0.label == "Close" })
        var group = Sample.group
        group.close = PDNoticeAction("Decline All", tip: "Decline every question", run: {})
        group.rows[1].close = PDNoticeAction("Decline", symbol: "xmark", tip: "Decline this one", run: {})
        let block = try elements(Sample("group", 480, 500) { PDNoticeView(group, style: .group, onDismiss: {}) })
        XCTAssertTrue(block.contains { $0.label == "Decline All" && $0.help == "Decline every question" })
        XCTAssertTrue(block.contains { $0.label == "Decline Draft: agenda for the spring meeting" })
        XCTAssertTrue(block.contains { $0.label == "Close Parcel with the new lamp" }, "the others keep theirs")
    }

    func test_everyPartDraws() throws {
        for sample in Sample.all {
            let pictures = try [NSAppearance.Name.aqua, .darkAqua].map { try XCTUnwrap(Render.picture(sample, $0)) }
            for picture in pictures {
                var seen = Set<[Int]>()
                for y in stride(from: 0, to: picture.pixelsHigh, by: 6) { for x in stride(from: 0, to: picture.pixelsWide, by: 6) { var p = [0, 0, 0, 0]; picture.getPixel(&p, atX: x, y: y); seen.insert(p) } }
                XCTAssertGreaterThan(seen.count, 6, sample.name)
            }
            XCTAssertNotEqual(pictures[0].representation(using: .png, properties: [:]), pictures[1].representation(using: .png, properties: [:]), sample.name)
        }
    }
}
