// swift-tools-version: 5.9

import PackageDescription

let package = Package(
    name: "PadinaDesignSystem",
    platforms: [.macOS(.v14)],
    products: [
        .library(name: "PadinaDesignSystem", targets: ["PadinaDesignSystem"])
    ],
    targets: [
        // No dependencies and no resources: apps built with plain `swiftc` can use it too (Scripts/build-module.sh).
        .target(name: "PadinaDesignSystem"),
        // `swift run Gallery <folder>`: every part as a picture. Not a product, so an app never builds it.
        .executableTarget(name: "Gallery", dependencies: ["PadinaDesignSystem"]),
        .testTarget(name: "PadinaDesignSystemTests", dependencies: ["PadinaDesignSystem", "Gallery"]),
    ]
)
