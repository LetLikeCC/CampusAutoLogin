import AppKit

guard CommandLine.arguments.count >= 2 else {
    fputs("Usage: generate_icon.swift <output_png_path>\n", stderr)
    exit(2)
}

let outputPath = CommandLine.arguments[1]
let size = NSSize(width: 1024, height: 1024)

// 使用 NSImage(size:flipped:drawingHandler:) 替代已废弃的 lockFocus()，兼容 macOS 12 ~ 27+
let image = NSImage(size: size, flipped: false) { rect in
    if let ctx = NSGraphicsContext.current?.cgContext {
        ctx.setAllowsAntialiasing(true)
        ctx.setShouldAntialias(true)
    }

    let inset: CGFloat = 96
    let bgRect = NSRect(x: inset, y: inset, width: rect.width - inset * 2, height: rect.height - inset * 2)
    let bgPath = NSBezierPath(roundedRect: bgRect, xRadius: 196, yRadius: 196)
    let gradient = NSGradient(
        starting: NSColor(calibratedRed: 0.22, green: 0.51, blue: 0.96, alpha: 1.0),
        ending: NSColor(calibratedRed: 0.12, green: 0.32, blue: 0.85, alpha: 1.0)
    )
    gradient?.draw(in: bgPath, angle: -90)

    if let symbol = NSImage(systemSymbolName: "wifi", accessibilityDescription: nil) {
        let config = NSImage.SymbolConfiguration(pointSize: 420, weight: .bold)
        let styled = symbol.withSymbolConfiguration(config) ?? symbol
        let tinted = NSImage(size: styled.size, flipped: false) { symRect in
            NSColor.white.set()
            styled.draw(in: symRect, from: .zero, operation: .sourceOver, fraction: 1.0)
            symRect.fill(using: .sourceAtop)
            return true
        }

        let drawRect = NSRect(
            x: (rect.width - tinted.size.width) / 2.0,
            y: (rect.height - tinted.size.height) / 2.0 + 10,
            width: tinted.size.width,
            height: tinted.size.height
        )
        tinted.draw(in: drawRect)
    }
    return true
}

guard let tiff = image.tiffRepresentation,
      let rep = NSBitmapImageRep(data: tiff),
      let pngData = rep.representation(using: .png, properties: [:]) else {
    fputs("Failed to encode PNG icon\n", stderr)
    exit(1)
}

try pngData.write(to: URL(fileURLWithPath: outputPath))
