import Testing
@testable import SonaCore

private typealias Action = HoldGesture.Action
private let nothing = HoldGesture.Action.none

@Suite struct HoldGestureTests {
    /// Two quick taps: recording hands-free, key released.
    private func handsFree() -> HoldGesture {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        _ = gesture.keyUp(at: 60)
        _ = gesture.keyDown(at: 140)
        #expect(gesture.keyUp(at: 190) == Action.begin(handsFree: true))
        return gesture
    }

    private func holding() -> HoldGesture {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        #expect(gesture.tick(at: 200) == Action.begin(handsFree: false))
        return gesture
    }

    @Test func holdBeginsAfterTwoHundredMillisecondsAndReleaseFinishes() {
        var gesture = HoldGesture(mode: .hold)
        #expect(gesture.nextDeadline == nil)
        #expect(gesture.keyDown(at: 1000) == nothing)
        #expect(gesture.nextDeadline == 1200)
        #expect(gesture.tick(at: 1199) == nothing)
        #expect(!gesture.isRecording)
        #expect(gesture.tick(at: 1200) == Action.begin(handsFree: false))
        #expect(gesture.isRecording)
        #expect(gesture.nextDeadline == nil)
        #expect(gesture.tick(at: 1300) == nothing)
        #expect(gesture.keyUp(at: 2000) == Action.finish)
        #expect(!gesture.isRecording)
    }

    @Test func aShortTapRecordsNothing() {
        var gesture = HoldGesture(mode: .hold)
        #expect(gesture.keyDown(at: 0) == nothing)
        #expect(gesture.keyUp(at: 100) == nothing)
        #expect(gesture.tick(at: 500) == nothing)
        #expect(gesture.nextDeadline == nil)
        #expect(!gesture.isRecording)
    }

    @Test func twoQuickTapsStartHandsFreeAndOneMoreFinishes() {
        var gesture = handsFree()
        #expect(gesture.isRecording)
        #expect(gesture.nextDeadline == nil)
        #expect(gesture.keyDown(at: 3000) == Action.finish)
        #expect(!gesture.isRecording)
        #expect(gesture.tick(at: 4000) == nothing)
        #expect(gesture.keyUp(at: 4100) == nothing)
        // The finishing press is not the first tap of a new pair.
        _ = gesture.keyDown(at: 4150)
        #expect(gesture.keyUp(at: 4200) == nothing)
    }

    @Test(arguments: [ShortcutMode.hold, .toggle])
    func onePressFinishesARecordingThatBeganWithAButton(mode: ShortcutMode) {
        var gesture = HoldGesture(mode: mode)
        gesture.latch()
        #expect(gesture.isRecording)
        #expect(gesture.otherKeyDown(at: 500) == nothing)
        #expect(gesture.keyDown(at: 1000) == Action.finish)
        #expect(gesture.keyUp(at: 1100) == nothing)
        #expect(!gesture.isRecording)
    }

    @Test(arguments: [(410 as Int64, true), (411 as Int64, false)])
    func theSecondTapMustStartWithinThreeHundredFiftyMilliseconds(secondPress: Int64, pairs: Bool) {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        _ = gesture.keyUp(at: 60)
        _ = gesture.keyDown(at: secondPress)
        #expect(gesture.keyUp(at: secondPress + 50) == (pairs ? Action.begin(handsFree: true) : nothing))
    }

    @Test func holdingTheSecondTapIsAnOrdinaryHold() {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        _ = gesture.keyUp(at: 60)
        _ = gesture.keyDown(at: 140)
        #expect(gesture.tick(at: 340) == Action.begin(handsFree: false))
        #expect(gesture.keyUp(at: 360) == Action.finish)
    }

    @Test func usingTheKeyAsAModifierDoesNothing() {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        #expect(gesture.otherKeyDown(at: 80) == nothing)
        #expect(gesture.nextDeadline == nil)
        #expect(gesture.tick(at: 500) == nothing)
        #expect(gesture.keyUp(at: 600) == nothing)
        #expect(!gesture.isRecording)
        // Nor does it count as a first tap.
        _ = gesture.keyDown(at: 650)
        #expect(gesture.keyUp(at: 700) == nothing)
    }

    @Test func typingBetweenTapsBreaksThePair() {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        _ = gesture.keyUp(at: 60)
        #expect(gesture.otherKeyDown(at: 80) == nothing)
        _ = gesture.keyDown(at: 140)
        #expect(gesture.keyUp(at: 190) == nothing)
    }

