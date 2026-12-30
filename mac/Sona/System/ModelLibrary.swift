import CryptoKit
import Foundation
import Observation
import SonaCore
import SonaSpeech

/// The speech models on this Mac: download, check, remove.
@MainActor @Observable
final class ModelLibrary {
    enum State: Equatable {
        case notInstalled
        /// 0 to 1.
        case downloading(Double)
        /// Checking the file, or macOS preparing the model for this Mac. Has no percentage.
        case preparing
        case installed
        case failed(String)
    }

    static let appleSilicon = WhisperEngine.graphicsRecommended

    private(set) var states: [String: State] = [:]
    /// The one model that is being downloaded, if any.
    private(set) var busyID: String?
    /// Called when a download has finished and the model is ready.
    @ObservationIgnored var onInstalled: ((SpeechModel) -> Void)?

    private let directory: URL
    private let processorOnly: Bool
    private var task: Task<Void, Never>?

    init(directory: URL, processorOnly: Bool) {
        self.directory = directory
        self.processorOnly = processorOnly
        refresh()
    }

    /// Models that can run on this Mac, best first.
    var available: [SpeechModel] {
        SpeechModelCatalog.all.filter { Self.appleSilicon || !$0.needsAppleSilicon }
    }

    func state(_ id: String) -> State { states[id] ?? .notInstalled }
    func isInstalled(_ id: String) -> Bool { state(id) == .installed }

    func refresh() {
        for model in SpeechModelCatalog.all where model.id != busyID {
            if case .failed = state(model.id), !isOnDisk(model) { continue }
            states[model.id] = isOnDisk(model) ? .installed : .notInstalled
        }
    }

    func install(_ id: String) {
        guard busyID == nil, let model = SpeechModelCatalog.model(id: id), !isInstalled(id) else { return }
        busyID = id
        states[id] = .downloading(0)
        task = Task {
            do {
                try checkSpace(for: model)
                switch model.engine {
                case .parakeet: try await installParakeet(id)
                case .whisper: try await installWhisper(model)
                }
                states[id] = .installed
                busyID = nil
                onInstalled?(model)
            } catch {
                let cancelled = error is CancellationError || (error as? URLError)?.code == .cancelled || Task.isCancelled
                states[id] = cancelled ? .notInstalled : .failed(Self.explain(error))
                busyID = nil
            }
        }
    }

    func cancel() { task?.cancel() }

    func remove(_ id: String) throws {
        guard busyID != id, let model = SpeechModelCatalog.model(id: id) else { return }
        let location = location(of: model)
        if FileManager.default.fileExists(atPath: location.path) { try FileManager.default.removeItem(at: location) }
        states[id] = .notInstalled
    }

    /// Compares the file with its published checksum. Parakeet is many files, so there it checks that all exist.
    func verify(_ id: String) async -> Bool {
        guard let model = SpeechModelCatalog.model(id: id), isOnDisk(model) else { return false }
        guard let expected = model.sha256 else { return true }
        let file = location(of: model)
        return await Task.detached(priority: .userInitiated) { (try? Self.checksum(of: file)) == expected }.value
    }

    func engine(for model: SpeechModel) -> any SpeechEngine {
        switch model.engine {
        case .parakeet: ParakeetEngine(modelsDirectory: directory, processorOnly: processorOnly)
        case .whisper: WhisperEngine(model: location(of: model), useGPU: Self.appleSilicon && !processorOnly)
        }
    }

    private func location(of model: SpeechModel) -> URL {
        directory.appendingPathComponent(model.fileName ?? ParakeetEngine.folderName)
    }

    private func isOnDisk(_ model: SpeechModel) -> Bool {
        if model.engine == .parakeet { return ParakeetEngine.isInstalled(in: directory) }
        let size = try? location(of: model).resourceValues(forKeys: [.fileSizeKey]).fileSize
        return size.map(Int64.init) == model.bytes
    }

    private func checkSpace(for model: SpeechModel) throws {
        let values = try? directory.resourceValues(forKeys: [.volumeAvailableCapacityForImportantUsageKey])
        guard let free = values?.volumeAvailableCapacityForImportantUsage, free > 0 else { return }
        // Preparing a model needs room for a second copy.
        if free < model.bytes * 2 + 200_000_000 { throw ModelLibraryError.diskFull(needed: model.bytes * 2 + 200_000_000) }
    }

    private func installParakeet(_ id: String) async throws {
        let engine = ParakeetEngine(modelsDirectory: directory, processorOnly: processorOnly)
        try await engine.install { step in
            Task { @MainActor [weak self] in
                guard let self, self.busyID == id else { return }
                switch step {
                case .downloading(let part): self.states[id] = .downloading(min(1, max(0, part)))
                case .preparing: self.states[id] = .preparing
                }
            }
        }
    }

