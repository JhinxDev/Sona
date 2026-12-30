import Foundation
import SonaCore

/// Lets the `sona` command and AI agents on this Mac talk to the running app.
/// The socket file belongs to the user and other accounts are refused. There is no request that starts the microphone.
final class AgentServer: @unchecked Sendable {
    typealias Handler = @Sendable (AgentRequest) async -> AgentReply

    private let path: String
    private let handler: Handler
    private let queue = DispatchQueue(label: "dev.jhinx.sona.agent")
    private var listener: (any DispatchSourceRead)?

    init(socket: URL, handler: @escaping Handler) {
        path = socket.path
        self.handler = handler
    }

    func start() throws {
        // A quit in the middle of a reply must not end the app.
        signal(SIGPIPE, SIG_IGN)
        guard !AgentSocket.isAnswering(at: path) else { throw POSIXError(.EADDRINUSE) }
        unlink(path)
        let descriptor = socket(AF_UNIX, SOCK_STREAM, 0)
        guard descriptor >= 0 else { throw AgentSocket.lastError() }
        let previous = umask(0o177)
        let bound = AgentSocket.withAddress(path) { bind(descriptor, $0, $1) }
        umask(previous)
        guard bound == 0, listen(descriptor, 8) == 0 else {
            let error = AgentSocket.lastError()
            close(descriptor)
            throw error
        }
        let source = DispatchSource.makeReadSource(fileDescriptor: descriptor, queue: queue)
        source.setEventHandler { [weak self] in self?.accept(descriptor) }
        source.setCancelHandler { close(descriptor) }
        source.resume()
        listener = source
    }

    func stop() {
        listener?.cancel()
        listener = nil
        unlink(path)
    }

    private func accept(_ descriptor: Int32) {
        let client = Darwin.accept(descriptor, nil, nil)
        guard client >= 0 else { return }
        var user = uid_t.max
        var group = gid_t.max
        guard getpeereid(client, &user, &group) == 0, user == getuid() else {
            close(client)
            return
        }
        AgentSocket.setTimeout(client, seconds: 10)
        let handler = handler
        Task.detached {
            defer { close(client) }
            let reply: AgentReply
            do {
                let request = try AgentSocket.read(AgentRequest.self, from: client)
                reply = await handler(request)
            } catch {
                reply = AgentReply(ok: false, data: nil, error: "The request could not be read.")
            }
            do {
                try AgentSocket.write(reply, to: client)
            } catch {
                // For example a very long transcription.
                try? AgentSocket.write(
                    AgentReply(ok: false, data: nil, error: "The answer is too long for this connection."), to: client)
            }
        }
    }
}
