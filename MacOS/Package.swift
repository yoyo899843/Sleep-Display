// swift-tools-version: 6.0
import PackageDescription

let package = Package(
    name: "CoolSleep",
    defaultLocalization: "zh-Hant",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "CoolSleep", resources: [.process("Resources")]),
        .testTarget(name: "CoolSleepTests", dependencies: ["CoolSleep"])
    ]
)
