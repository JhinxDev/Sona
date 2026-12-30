import Foundation

/// Where the keyboard focus was at one moment: when a dictation started, or when it ended.
public struct TargetSnapshot: Sendable, Equatable {
    public var processID: Int32
    public var bundleID: String?
    public var appName: String
    /// Identifies the focused field, when the app tells.
    public var fieldToken: Int?
    /// Whether the focused element takes text; nil when unknown.
    public var isEditable: Bool?
    public var isSecure: Bool
    /// Identifies the page or document in front, when known.
    public var pageKey: String?

    public init(processID: Int32, bundleID: String? = nil, appName: String, fieldToken: Int? = nil,
                isEditable: Bool? = nil, isSecure: Bool = false, pageKey: String? = nil) {
        self.processID = processID
        self.bundleID = bundleID
        self.appName = appName
        self.fieldToken = fieldToken
        self.isEditable = isEditable
        self.isSecure = isSecure
        self.pageKey = pageKey
    }
}

/// Whether finished text may be pasted, or must be kept in Sona, and why.
public enum DeliveryDecision: Sendable, Equatable {
    case paste
    case keep(Reason)

    public enum Reason: String, Sendable, CaseIterable {
        case autoPasteOff, noPermission, noTarget, appChanged, fieldChanged, pageChanged, passwordField, notEditable, ownWindow
        /// Another key was still down, which would turn Command+V into another command.
        case keysHeld
    }

    /// A password field at either end is never pasted into. A field or page known at both ends must
    /// match; unknown at either end, the same app is enough. Only a known "not editable" keeps.
    public static func decide(start: TargetSnapshot?, end: TargetSnapshot?, preferences: Preferences,
                              canPost: Bool, ownProcessID: Int32) -> DeliveryDecision {
        guard preferences.autoPaste else { return .keep(.autoPasteOff) }
        guard canPost else { return .keep(.noPermission) }
        guard let start, let end else { return .keep(.noTarget) }
        if start.isSecure || end.isSecure { return .keep(.passwordField) }
        if end.processID == ownProcessID { return .keep(.ownWindow) }
        if start.processID != end.processID { return .keep(.appChanged) }
        if let before = start.pageKey, let after = end.pageKey, before != after { return .keep(.pageChanged) }
        if let before = start.fieldToken, let after = end.fieldToken, before != after { return .keep(.fieldChanged) }
        if end.isEditable == false { return .keep(.notEditable) }
        return .paste
    }
}
