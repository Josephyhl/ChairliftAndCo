// Draws the pointer's pictures side by side into one transparent strip, each with a soft shadow.
// swift draw.swift <out.png> <pixels to a point> <a.svg> <b.svg> …   (every picture is 40 by 40 points)
import AppKit

let points = 40.0, out = CommandLine.arguments[1], scale = Double(CommandLine.arguments[2])!, files = CommandLine.arguments[3...]
let side = Int(points * scale)
let strip = NSBitmapImageRep(bitmapDataPlanes: nil, pixelsWide: side * files.count, pixelsHigh: side, bitsPerSample: 8, samplesPerPixel: 4,
                             hasAlpha: true, isPlanar: false, colorSpaceName: .deviceRGB, bytesPerRow: 0, bitsPerPixel: 0)!
let context = NSGraphicsContext(bitmapImageRep: strip)!
NSGraphicsContext.current = context
let g = context.cgContext
for (i, file) in files.enumerated() {
    guard let picture = NSImage(contentsOfFile: file) else { fatalError("cannot read \(file)") }
    let place = NSRect(x: Double(i * side), y: 0, width: Double(side), height: Double(side))
    g.saveGState()
    g.clip(to: place)
    g.setShadow(offset: CGSize(width: 0, height: -1.1 * scale), blur: 2.2 * scale, color: NSColor(deviceRed: 0.06, green: 0.12, blue: 0.23, alpha: 0.42).cgColor)
    g.beginTransparencyLayer(auxiliaryInfo: nil) // one shadow for the whole picture, not one for each of its shapes
    picture.draw(in: place)
    g.endTransparencyLayer()
    g.restoreGState()
}

try! strip.representation(using: .png, properties: [:])!.write(to: URL(fileURLWithPath: out))
