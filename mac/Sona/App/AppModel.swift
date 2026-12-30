import AppKit
import Observation
import SonaCore
import SonaSpeech

/// Everything the windows show and every action they can start.
@MainActor @Observable
final class AppModel {
    enum Phase: Equatable {
        case idle
        /// The microphone is being switched on.
        case starting
        case recording(handsFree: Bool)
        case transcribing
        /// Shown in the pill for a moment after each dictation.
        case finished(Outcome)
    }

    enum Outcome: Equatable {
        case pasted
        /// Pasted, but what the user had copied before could not be put back.
        case pastedClipboardLost
        /// The text is on the clipboard and in Sona.
        case copied(DeliveryDecision.Reason)
        /// The text is only in the Sona window, which was in front.
        case kept
        case nothingHeard
        case failed(String)
    }

    enum Page: String, CaseIterable, Identifiable {
        case home, history, vocabulary, snippets, models, files, settings
        var id: String { rawValue }
    }

    // What the user sees
    private(set) var phase = Phase.idle
    /// The last 28 loudness values, newest last, for the moving bars.
    private(set) var levels = [Float](repeating: 0, count: 28)
    private(set) var recordingStarted: Date?
    /// The text of the last dictation after Sona's rules. The user can edit it.
    var draft = ""
    /// Exactly what the speech model heard.
    private(set) var original = ""
    private(set) var history: [HistoryItem] = []
    /// Set when a dictation failed and its recording is still in memory.
    private(set) var canRetry = false
    /// A problem to show at the top of the window until it is dismissed.
    var notice: String?
    var page = Page.home

    /// The shortcut that works right now. Can differ from the chosen one while a permission is missing.
    private(set) var activeShortcut: ShortcutKey?
    private(set) var microphones: [Microphone] = []
    private(set) var opensAtLogin = false
    private(set) var update = UpdateChecker.Status.unknown

    // Transcribe a file
    private(set) var fileName: String?
    private(set) var fileText = ""
    private(set) var fileError: String?
    private(set) var isReadingFile = false

    let permissions = Permissions()
    let models: ModelLibrary
    let version = Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "0"

    /// Change settings through this property. Every change is saved.
    var preferences: Preferences {
        didSet { if preferences != oldValue { preferencesChanged(from: oldValue) } }
    }

    // What makes it work
    private let paths: AppPaths
    private let preferencesUsable: Bool
    private var historyUsable = true
    private let audio: any AudioSource
    private let hotkeys = HotkeyCenter()
    private let paster = Paster()
    private let sounds = Sounds()
    private var engine: (id: String, engine: any SpeechEngine)?
    private var target: TargetSnapshot?
    private var targetTask: Task<TargetSnapshot?, Never>?
    private var startTask: Task<Bool, Never>?
    /// Counts recordings, so a late answer from an earlier one changes nothing.
    private var attempt = 0
    /// The microphone of a cancelled recording, while it closes.
    private var closing: Task<Void, Never>?
    private var work: Task<Void, Never>?
    private var fileWork: Task<Void, Never>?
    private var settle: Task<Void, Never>?
    private var limit: Task<Void, Never>?
    private var idleUnload: Task<Void, Never>?
    private var failedRecording: [Float]?
    private var shortcutIsStale = false
    /// The history entry whose text is on the Home page.
    private var openItem: HistoryItem.ID?

    static let longestRecording = Duration.seconds(15 * 60)

    init(launch: LaunchOptions) {
        paths = AppPaths(profile: launch.profile)
        try? paths.prepare()
        let loaded = PreferencesFile.load(from: paths.preferences)
        preferences = loaded.preferences
        preferencesUsable = loaded.status != .unavailable
        models = ModelLibrary(directory: paths.models, processorOnly: launch.processorOnly)
        audio = launch.testAudio.map { FileSource(url: $0) } ?? MicrophoneSource()
        if !preferencesUsable {
            notice = "Sona could not read its settings file, so it uses the standard settings and leaves the file untouched."
        }
        do {
            history = try HistoryStore.load(from: paths.history)
        } catch {
            historyUsable = false
            notice = "Sona could not read the saved history. The file was left untouched and new dictations are not saved."
        }
        sounds.enabled = preferences.soundEffects
        hotkeys.onAction = { [weak self] in self?.handle($0) }
        permissions.onChange = { [weak self] in self?.applyShortcut() }
        models.onInstalled = { [weak self] in self?.modelInstalled($0) }
        applyShortcut()
        refreshMicrophones()
        opensAtLogin = LoginItem.isEnabled
        if preferences.checkForUpdates { checkForUpdate() }
    }

    // MARK: Speech model

    /// The model Sona uses, following "auto" and what this Mac can run.
    var activeModel: SpeechModel {
        SpeechModelCatalog.resolve(preferences.model, appleSilicon: ModelLibrary.appleSilicon)
    }

