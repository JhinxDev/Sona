import AppKit
import SwiftUI

/// Sona's colours and type: deep purple on a calm neutral base, right in light and in dark.
/// Each colour also has a stronger form for "Increase contrast".
enum Theme {
    static let canvas = adaptive(light: 0xFBF9F8, dark: 0x0E0B14)
    static let panel = adaptive(light: 0xF3EFF2, dark: 0x181320)
    /// Places to read or write text.
    static let field = adaptive(light: 0xFFFFFF, dark: 0x181320)
    static let line = adaptive(light: 0xE0DAE3, dark: 0x2B2437, strongLight: 0x857D8F, strongDark: 0x8A819A)
    static let text = adaptive(light: 0x1C1722, dark: 0xFAF7FF, strongLight: 0x000000, strongDark: 0xFFFFFF)
    static let secondary = adaptive(light: 0x585063, dark: 0xC3BCD0, strongLight: 0x2E2836, strongDark: 0xE8E4F0)
    static let accent = adaptive(light: 0x68418E, dark: 0xC4A6FF, strongLight: 0x492B68, strongDark: 0xDECBFF)
    /// Behind white text: main buttons and switches.
    static let filled = adaptive(light: 0x68418E, dark: 0x68418E, strongLight: 0x492B68, strongDark: 0x7A4DA8)
    static let success = adaptive(light: 0x1B7343, dark: 0x7ED9A6, strongLight: 0x0F5230, strongDark: 0xA8ECC5)
    static let warning = adaptive(light: 0x855400, dark: 0xF2C26B, strongLight: 0x5C3A00, strongDark: 0xFFD995)
    static let danger = adaptive(light: 0xB3261E, dark: 0xFF8A85, strongLight: 0x8C1D18, strongDark: 0xFFB3AF)

    static let title = Font.system(size: 22, weight: .semibold)
    static let heading = Font.system(size: 15, weight: .semibold)
    static let body = Font.system(size: 14)
    static let detail = Font.system(size: 13)
    static let small = Font.system(size: 12)

    private static func adaptive(light: Int, dark: Int, strongLight: Int? = nil, strongDark: Int? = nil) -> Color {
        Color(nsColor: NSColor(name: nil) { appearance in
            let names: [NSAppearance.Name] = [
                .aqua, .darkAqua, .accessibilityHighContrastAqua, .accessibilityHighContrastDarkAqua
            ]
            switch appearance.bestMatch(from: names) ?? .aqua {
            case .darkAqua: return rgb(dark)
            case .accessibilityHighContrastAqua: return rgb(strongLight ?? light)
            case .accessibilityHighContrastDarkAqua: return rgb(strongDark ?? dark)
            default: return rgb(light)
            }
        })
    }

    private static func rgb(_ hex: Int) -> NSColor {
        NSColor(
            srgbRed: CGFloat((hex >> 16) & 0xFF) / 255, green: CGFloat((hex >> 8) & 0xFF) / 255,
            blue: CGFloat(hex & 0xFF) / 255, alpha: 1)
    }
}

extension View {
    /// The one main action of a screen: filled deep purple with white text in both appearances.
    @ViewBuilder
    func prominent(_ isProminent: Bool = true) -> some View {
        if isProminent {
            buttonStyle(.borderedProminent).tint(Theme.filled)
        } else {
            self
        }
    }

    /// A text area: its own surface and a thin edge.
    func fieldSurface() -> some View {
        background(Theme.field, in: .rect(cornerRadius: 10))
            .overlay { RoundedRectangle(cornerRadius: 10).strokeBorder(Theme.line) }
    }
}