    private func installWhisper(_ model: SpeechModel) async throws {
        guard let url = model.url, let expected = model.sha256 else { throw ModelLibraryError.damaged }
        let target = location(of: model)
        let partial = target.appendingPathExtension("part")
        let resume = target.appendingPathExtension("resume")
        try await FileDownload.run(from: url, to: partial, resume: resume) { part in
            Task { @MainActor [weak self] in
                guard let self, self.busyID == model.id, self.state(model.id) != .preparing else { return }
                self.states[model.id] = .downloading(part)
            }
        }
        states[model.id] = .preparing
        let actual = try await Task.detached(priority: .userInitiated) { try Self.checksum(of: partial) }.value
        try Task.checkCancellation()
        let files = FileManager.default
        guard actual == expected else {
            try? files.removeItem(at: partial)
            throw ModelLibraryError.damaged
        }
        if files.fileExists(atPath: target.path) { try files.removeItem(at: target) }
        try files.moveItem(at: partial, to: target)
    }

    private nonisolated static func checksum(of file: URL) throws -> String {
        let handle = try FileHandle(forReadingFrom: file)
        defer { try? handle.close() }
        var hash = SHA256()
        while let chunk = try handle.read(upToCount: 4 << 20), !chunk.isEmpty { hash.update(data: chunk) }
        return hash.finalize().map { String(format: "%02x", $0) }.joined()
    }

    private static func explain(_ error: any Error) -> String {
        switch (error as? URLError)?.code {
        case .notConnectedToInternet, .networkConnectionLost, .cannotFindHost, .cannotConnectToHost, .dnsLookupFailed:
            "The connection to the download server failed. Check your internet and try again. It continues where it stopped."
        case .timedOut:
            "No data arrived for a minute. Try again. The download continues where it stopped."
        default:
            error.localizedDescription
        }
    }
}

enum ModelLibraryError: LocalizedError {
    case damaged
    case diskFull(needed: Int64)

    var errorDescription: String? {
        switch self {
        case .damaged: "The downloaded file was damaged and has been removed. Try again."
        case .diskFull(let needed):
            "Not enough free space. This model needs \(needed.formatted(.byteCount(style: .file))) while it is being set up."
        }
    }
}

/// Downloads one file. An interrupted download continues where it stopped.
private final class FileDownload: NSObject, URLSessionDownloadDelegate, @unchecked Sendable {
    private let target: URL
    private let resume: URL
    private let progress: @Sendable (Double) -> Void
    private let continuation: CheckedContinuation<Void, any Error>
    private var moveError: (any Error)?
    private var lastReport = Date.distantPast

    static func run(
        from url: URL, to target: URL, resume: URL, progress: @escaping @Sendable (Double) -> Void
    ) async throws {
        let handle = TaskHandle()
        try await withTaskCancellationHandler {
            try await withCheckedThrowingContinuation { continuation in
                let delegate = FileDownload(target: target, resume: resume, progress: progress, continuation: continuation)
                let configuration = URLSessionConfiguration.ephemeral
                // Counts from the last data that arrived, so slow connections are fine.
                configuration.timeoutIntervalForRequest = 60
                let session = URLSession(configuration: configuration, delegate: delegate, delegateQueue: nil)
                let saved = try? Data(contentsOf: resume)
                try? FileManager.default.removeItem(at: resume)
                let task = saved.map { session.downloadTask(withResumeData: $0) } ?? session.downloadTask(with: url)
                handle.set(task)
                task.resume()
                session.finishTasksAndInvalidate()
            }
        } onCancel: {
            handle.cancel()
        }
    }

    private init(
        target: URL, resume: URL, progress: @escaping @Sendable (Double) -> Void,
        continuation: CheckedContinuation<Void, any Error>
    ) {
        self.target = target
        self.resume = resume
        self.progress = progress
        self.continuation = continuation
    }

    func urlSession(
        _ session: URLSession, downloadTask: URLSessionDownloadTask, didWriteData bytesWritten: Int64,
        totalBytesWritten: Int64, totalBytesExpectedToWrite: Int64
    ) {
        guard totalBytesExpectedToWrite > 0, Date().timeIntervalSince(lastReport) > 0.1 else { return }
        lastReport = Date()
        progress(Double(totalBytesWritten) / Double(totalBytesExpectedToWrite))
    }

    func urlSession(_ session: URLSession, downloadTask: URLSessionDownloadTask, didFinishDownloadingTo location: URL) {
        do {
            let status = (downloadTask.response as? HTTPURLResponse)?.statusCode ?? 0
            guard status == 200 || status == 206 else { throw URLError(.badServerResponse) }
            try? FileManager.default.removeItem(at: target)
            try FileManager.default.moveItem(at: location, to: target)
        } catch {
            moveError = error
        }
    }

    func urlSession(_ session: URLSession, task: URLSessionTask, didCompleteWithError error: (any Error)?) {
        if let error = error ?? moveError {
            if let data = (error as NSError).userInfo[NSURLSessionDownloadTaskResumeData] as? Data {
                try? data.write(to: resume, options: .atomic)
            }
            continuation.resume(throwing: error)
        } else {
            continuation.resume()
        }
    }

    private final class TaskHandle: @unchecked Sendable {
        private let lock = NSLock()
        private var task: URLSessionDownloadTask?
        private var cancelled = false

        func set(_ next: URLSessionDownloadTask) {
            let stop = lock.withLock {
                task = next
                return cancelled
            }
            if stop { next.cancel() }
        }

        func cancel() {
            let current = lock.withLock {
                cancelled = true
                return task
            }
            // Keeps what is already here for the next try.
            current?.cancel(byProducingResumeData: { _ in })
        }
    }
}