    var isModelReady: Bool { models.isInstalled(activeModel.id) }

    func useModel(_ id: String) { preferences.model = id }

    func removeModel(_ id: String) async {
        if engine?.id == id { await releaseEngine() }
        do { try models.remove(id) } catch { notice = "The model could not be removed. \(error.localizedDescription)" }
    }

    private func modelInstalled(_ model: SpeechModel) {
        // The first model someone downloads is the one they want to use.
        if !isModelReady { preferences.model = model.id }
    }

    private func currentEngine() -> any SpeechEngine {
        let model = activeModel
        if let engine, engine.id == model.id { return engine.engine }
        let next = models.engine(for: model)
        if let old = engine?.engine { Task { await old.unload() } }
        engine = (model.id, next)
        return next
    }

    private func releaseEngine() async {
        let old = engine?.engine
        engine = nil
        await old?.unload()
    }

    /// Frees the memory after the chosen quiet time. Zero minutes keeps the model loaded.
    private func scheduleUnload() {
        idleUnload?.cancel()
        guard preferences.modelIdleMinutes > 0 else { return }
        let wait = Duration.seconds(preferences.modelIdleMinutes * 60)
        idleUnload = Task {
            try? await Task.sleep(for: wait)
            guard !Task.isCancelled, !isBusy, !isReadingFile else { return }
            await engine?.engine.unload()
        }
    }

    // MARK: Dictation

    var isRecording: Bool { if case .recording = phase { true } else { false } }

    var isBusy: Bool {
        switch phase {
        case .starting, .recording, .transcribing: true
        case .idle, .finished: false
        }
    }

    /// The Record button and the menu bar item.
    func toggleRecording() {
        if isRecording || phase == .starting { finishRecording() } else { beginRecording(handsFree: true) }
    }

    func cancelRecording() {
        guard phase == .starting || isRecording else { return }
        endRecordingState()
        phase = .idle
        let starting = startTask
        let before = closing
        closing = Task {
            await before?.value
            // Ends a microphone that is still starting, too.
            _ = await audio.stop()
            if await starting?.value == true { _ = await audio.stop() }
        }
    }

    /// Runs the last failed recording again.
    func retry() {
        guard let samples = failedRecording, !isBusy else { return }
        settle?.cancel()
        phase = .transcribing
        work = Task { await process(samples) }
    }

    private func handle(_ action: HoldGesture.Action) {
        switch action {
        case .begin(let handsFree): beginRecording(handsFree: handsFree)
        case .finish: finishRecording()
        case .cancel: cancelRecording()
        case .none: break
        }
    }

    private func beginRecording(handsFree: Bool) {
        // A quick second tap turns a recording that just began into a hands-free one.
        if isRecording || phase == .starting {
            if handsFree, isRecording { phase = .recording(handsFree: true) }
            return
        }
        guard !isBusy else {
            // The last words are still being written. Without this, the next press would count as the second one.
            hotkeys.reset()
            return
        }
        guard isModelReady else {
            hotkeys.reset()
            page = .models
            show(.failed("Download a speech model first. Open Sona to choose one."))
            return
        }
        settle?.cancel()
        phase = .starting
        hotkeys.setRecording(true)
        if handsFree { hotkeys.latch() }
        let canInspect = permissions.control == .granted
        targetTask = Task { await TargetReader.capture(canInspect: canInspect) }
        attempt += 1
        let mine = attempt
        let before = closing
        startTask = Task {
            await before?.value
            guard await permissions.requestMicrophone() else {
                if mine == attempt, isBusy { stopWith("Sona is not allowed to use the microphone. Allow it in Settings.") }
                return false
            }
            guard mine == attempt, phase == .starting else { return false }
            do {
                try await audio.start(deviceID: preferences.microphoneID) { value in
                    Task { @MainActor [weak self] in self?.heard(value) }
                } interrupted: {
                    Task { @MainActor [weak self] in
                        guard let self, mine == self.attempt else { return }
                        self.finishRecording()
                    }
                }
            } catch {
                if mine == attempt, isBusy { stopWith(error.localizedDescription) }
                return false
            }
            guard mine == attempt, phase == .starting else { return true }
            phase = .recording(handsFree: handsFree)
            recordingStarted = Date()
            sounds.play(.start)
            limit = Task { [weak self] in
                try? await Task.sleep(for: Self.longestRecording)
                if !Task.isCancelled { self?.finishRecording() }
            }
            // Loads while the user speaks, so the text comes sooner.
            let engine = currentEngine()
            Task { try? await engine.load() }
            return true
        }
    }

