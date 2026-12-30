import Foundation
import SonaCore

/// Answers requests from the `sona` command. Never returns dictated text, snippets or vocabulary.
@MainActor
struct AgentHandler {
    let model: AppModel

    func reply(to request: AgentRequest) async -> AgentReply {
        do {
            return AgentReply(ok: true, data: try await answer(request), error: nil)
        } catch {
            return AgentReply(ok: false, data: nil, error: error.localizedDescription)
        }
    }

    private func answer(_ request: AgentRequest) async throws -> JSONValue {
        switch request.method {
        case "status": return status
        case "doctor": return doctor
        case "settings.get": return AgentSettings.view(model.preferences)
        case "settings.patch":
            model.preferences = try AgentSettings.apply(request.parameters, to: model.preferences)
            return AgentSettings.view(model.preferences)
        case "models.list": return modelList
        case "models.install":
            let id = try modelID(request)
            guard model.models.busyID == nil else { throw AgentError("Another model is downloading. Wait or cancel it first.") }
            model.models.install(id)
            return modelList
        case "models.cancel":
            model.models.cancel()
            return modelList
        case "models.use":
            if request.parameters["id"]?.stringValue == "auto" {
                let best = SpeechModelCatalog.resolve("auto", appleSilicon: ModelLibrary.appleSilicon)
                guard model.models.isInstalled(best.id) else { throw AgentError("Install \(best.id) first.") }
                model.useModel("auto")
                return modelList
            }
            let id = try modelID(request)
            guard model.models.isInstalled(id) else { throw AgentError("Install \(id) first.") }
            model.useModel(id)
            return modelList
        case "models.remove":
            let id = try modelID(request)
            await model.removeModel(id)
            return modelList
        case "models.verify":
            let id = try modelID(request)
            return .object(["id": .string(id), "valid": .bool(await model.models.verify(id))])
        case "transcribe":
            guard let path = request.parameters["path"]?.stringValue, path.hasPrefix("/") else {
                throw AgentError("Give the full path of an audio or video file.")
            }
            return .object(["text": .string(try await model.text(of: URL(fileURLWithPath: path)))])
        default:
            throw AgentError("Unknown request: \(request.method)")
        }
    }

    private var status: JSONValue {
        let phase = switch model.phase {
        case .idle: "idle"
        case .starting: "starting"
        case .recording: "recording"
        case .transcribing: "transcribing"
        case .finished: "finished"
        }
        var result: [String: JSONValue] = [
            "version": .string(model.version),
            "phase": .string(phase),
            "model": .string(model.activeModel.id),
            "modelReady": .bool(model.isModelReady),
            "shortcut": model.activeShortcut.map { .string($0.rawValue) } ?? .null
        ]
        // The kind of result only, never the text.
        if case .finished(let outcome) = model.phase {
            let text = switch outcome {
            case .pasted, .pastedClipboardLost: "pasted"
            case .copied(let reason): "copied:\(reason.rawValue)"
            case .kept: "kept"
            case .nothingHeard: "nothingHeard"
            case .failed: "failed"
            }
            result["lastResult"] = .string(text)
        }
        return .object(result)
    }

    private var doctor: JSONValue {
        let microphone = switch model.permissions.microphone {
        case .granted: "granted"
        case .denied: "denied"
        case .notAsked: "notAsked"
        }
        let control = switch model.permissions.control {
        case .granted: "granted"
        case .limited: "limited"
        case .missing: "missing"
        }
        return .object([
            "version": .string(model.version),
            "macOS": .string(ProcessInfo.processInfo.operatingSystemVersionString),
            "appleSilicon": .bool(ModelLibrary.appleSilicon),
            "microphonePermission": .string(microphone),
            "microphones": .number(Double(model.microphones.count)),
            "controlPermission": .string(control),
            "controlPermissionName": .string(Permissions.controlName),
            "clipboardCanBeRestored": .bool(Paster.canReadClipboard),
            "modelReady": .bool(model.isModelReady)
        ])
    }

    private var modelList: JSONValue {
        .array(model.models.available.map { item in
            var entry: [String: JSONValue] = [
                "id": .string(item.id), "name": .string(item.name), "bytes": .number(Double(item.bytes)),
                "active": .bool(item.id == model.activeModel.id)
            ]
            switch model.models.state(item.id) {
            case .notInstalled: entry["state"] = .string("notInstalled")
            case .downloading(let part):
                entry["state"] = .string("downloading")
                entry["progress"] = .number((part * 1000).rounded() / 1000)
            case .preparing: entry["state"] = .string("preparing")
            case .installed: entry["state"] = .string("installed")
            case .failed(let reason):
                entry["state"] = .string("failed")
                entry["error"] = .string(reason)
            }
            return .object(entry)
        })
    }

    private func modelID(_ request: AgentRequest) throws -> String {
        guard let id = request.parameters["id"]?.stringValue, model.models.available.contains(where: { $0.id == id }) else {
            throw AgentError("Unknown model. Run: sona models list")
        }
        return id
    }
}

struct AgentError: LocalizedError {
    let message: String
    init(_ message: String) { self.message = message }
    var errorDescription: String? { message }
}
