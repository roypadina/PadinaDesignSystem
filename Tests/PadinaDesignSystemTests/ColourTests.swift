import AppKit
import SwiftUI
import XCTest
@testable import Gallery
@testable import PadinaDesignSystem

@MainActor final class ColourTests: XCTestCase {
    private let theme = PDTheme()

    func test_theFormula() {
        XCTAssertEqual(PDContrast.ratio(.white, .black, .aqua), 21, accuracy: 0.01)
        XCTAssertEqual(PDContrast.ratio(theme.ink, theme.ink, .darkAqua), 1, accuracy: 0.001)
        XCTAssertGreaterThan(PDContrast.ratio(theme.ink, theme.window, .aqua), 4.5)
        XCTAssertNotEqual(PDContrast.resolve(theme.ink, .aqua).0, PDContrast.resolve(theme.ink, .darkAqua).0, "colours follow the appearance")
    }

    /// Every text on every surface it is drawn on: 4.5:1, and 7:1 under Increase Contrast.
    func test_everyTextIsReadable() {
        for look in PDContrast.appearances {
            let least = look.rawValue.contains("HighContrast") ? 7 : 4.5
            func check(_ what: String, _ text: Color, _ behind: Color) { XCTAssertGreaterThanOrEqual(PDContrast.ratio(text, behind, look), least - 0.005, "\(look.rawValue): \(what)") }
            for (place, behind) in [("panel", theme.window), ("card", theme.surface), ("soft", theme.soft), ("header top", theme.heroTop), ("header bottom", theme.heroBottom)] {
                check("ink on \(place)", theme.ink, behind)
                check("secondaryInk on \(place)", theme.secondaryInk, behind)
                check("accent on \(place)", theme.accent, behind)
                for mark in PDMark.allCases { XCTAssertGreaterThanOrEqual(PDContrast.ratio(theme.mark(mark).ink, behind, look), 4.5, "\(look.rawValue): \(mark)'s word on \(place)") }
            }
            check("the filled button", theme.onAccent, theme.accent)
            check("the tinted button", theme.accent, theme.accentPale)
            for role in PDRole.allCases {
                let tone = theme.tone(role)
                check("\(role) on its pill", tone.ink, tone.pill)
                check("\(role) on a card", tone.ink, theme.surface)
                check("words on \(role)", theme.onTone, tone.ink)
                XCTAssertGreaterThanOrEqual(PDContrast.ratio(theme.circleInk, tone.circle, look), 4.5, "\(look.rawValue): the icon in the \(role) circle, the words on its filled pill")
            }
            for mark in PDMark.allCases {
                XCTAssertGreaterThanOrEqual(PDContrast.ratio(theme.mark(mark).icon, theme.mark(mark).tile, look), 4.5, "\(look.rawValue): the icon on the \(mark) tile")
                XCTAssertGreaterThanOrEqual(PDContrast.ratio(theme.mark(mark).tile, theme.surface, look), 3, "\(look.rawValue): the \(mark) tile on a card")
            }
            for (place, behind) in [("top", theme.heroTop), ("bottom", theme.heroBottom)] { check("the offline line on the header's \(place)", theme.tone(.fix).ink, behind) }
        }
    }

    func test_anAccentIsChecked() {
        XCTAssertEqual(theme.contrastProblems(), [])
        XCTAssertEqual(PDTheme(accent: Sample.green).contrastProblems(), [])
        let pale = PDTheme(accent: PDAccent(light: 0xF6C445, dark: 0x5D4310)).contrastProblems()
        XCTAssertTrue(pale.contains { $0.contains("accent on the panel") }, "\(pale)")
        for look in PDContrast.appearances { XCTAssertGreaterThanOrEqual(PDContrast.ratio(PDTheme(accent: Sample.green).onAccent, Sample.green.color, look), 4.5) }
    }

    /// The colours a ring shows at once stay apart for every eye (6 or more, with words beside them). Not `.done` beside `.waiting`, which look alike to
    /// red-blind eyes, nor `.news` beside `.waiting`, which share a circle: the guide says to count only one, and an icon and a word tell them apart.
    func test_circlesStayApartForColourBlindEyes() {
        let roles = PDRole.allCases.filter { $0 != .news }
        // Machado 2009, full deficiency, on linear RGB.
        let eyes: [(String, [[Double]])] = [
            ("usual", [[1, 0, 0], [0, 1, 0], [0, 0, 1]]),
            ("protan", [[0.152286, 1.052583, -0.204868], [0.114503, 0.786281, 0.099216], [-0.003882, -0.048116, 1.051998]]),
            ("deutan", [[0.367322, 0.860646, -0.227968], [0.280085, 0.672501, 0.047413], [-0.011820, 0.042940, 0.968881]]),
            ("tritan", [[1.255528, -0.076749, -0.178779], [-0.078411, 0.930809, 0.147602], [0.004733, 0.691367, 0.303900]]),
        ]
        func lab(_ color: Color, _ eye: [[Double]]) -> [Double] {
            let c = PDContrast.resolve(color, .aqua), rgb = [c.0, c.1, c.2].map { $0 <= 0.04045 ? $0 / 12.92 : pow(($0 + 0.055) / 1.055, 2.4) }
            func by(_ m: [[Double]], _ v: [Double]) -> [Double] { m.map { zip($0, v).reduce(0) { $0 + $1.0 * $1.1 } } }
            let seen = by(eye, rgb).map { max(0, $0) }
            let lms = by([[0.4122214708, 0.5363325363, 0.0514459929], [0.2119034982, 0.6806995451, 0.1073969566], [0.0883024619, 0.2817188376, 0.6299787005]], seen).map { cbrt($0) }
            return by([[0.2104542553, 0.7936177850, -0.0040720468], [1.9779984951, -2.4285922050, 0.4505937099], [0.0259040371, 0.7827717662, -0.8086757660]], lms)
        }
        for (name, eye) in eyes {
            for (i, a) in roles.enumerated() {
                for b in roles[(i + 1)...] where a.needsYou || b != .done {
                    let x = lab(theme.tone(a).circle, eye), y = lab(theme.tone(b).circle, eye)
                    let apart = 100 * sqrt(zip(x, y).reduce(0) { $0 + pow($1.0 - $1.1, 2) })
                    XCTAssertGreaterThan(apart, 6, "\(name): \(a) and \(b)")
                }
            }
        }
    }
}

private extension PDAccent { @MainActor var color: Color { PDTheme(accent: self).accent } }
