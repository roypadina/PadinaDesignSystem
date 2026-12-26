import AppKit
import SwiftUI

/// Whose turn something is, the first of the two things colour says in every app (the other: `PDMark`, what it is): warm = it needs you, cool = it doesn't. Always shown with an icon
/// or a word too.
public enum PDRole: String, CaseIterable, Sendable, Hashable {
    /// Broken or sent back: only you can fix it.
    case fix
    /// Your move: answer, decide, a reminder that is due.
    case turn
    /// Done from your side but for one last click.
    case ready
    /// Someone or something else's move.
    case waiting
    /// Nothing to do.
    case quiet
    /// Over.
    case done
    /// Something happened; it asks for nothing.
    case news

    public var needsYou: Bool { [.fix, .turn, .ready].contains(self) }

    /// After a count in the header's legend: "3 your turn". An app may use its own words (`PDCount.words`).
    public var words: String {
        switch self {
        case .fix: "to fix"
        case .turn: "your turn"
        case .ready: "ready"
        case .waiting: "waiting"
        case .quiet: "quiet"
        case .done: "done"
        case .news: "new"
        }
    }

    /// The circle's tooltip: "Your turn".
    public var sentence: String {
        switch self {
        case .fix: "Needs a fix from you"
        case .turn: "Your turn"
        case .ready: "Ready for you"
        case .waiting: "Waiting on others"
        case .quiet: "Nothing to do"
        case .done: "Done"
        case .news: "Something new"
        }
    }
}

/// What an item is, where a list mixes kinds ("Invoice", "Message", "Job"): each mark is one shape and one colour, never a role's.
/// Give the most common kind the circle. Always with the kind's icon and word, so nobody needs the colour.
public enum PDMark: String, CaseIterable, Sendable, Hashable {
    /// Navy.
    case circle
    /// Pink.
    case square
    /// Teal, a speech bubble: something people talk in.
    case bubble
}

/// The one colour an app may choose: the filled button, links, the selection and the "new" dot. Give a deep one for light and a pale
/// one for dark; the text on it follows by itself. Put `XCTAssertEqual(PDTheme(accent: …).contrastProblems(), [])` in a test.
public struct PDAccent: Sendable, Equatable {
    public var light: UInt32, dark: UInt32
    /// Behind accent-coloured words (the tinted button), light and dark.
    public var paleLight: UInt32, paleDark: UInt32
    /// The accent under Increase Contrast.
    var highLight: UInt32, highDark: UInt32

    /// `0x2F66A8`-style colours.
    public init(light: UInt32, dark: UInt32) {
        (self.light, self.dark) = (light, dark)
        paleLight = PDContrast.mix(light, 0xFFFFFF, 0.88)
        paleDark = PDContrast.mix(dark, 0x1D253A, 0.9)
        highLight = PDContrast.step(light, toward: 0x000000, until: 7, on: [0xFFFFFF, 0xCFE6FB, 0xFFE6D9, 0xF4F9FE, paleLight])
        highDark = PDContrast.step(dark, toward: 0xFFFFFF, until: 7, on: [0x151B2B, 0x1D253A, 0x1C2540, 0x443C5C, 0x263049, paleDark])
    }

    init(light: UInt32, dark: UInt32, pale: (UInt32, UInt32), high: (UInt32, UInt32)) {
        (self.light, self.dark, paleLight, paleDark, highLight, highDark) = (light, dark, pale.0, pale.1, high.0, high.1)
    }

    /// The system's own blue.
    public static let sky = PDAccent(light: 0x2F66A8, dark: 0xA3CBF5, pale: (0xE3F0FC, 0x26314C), high: (0x224A7A, 0xBCD9F8))
}

/// Every colour the parts draw with, each for light, dark and Increase Contrast. An app changes `accent` and nothing else.
public struct PDTheme: Sendable {
    /// A role's three colours: words and symbols, the pill behind them, and the circle.
    public struct Tone: Sendable {
        public let ink: Color, pill: Color, circle: Color
    }

    /// A mark's three colours: the kind's word, the tile, and the icon on it.
    public struct MarkTone: Sendable {
        public let ink: Color, tile: Color, icon: Color
    }

    public let accent: Color, onAccent: Color, accentPale: Color