    private func finishRecording() {
        guard phase == .starting || isRecording else { return }
        endRecordingState()
        phase = .transcribing
        let starting = startTask
        work = Task {
            guard await starting?.value == true else {
                if phase == .transcribing { show(.nothingHeard) }
                return
            }
            let samples = await audio.stop()
            target = await targetTask?.value
            guard samples.count > SpeechAudio.sampleRate / 4, !AudioConversion.isSilent(samples) else {
                show(.nothingHeard)
                return
            }
            await process(samples)
        }
    }

    private func process(_ samples: [Float]) async {
        do {
            let language = preferences.language == "auto" ? nil : preferences.language
            let heard = try await currentEngine().transcribe(samples, language: language)
            failedRecording = nil
            canRetry = false
            await deliver(heard)
        } catch {
            // The recording stays in memory: speaking again is worse than trying again.
            failedRecording = samples
            canRetry = true
            await releaseEngine()
            show(.failed(error.localizedDescription))
        }
        scheduleUnload()
    }

    private func deliver(_ heard: String) async {
        let text = TextPipeline.apply(heard, preferences: preferences)
        guard !text.isEmpty else {
            show(.nothingHeard)
            return
        }
        keepEdits()
        original = heard
        draft = text
        openItem = nil

        let (decision, appName) = await destination()
        var pasted = false
        switch decision {
        case .paste:
            let result = await paster.paste(text, restoreClipboard: preferences.restoreClipboard) {
                await self.destination().decision
            }
            switch result {
            case .pasted(let oldClipboardLost):
                pasted = true
                show(oldClipboardLost ? .pastedClipboardLost : .pasted)
            case .notFetched: show(.copied(.notEditable))
            case .refused(let reason): keep(text, because: reason)
            }
        case .keep(let reason):
            keep(text, because: reason)
        }
        let item = HistoryItem(
            id: UUID(), createdAt: Date(), original: heard, draft: text, inserted: pasted, appName: appName)
        openItem = item.id
        remember(item)
    }

    /// Where the text cursor is now, and whether this is still the place where the dictation started.
    private func destination() async -> (decision: DeliveryDecision, appName: String?) {
        let canPost = permissions.control == .granted
        let end = await TargetReader.capture(canInspect: canPost)
        let decision = DeliveryDecision.decide(
            start: target, end: end, preferences: preferences, canPost: canPost,
            ownProcessID: ProcessInfo.processInfo.processIdentifier)
        return (decision, end?.appName)
    }

    private func keep(_ text: String, because reason: DeliveryDecision.Reason) {
        guard reason != .ownWindow else {
            show(.kept)
            return
        }
        paster.copy(text)
        show(.copied(reason))
    }

    private func heard(_ level: Float) {
        guard isRecording || phase == .starting else { return }
        levels.removeFirst()
        levels.append(level)
    }

    private func endRecordingState() {
        limit?.cancel()
        hotkeys.reset()
        recordingStarted = nil
        levels = [Float](repeating: 0, count: levels.count)
    }

    private func stopWith(_ message: String) {
        endRecordingState()
        show(.failed(message))
    }

    /// Shows the result in the pill, longer when there is something to read or do.
    private func show(_ outcome: Outcome) {
        phase = .finished(outcome)
        if shortcutIsStale { applyShortcut() }
        switch outcome {
        case .pasted, .pastedClipboardLost, .kept: sounds.play(.ready)
        case .copied, .failed: sounds.play(.kept)
        case .nothingHeard: break
        }
        let time: Duration = switch outcome {
        case .pasted, .kept: .milliseconds(1_300)
        case .nothingHeard: .seconds(2)
        case .copied, .pastedClipboardLost: .seconds(5)
        case .failed: .seconds(7)
        }
        settle?.cancel()
        settle = Task {
            try? await Task.sleep(for: time)
            if !Task.isCancelled, case .finished = phase { phase = .idle }
        }
    }

    // MARK: Drafts and history

    func copyToClipboard(_ text: String) { paster.copy(text) }

    /// Puts an earlier dictation back into the Home page.
    func open(_ item: HistoryItem) {
        keepEdits()
        openItem = item.id
        original = item.original
        draft = item.draft
        page = .home
    }

    /// Saves what the user changed in the draft before another text takes its place.
    private func keepEdits() {
        guard let index = history.firstIndex(where: { $0.id == openItem }), history[index].draft != draft, !draft.isEmpty
        else { return }
        history[index].draft = draft
        saveHistory()
    }

    func deleteHistory(_ ids: Set<HistoryItem.ID>) {
        history.removeAll { ids.contains($0.id) }
        saveHistory()
    }

    func deleteAllHistory() {
        history = []
        saveHistory()
    }

    private func remember(_ item: HistoryItem) {
        guard preferences.keepHistory, historyUsable else { return }
        history.insert(item, at: 0)
        if history.count > HistoryStore.capacity { history.removeLast(history.count - HistoryStore.capacity) }
        saveHistory()
    }

