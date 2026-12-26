import AppKit

// swift run Gallery <folder> [part…]: every part, light and dark, as <part>-light.png and <part>-dark.png.
let arguments = CommandLine.arguments.dropFirst()
guard let folder = arguments.first else {
    FileHandle.standardError.write(Data("usage: swift run Gallery <folder> [part…]\n".utf8))
    exit(2)
}
MainActor.assumeIsolated {
    _ = NSApplication.shared
    NSApp.setActivationPolicy(.prohibited)  // no Dock icon, nothing on screen
    Render.dressUp()
    let url = URL(fileURLWithPath: folder), wanted = Set(arguments.dropFirst())
    do {
        try FileManager.default.createDirectory(at: url, withIntermediateDirectories: true)
        var count = 0
        for sample in Sample.all where wanted.isEmpty || wanted.contains(sample.name) {
            for (mode, appearance) in [("light", NSAppearance.Name.aqua), ("dark", .darkAqua)] {
                guard let png = Render.picture(sample, appearance)?.representation(using: .png, properties: [:]) else { throw CocoaError(.fileWriteUnknown) }
                try png.write(to: url.appendingPathComponent("\(sample.name)-\(mode).png"))
                count += 1
            }
        }
        print("\(count) pictures in \(url.path)")
        exit(count > 0 ? 0 : 1)
    } catch {
        FileHandle.standardError.write(Data("\(error.localizedDescription)\n".utf8))
        exit(1)
    }
}