    /// The panel, a card on it, and quotes, details, soft buttons and chips on that.
    public let window = pdColor(0xFFFFFF, 0x151B2B), surface = pdColor(0xFFFFFF, 0x1D253A), soft = pdColor(0xF4F9FE, 0x263049)
    /// The header's gradient (also the Island and the group block), and the ring's empty part on it.
    public let heroTop = pdColor(0xCFE6FB, 0x1C2540), heroBottom = pdColor(0xFFE6D9, 0x443C5C), track = pdColor(0xF6FAFF, 0x3D4869)
    /// Edges and dividers: never a role's colour.
    public let stroke = pdColor(0xE0EAF5, 0x35415F)
    public let shadow = Color.black.opacity(0.22)
    public let ink = pdColor(0x2B3857, 0xEDF2FB), secondaryInk = pdColor(0x55617D, 0xB4BFD6, 0x2B3857, 0xEDF2FB)
    /// The icon in a circle: the circles are the same in light and dark.
    public let circleInk = pdColor(0x2B3857, 0x2B3857)
    /// Words on a fill in a role's ink.
    public let onTone = pdColor(0xFFFFFF, 0x151B2B)

    private let accentValues: PDAccent

    public init(accent: PDAccent = .sky) {
        accentValues = accent
        self.accent = pdColor(accent.light, accent.dark, accent.highLight, accent.highDark)
        accentPale = pdColor(accent.paleLight, accent.paleDark)
        onAccent = pdColor(PDContrast.readable(on: accent.light), PDContrast.readable(on: accent.dark), PDContrast.readable(on: accent.highLight), PDContrast.readable(on: accent.highDark))
    }

    public func tone(_ role: PDRole) -> Tone {
        switch role {
        case .fix: Self.fix
        case .turn: Self.turn
        case .ready: Self.ready
        case .waiting: Self.waiting
        case .quiet: Self.quiet
        case .done: Self.done
        case .news: Self.news
        }
    }

    public func mark(_ mark: PDMark) -> MarkTone {
        switch mark {
        case .circle: Self.navy
        case .square: Self.pink
        case .bubble: Self.teal
        }
    }

    private static let navy = MarkTone(ink: pdColor(0x2B3857, 0xEDF2FB), tile: pdColor(0x2B3857, 0xF2F5FC), icon: pdColor(0xFFFFFF, 0x2B3857))
    private static let pink = MarkTone(ink: pdColor(0x96286C, 0xF7B6DB), tile: pdColor(0xC23B87, 0xD9569A), icon: pdColor(0xFFFFFF, 0x14060F))
    private static let teal = MarkTone(ink: pdColor(0x0B6270, 0x8FDDE6), tile: pdColor(0x0F7A8A, 0x63D2DC), icon: pdColor(0xFFFFFF, 0x0E1F2A))

    // Coral, amber, mint, periwinkle, slate, lavender, blue. What a ring shows at once is told apart by every eye, colour-blind ones too (see the tests).
    private static let fix = tone(0x99452D, 0xFCC9BA, high: (0x763523, 0xFCCBBC), pill: (0xFFECE6, 0x503430), circle: 0xF4856F)
    private static let turn = tone(0x775614, 0xF8DDA3, high: (0x5D4310, 0xF8DDA3), pill: (0xFFF4DC, 0x483D25), circle: 0xF6C445)
    private static let ready = tone(0x1B6345, 0xA8EBC8, high: (0x17533A, 0xA8EBC8), pill: (0xE0F6EA, 0x1D4635), circle: 0x86DDB0)
    private static let waiting = tone(0x355A99, 0xBFD4F8, high: (0x2B487B, 0xC4D7F9), pill: (0xE7EFFC, 0x2A3A5C), circle: 0x95AEF5)
    private static let quiet = tone(0x55617D, 0xB4BFD6, high: (0x40495F, 0xCED6E4), pill: (0xEDF1F7, 0x2C3650), circle: 0xCBD5E4)
    private static let done = tone(0x5F4A99, 0xD6C8F5, high: (0x4F3E7F, 0xDCD1F7), pill: (0xF0EBFB, 0x383252), circle: 0xBFADE6)
    private static let news = tone(0x2F66A8, 0xA3CBF5, high: (0x224A7A, 0xBCD9F8), pill: (0xE3F0FC, 0x26314C), circle: 0x95AEF5)

