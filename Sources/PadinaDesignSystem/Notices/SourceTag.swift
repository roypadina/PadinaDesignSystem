import SwiftUI

/// Names the app on every notification, since they look alike: its icon and name, top left.
struct SourceTag: View {
    @Environment(\.pdTheme) private var theme

    var body: some View {
        HStack(spacing: 5) {
            Image(nsImage: PDApp.image).resizable().interpolation(.high)
                .frame(width: 15, height: 15)
                .accessibilityHidden(true)
            Text(verbatim: PDApp.name).font(PDType.small.weight(.semibold))
                .foregroundStyle(theme.secondaryInk)
                .fixedSize()
        }
    }

    /// The "·" between the tag and the row's first item.
    static func dot(_ size: CGFloat) -> some View { Dot(size: size) }

    private struct Dot: View {
        let size: CGFloat
        @Environment(\.pdTheme) private var theme
        var body: some View { Text(verbatim: "·").font(.system(size: size, weight: .semibold)).foregroundStyle(theme.secondaryInk).accessibilityHidden(true) }
    }
}