    @Test func anotherKeyCancelsAHeldRecordingOnce() {
        var gesture = holding()
        #expect(gesture.otherKeyDown(at: 250) == Action.cancel)
        #expect(!gesture.isRecording)
        #expect(gesture.otherKeyDown(at: 260) == nothing)
        #expect(gesture.keyDown(at: 270) == nothing, "Auto-repeat of the still held key must not restart.")
        #expect(gesture.tick(at: 1000) == nothing)
        #expect(gesture.keyUp(at: 1100) == nothing)
    }

    @Test func typingDuringHandsFreeContinues() {
        var gesture = handsFree()
        #expect(gesture.otherKeyDown(at: 300) == nothing)
        #expect(gesture.otherKeyDown(at: 400) == nothing)
        #expect(gesture.isRecording)
        #expect(gesture.keyDown(at: 500) == Action.finish)
    }

    @Test func escapeCancelsAnyRecording() {
        var held = holding()
        #expect(held.escape(at: 300) == Action.cancel)
        #expect(!held.isRecording)
        #expect(held.keyUp(at: 400) == nothing)

        var free = handsFree()
        #expect(free.escape(at: 300) == Action.cancel)
        #expect(free.escape(at: 310) == nothing)
        #expect(free.keyDown(at: 1000) == nothing, "Cancelled: the next press starts afresh.")
        #expect(free.tick(at: 1200) == Action.begin(handsFree: false))

        var toggled = HoldGesture(mode: .toggle)
        _ = toggled.keyDown(at: 0)
        _ = toggled.keyUp(at: 50)
        #expect(toggled.escape(at: 300) == Action.cancel)
        #expect(toggled.keyDown(at: 400) == Action.begin(handsFree: true))
    }

    @Test func escapeWhileArmingStopsItAndWhileIdleDoesNothing() {
        var gesture = HoldGesture(mode: .hold)
        #expect(gesture.escape(at: 0) == nothing)
        _ = gesture.keyDown(at: 10)
        #expect(gesture.escape(at: 50) == nothing)
        #expect(gesture.tick(at: 500) == nothing)
        #expect(gesture.keyUp(at: 600) == nothing)
    }

    @Test func togglePressStartsAndTheNextPressFinishes() {
        var gesture = HoldGesture(mode: .toggle)
        #expect(gesture.keyDown(at: 0) == Action.begin(handsFree: true))
        #expect(gesture.isRecording)
        #expect(gesture.nextDeadline == nil)
        #expect(gesture.keyDown(at: 30) == nothing)
        #expect(gesture.keyUp(at: 60) == nothing)
        #expect(gesture.otherKeyDown(at: 100) == nothing)
        #expect(gesture.isRecording)
        #expect(gesture.keyDown(at: 200) == Action.finish)
        #expect(gesture.keyUp(at: 250) == nothing)
        #expect(!gesture.isRecording)
        #expect(gesture.keyDown(at: 300) == Action.begin(handsFree: true))
    }

    @Test func anotherKeyWhileTheToggleKeyIsStillHeldCancels() {
        var gesture = HoldGesture(mode: .toggle)
        _ = gesture.keyDown(at: 0)
        #expect(gesture.otherKeyDown(at: 40) == Action.cancel)
        #expect(!gesture.isRecording)
        #expect(gesture.keyUp(at: 90) == nothing)
    }

    @Test func aReleaseAfterTheDeadlineWithoutATickRecordsNothing() {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        #expect(gesture.keyUp(at: 200) == nothing)
        #expect(gesture.tick(at: 250) == nothing)
    }

    @Test func aLostReleaseNeverSticks() {
        // Without reset: the next press and release still end the recording.
        var gesture = holding()
        #expect(gesture.keyDown(at: 5000) == nothing)
        #expect(gesture.keyUp(at: 5100) == Action.finish)

        var reset = holding()
        reset.reset()
        #expect(!reset.isRecording)
        #expect(reset.nextDeadline == nil)
        #expect(reset.keyDown(at: 6000) == nothing)
        #expect(reset.tick(at: 6200) == Action.begin(handsFree: false))
        #expect(reset.keyUp(at: 6300) == Action.finish)
    }

    @Test func resetForgetsAPendingTap() {
        var gesture = HoldGesture(mode: .hold)
        _ = gesture.keyDown(at: 0)
        _ = gesture.keyUp(at: 60)
        gesture.reset()
        _ = gesture.keyDown(at: 140)
        #expect(gesture.keyUp(at: 190) == nothing)
    }
}