    private static func tone(_ light: UInt32, _ dark: UInt32, high: (UInt32, UInt32), pill: (UInt32, UInt32), circle: UInt32) -> Tone {
        Tone(ink: pdColor(light, dark, high.0, high.1), pill: pdColor(pill.0, pill.1), circle: pdColor(circle, circle))
    }

    public var hero: LinearGradient { LinearGradient(colors: [heroTop, heroBottom], startPoint: .top, endPoint: .bottom) }

    /// What the accent makes unreadable, in words; empty = every text reaches 4.5:1 in light, dark and Increase Contrast.
    public func contrastProblems() -> [String] {
        var out: [String] = []
        for look in PDContrast.appearances {
            func check(_ what: String, _ text: Color, _ behind: Color) {
                let ratio = PDContrast.ratio(text, behind, look)
                if ratio < 4.5 { out.append("\(what), \(look.rawValue): \(String(format: "%.1f", ratio)):1") }
            }
            for (place, behind) in [("the panel", window), ("a card", surface), ("the soft fill", soft), ("the header's top", heroTop), ("the header's bottom", heroBottom), ("its pale fill", accentPale)] {
                check("accent on \(place)", accent, behind)
            }
            check("the filled button's words", onAccent, accent)
        }
        return out
    }
}

/// A colour for light, dark and, when given, each under Increase Contrast.
private func pdColor(_ light: UInt32, _ dark: UInt32, _ highLight: UInt32? = nil, _ highDark: UInt32? = nil) -> Color {
    Color(nsColor: NSColor(name: nil) {
        switch $0.bestMatch(from: [.aqua, .darkAqua, .accessibilityHighContrastAqua, .accessibilityHighContrastDarkAqua]) {
        case .darkAqua: PDContrast.color(dark)
        case .accessibilityHighContrastAqua: PDContrast.color(highLight ?? light)
        case .accessibilityHighContrastDarkAqua: PDContrast.color(highDark ?? dark)
        default: PDContrast.color(light)
        }
    })
}

/// Contrast, computed (WCAG): never judge a colour by eye.
public enum PDContrast {
    /// Light, dark, and both under Increase Contrast.
    public static let appearances: [NSAppearance.Name] = [.aqua, .darkAqua, .accessibilityHighContrastAqua, .accessibilityHighContrastDarkAqua]

    /// `text` on `behind`: 4.5 or more is readable.
    public static func ratio(_ text: Color, _ behind: Color, _ appearance: NSAppearance.Name) -> Double {
        ratio(luminance(resolve(text, appearance)), luminance(resolve(behind, appearance)))
    }

    static func resolve(_ color: Color, _ appearance: NSAppearance.Name) -> (Double, Double, Double) {
        var out = (0.0, 0.0, 0.0)
        NSAppearance(named: appearance)?.performAsCurrentDrawingAppearance {
            if let c = NSColor(color).usingColorSpace(.sRGB) { out = (c.redComponent, c.greenComponent, c.blueComponent) }
        }
        return out
    }

    private static func ratio(_ a: Double, _ b: Double) -> Double { (max(a, b) + 0.05) / (min(a, b) + 0.05) }
    private static func parts(_ hex: UInt32) -> (Double, Double, Double) { (Double(hex >> 16 & 0xFF) / 255, Double(hex >> 8 & 0xFF) / 255, Double(hex & 0xFF) / 255) }
    private static func luminance(_ c: (Double, Double, Double)) -> Double {
        func linear(_ v: Double) -> Double { v <= 0.03928 ? v / 12.92 : pow((v + 0.055) / 1.055, 2.4) }
        return 0.2126 * linear(c.0) + 0.7152 * linear(c.1) + 0.0722 * linear(c.2)
    }

    static func color(_ hex: UInt32) -> NSColor {
        let c = parts(hex)
        return NSColor(srgbRed: c.0, green: c.1, blue: c.2, alpha: 1)
    }

    /// White or night, whichever reads better on it.
    static func readable(on hex: UInt32) -> UInt32 {
        let behind = luminance(parts(hex))
        return ratio(1, behind) >= ratio(luminance(parts(0x151B2B)), behind) ? 0xFFFFFF : 0x151B2B
    }

    static func mix(_ a: UInt32, _ b: UInt32, _ share: Double) -> UInt32 {
        func channel(_ shift: UInt32) -> UInt32 {
            let x = Double(a >> shift & 0xFF), y = Double(b >> shift & 0xFF)
            return UInt32((x + (y - x) * share).rounded()) << shift
        }
        return channel(16) | channel(8) | channel(0)
    }

