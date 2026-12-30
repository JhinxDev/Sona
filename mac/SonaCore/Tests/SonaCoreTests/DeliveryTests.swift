import Testing
@testable import SonaCore

struct DeliveryCase: Sendable, CustomTestStringConvertible {
    var name: String
    var start: TargetSnapshot?
    var end: TargetSnapshot?
    var autoPaste = true
    var canPost = true
    var expected: DeliveryDecision

    var testDescription: String { name }
}

private let ownProcess: Int32 = 99

private func target(_ process: Int32 = 1, field: Int? = 10, page: String? = "page-a", editable: Bool? = true,
                    secure: Bool = false) -> TargetSnapshot {
    TargetSnapshot(processID: process, bundleID: "com.example.app", appName: "Example", fieldToken: field,
                   isEditable: editable, isSecure: secure, pageKey: page)
}

private let cases: [DeliveryCase] = [
    DeliveryCase(name: "same place", start: target(), end: target(), expected: .paste),
    DeliveryCase(name: "nothing known but the app", start: target(field: nil, page: nil, editable: nil),
                 end: target(field: nil, page: nil, editable: nil), expected: .paste),
    DeliveryCase(name: "field unknown at the start", start: target(field: nil), end: target(field: 11), expected: .paste),
    DeliveryCase(name: "field unknown at the end", start: target(), end: target(field: nil), expected: .paste),
    DeliveryCase(name: "page unknown at one end", start: target(page: nil), end: target(page: "page-b"), expected: .paste),
    DeliveryCase(name: "editable unknown at the end", start: target(), end: target(editable: nil), expected: .paste),
    DeliveryCase(name: "not editable at the start only", start: target(editable: false), end: target(), expected: .paste),
    DeliveryCase(name: "other field", start: target(), end: target(field: 11), expected: .keep(.fieldChanged)),
    DeliveryCase(name: "other page", start: target(), end: target(page: "page-b"), expected: .keep(.pageChanged)),
    DeliveryCase(name: "other page and field", start: target(), end: target(field: 11, page: "page-b"), expected: .keep(.pageChanged)),
    DeliveryCase(name: "other app", start: target(1), end: target(2), expected: .keep(.appChanged)),
    DeliveryCase(name: "not editable at the end", start: target(), end: target(editable: false), expected: .keep(.notEditable)),
    DeliveryCase(name: "password at the start", start: target(secure: true), end: target(), expected: .keep(.passwordField)),
    DeliveryCase(name: "password at the end", start: target(), end: target(secure: true), expected: .keep(.passwordField)),
    DeliveryCase(name: "password in another app", start: target(1), end: target(2, secure: true), expected: .keep(.passwordField)),
    DeliveryCase(name: "Sona in front at both ends", start: target(ownProcess), end: target(ownProcess), expected: .keep(.ownWindow)),
    DeliveryCase(name: "Sona in front at the end", start: target(), end: target(ownProcess), expected: .keep(.ownWindow)),
    DeliveryCase(name: "Sona in front at the start only", start: target(ownProcess), end: target(), expected: .keep(.appChanged)),
    DeliveryCase(name: "no start", start: nil, end: target(), expected: .keep(.noTarget)),
    DeliveryCase(name: "no end", start: target(), end: nil, expected: .keep(.noTarget)),
    DeliveryCase(name: "auto paste off", start: target(), end: target(), autoPaste: false, expected: .keep(.autoPasteOff)),
    DeliveryCase(name: "auto paste off wins", start: nil, end: nil, autoPaste: false, canPost: false, expected: .keep(.autoPasteOff)),
    DeliveryCase(name: "no permission", start: target(), end: target(), canPost: false, expected: .keep(.noPermission)),
    DeliveryCase(name: "no permission explains a missing target", start: nil, end: nil, canPost: false, expected: .keep(.noPermission))
]

@Suite struct DeliveryTests {
    @Test(arguments: cases)
    func decides(_ testCase: DeliveryCase) {
        var preferences = Preferences()
        preferences.autoPaste = testCase.autoPaste
        let decision = DeliveryDecision.decide(start: testCase.start, end: testCase.end, preferences: preferences,
                                               canPost: testCase.canPost, ownProcessID: ownProcess)
        #expect(decision == testCase.expected)
    }

    @Test func everyReasonIsCovered() {
        let covered = Set(cases.compactMap { testCase -> DeliveryDecision.Reason? in
            if case .keep(let reason) = testCase.expected { reason } else { nil }
        })
        // Whether keys are held is only known right before Command+V, so the app decides that one.
        #expect(covered == Set(DeliveryDecision.Reason.allCases).subtracting([.keysHeld]))
    }
}