    private func saveHistory() {
        guard historyUsable else { return }
        do {
            let fitted = HistoryStore.fitted(history)
            try HistoryStore.save(fitted.items, to: paths.history)
            if fitted.shortened {
                notice = "A text in the history is longer than 32,000 characters. Only its beginning is kept after you quit Sona."
            }
        } catch {
            notice = "The history could not be saved just now. Sona tries again with the next dictation. \(error.localizedDescription)"
        }
    }

    // MARK: Files

    func transcribe(file: URL) {
        guard !isReadingFile else { return }
        guard isModelReady else {
            fileError = "Download a speech model first, under Models."
            return
        }
        fileName = file.lastPathComponent
        fileText = ""
        fileError = nil
        isReadingFile = true
        fileWork = Task {
            do {
                fileText = try await text(of: file)
            } catch is CancellationError {
                fileName = nil
            } catch {
                fileError = error.localizedDescription
            }
            isReadingFile = false
            scheduleUnload()
        }
    }

    func cancelFile() { fileWork?.cancel() }

    /// Also used by the command line tool.
    func text(of file: URL) async throws -> String {
        guard isModelReady else { throw SpeechEngineError.modelMissing }
        let samples = try await AudioFile.samples(from: file)
        let language = preferences.language == "auto" ? nil : preferences.language
        // Whisper does one thing at a time. A long file gets its own copy of the model, so a dictation never waits for it.
        let model = activeModel
        let isLong = samples.count > 60 * SpeechAudio.sampleRate
        let engine = model.engine == .whisper && isLong ? models.engine(for: model) : currentEngine()
        let heard = try await engine.transcribe(samples, language: language)
        try Task.checkCancellation()
        return TextPipeline.apply(heard, preferences: preferences)
    }

    // MARK: Settings

    func refreshMicrophones() { microphones = Microphone.all() }

    func setOpensAtLogin(_ on: Bool) {
        do { try LoginItem.set(on) } catch { notice = "macOS did not change the login item. \(error.localizedDescription)" }
        opensAtLogin = LoginItem.isEnabled
    }

    func finishOnboarding() { preferences.onboardingDone = true }

    func checkForUpdate() {
        guard update != .checking else { return }
        update = .checking
        Task { update = await UpdateChecker.check(current: version) }
    }

    private func preferencesChanged(from old: Preferences) {
        let wanted = preferences
        var clean = wanted
        clean.normalize()
        if clean != wanted {
            preferences = clean
            return
        }
        if preferencesUsable {
            do {
                try PreferencesFile.save(preferences, to: paths.preferences)
            } catch {
                notice = "Your settings could not be saved. They stay active until you quit Sona. \(error.localizedDescription)"
            }
        }
        sounds.enabled = preferences.soundEffects
        if preferences.shortcut != old.shortcut || preferences.shortcutMode != old.shortcutMode { applyShortcut() }
        if preferences.modelIdleMinutes != old.modelIdleMinutes { scheduleUnload() }
    }

    private func applyShortcut() {
        // Not in the middle of a recording: the key that would end it could stop working.
        guard !isBusy else {
            shortcutIsStale = true
            return
        }
        shortcutIsStale = false
        activeShortcut = hotkeys.apply(
            key: preferences.shortcut, mode: preferences.shortcutMode, canWatchKeys: permissions.control == .granted)
    }

    /// The Mac is about to sleep or the screen was locked: keep what was said so far.
    func pauseForSleep() { finishRecording() }

    /// Words are being spoken or written, or the old clipboard is not back yet.
    var hasUnfinishedWork: Bool { isRecording || phase == .transcribing || paster.isRestoring }

    /// Gives unfinished work up to two minutes, so that quitting does not lose words. A slow Mac needs that long.
    func finishWork() async {
        finishRecording()
        let writing = phase == .transcribing
        let limit = ContinuousClock.now + .seconds(120)
        while phase == .transcribing, ContinuousClock.now < limit { try? await Task.sleep(for: .milliseconds(50)) }
        // Without a history, a text that is only in the Sona window would be gone.
        if writing, phase == .finished(.kept), !preferences.keepHistory { paster.copy(draft) }
        await paster.settle()
    }

    func shutDown() {
        keepEdits()
        cancelRecording()
        hotkeys.stop()
        models.cancel()
    }
}

extension AppModel {
    /// Fills the windows with example content for the page pictures. Nothing is saved.
    func loadExample(phase: Phase, draft: String, original: String, history: [HistoryItem]) {
        self.phase = phase
        self.draft = draft
        self.original = original
        self.history = history
        historyUsable = false
        if case .recording = phase {
            recordingStarted = Date().addingTimeInterval(-7)
            levels = (0..<levels.count).map { index in 0.25 + 0.6 * abs(sin(Float(index) * 0.9)) * abs(cos(Float(index) * 0.35)) }
        }
    }
}