    /// `hex` moved toward black or white until it reaches `wanted` on every surface.
    static func step(_ hex: UInt32, toward end: UInt32, until wanted: Double, on surfaces: [UInt32]) -> UInt32 {
        for share in stride(from: 0, through: 1, by: 0.02) {
            let color = mix(hex, end, share)
            if surfaces.allSatisfy({ ratio(luminance(parts(color)), luminance(parts($0))) >= wanted }) { return color }
        }
        return end
    }
}

/// The rounded system font, and nothing under 11 pt.
public enum PDType {
    /// The header's sentence, and its small form once the list is scrolled.
    public static let sentence = font(21, .heavy), sentenceSmall = font(15, .heavy)
    /// A notification's sentence, and an empty state's.
    public static let headline = font(17, .bold), emptyTitle = font(16, .bold)
    /// A row's title (bold while it needs you), a slim row's, a section's heading.
    public static let title = font(14, .bold), titleCalm = font(14), slimTitle = font(13), heading = font(13, .bold)
    public static let rowTitle = font(13, .semibold)
    /// Where and when; the smallest words.
    public static let meta = font(12), small = font(11), pill = font(11.5)
    public static let button = font(12, .bold), buttonQuiet = font(12, .semibold)
    /// A code, a number to copy, a path.
    public static let code = Font.system(size: 11, weight: .medium, design: .monospaced)

    public static func font(_ size: CGFloat, _ weight: Font.Weight = .medium) -> Font { .system(size: size, weight: weight, design: .rounded) }

    /// The same for AppKit, to measure with.
    static func nsFont(_ size: CGFloat, _ weight: NSFont.Weight) -> NSFont {
        let font = NSFont.systemFont(ofSize: size, weight: weight)
        return font.fontDescriptor.withDesign(.rounded).flatMap { NSFont(descriptor: $0, size: size) } ?? font
    }
}

public enum PDSpace {
    /// Between cards, buttons and chips.
    public static let gap: CGFloat = 6
    /// Inside a card, and from a circle to its words.
    public static let inner: CGFloat = 11
    /// From the panel's edge to the header, chips and footer; cards sit 1 pt further in.
    public static let edge: CGFloat = 14, card: CGFloat = 15
}

public enum PDRadius {
    /// A quote, a chip, a card in a list, a notification's plain card, the Island and the group block, the Capsule.
    public static let quote: CGFloat = 10, chip: CGFloat = 9, inner: CGFloat = 12, card: CGFloat = 15, notice: CGFloat = 16, island: CGFloat = 20, capsule: CGFloat = 28
}

/// Motion only answers a click or a hover, and is gone under Reduce Motion (`@Environment(\.accessibilityReduceMotion)`).
public enum PDMotion {
    /// A row or a group opens: `withAnimation(PDMotion.open(reduceMotion)) { … }`.
    public static func open(_ reduceMotion: Bool) -> Animation? { reduceMotion ? nil : .easeOut(duration: 0.18) }
    /// A notification opens under the pointer, and a group block's row.
    static func notice(_ reduceMotion: Bool) -> Animation? { reduceMotion ? nil : .spring(duration: 0.3) }
    static func block(_ reduceMotion: Bool) -> Animation? { reduceMotion ? nil : .easeOut(duration: 0.2) }
}

private struct PDThemeKey: EnvironmentKey { static let defaultValue = PDTheme() }

extension EnvironmentValues {
    /// Set once on each root view when the app has its own accent: `.environment(\.pdTheme, PDTheme(accent: …))`.
    public var pdTheme: PDTheme {
        get { self[PDThemeKey.self] }
        set { self[PDThemeKey.self] = newValue }
    }
}

/// Who the parts belong to: the icon in the ring and the name on a notification.
@MainActor public enum PDApp {
    public static var name: String = (Bundle.main.object(forInfoDictionaryKey: "CFBundleDisplayName") ?? Bundle.main.object(forInfoDictionaryKey: "CFBundleName")) as? String ?? "App"
    /// nil: the app's own icon. Set it where there is none, such as a test runner.
    public static var icon: NSImage?
    static var image: NSImage { icon ?? NSApplication.shared.applicationIconImage }
}
