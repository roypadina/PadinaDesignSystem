import AppKit
import PadinaDesignSystem
import SwiftUI

/// Pictures without a window on screen.
@MainActor enum Render {
    /// The gallery's made-up app.
    static func dressUp() {
        PDApp.name = "Harbor"
        PDApp.icon = NSImage(size: NSSize(width: 256, height: 256), flipped: false) { rect in
            let shape = NSBezierPath(roundedRect: rect.insetBy(dx: 20, dy: 20), xRadius: 50, yRadius: 50)
            NSGradient(starting: NSColor(srgbRed: 0.36, green: 0.67, blue: 0.9, alpha: 1), ending: NSColor(srgbRed: 0.13, green: 0.36, blue: 0.62, alpha: 1))?.draw(in: shape, angle: -90)
            NSColor.white.setStroke()
            for y in [100.0, 132, 164] {  // three waves
                let wave = NSBezierPath()
                (wave.lineWidth, wave.lineCapStyle) = (14, .round)
                wave.move(to: NSPoint(x: 66, y: y))
                wave.curve(to: NSPoint(x: 128, y: y), controlPoint1: NSPoint(x: 86, y: y + 26), controlPoint2: NSPoint(x: 108, y: y + 26))
                wave.curve(to: NSPoint(x: 190, y: y), controlPoint1: NSPoint(x: 148, y: y - 26), controlPoint2: NSPoint(x: 170, y: y - 26))
                wave.stroke()
            }
            return true
        }
    }

    /// Looks like the window in front without being it: the system draws its controls grey anywhere else.
    final class FrontWindow: NSWindow {
        override var isKeyWindow: Bool { true }
        override var isMainWindow: Bool { true }
        @objc func _hasActiveAppearance() -> Bool { true }
        @objc func _hasKeyAppearance() -> Bool { true }
        @objc func hasKeyAppearance() -> Bool { true }
    }

    /// The sample in a window that is never shown, laid out.
    static func host(_ sample: Sample, _ appearance: NSAppearance.Name) -> NSView {
        let host = NSHostingView(rootView: Stage(sample: sample).environment(\.controlActiveState, .key))
        host.frame = NSRect(origin: .zero, size: sample.size)
        let window = (sample.front ? FrontWindow.self : NSWindow.self).init(contentRect: host.frame, styleMask: [.borderless], backing: .buffered, defer: false)
        window.isReleasedWhenClosed = false
        window.appearance = NSAppearance(named: appearance)
        window.contentView = host
        host.layoutSubtreeIfNeeded()
        RunLoop.main.run(until: Date().addingTimeInterval(0.2))
        return host
    }

    static func picture(_ sample: Sample, _ appearance: NSAppearance.Name) -> NSBitmapImageRep? {
        let host = host(sample, appearance), scale = 2
        guard let rep = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: Int(sample.size.width) * scale, pixelsHigh: Int(sample.size.height) * scale, bitsPerSample: 8,
                                         samplesPerPixel: 4, hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0) else { return nil }
        rep.size = sample.size
        host.cacheDisplay(in: host.bounds, to: rep)
        return rep
    }

    private struct Stage: View {
        let sample: Sample
        @Environment(\.pdTheme) private var theme
        @Environment(\.colorScheme) private var scheme
        var body: some View {
            sample.view.frame(width: sample.size.width, height: sample.size.height, alignment: .top)
                .background(sample.desktop ? Color(white: scheme == .dark ? 0.2 : 0.86) : theme.window)
        }
    }
}
