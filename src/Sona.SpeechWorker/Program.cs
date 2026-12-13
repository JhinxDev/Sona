using System.Buffers.Binary;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sona.SpeechWorker;

internal static class Program
{
    private const int MaxUploadBytes = 8 * 1024 * 1024;
    private static readonly SemaphoreSlim ComputeGate = new(1, 1);
    private static TranscribeNative.LogCallback? _keepLogCallbackAlive;

    public static async Task<int> Main(string[] args)
    {
        string? modelPath = null;
        string? runtimeDir = null;
        string? modelId = null;
        string device = "cpu";
        int port = 0;
        var threads = 4;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--model" when i + 1 < args.Length: modelPath = args[++i]; break;
                case "--runtime-dir" when i + 1 < args.Length: runtimeDir = args[++i]; break;
                case "--model-id" when i + 1 < args.Length: modelId = args[++i]; break;
                case "--device" when i + 1 < args.Length: device = args[++i]; break;
                case "--port" when i + 1 < args.Length: port = int.Parse(args[++i]); break;
                case "--threads" when i + 1 < args.Length: threads = Math.Clamp(int.Parse(args[++i]), 1, 16); break;
            }
        }

        var apiKey = Environment.GetEnvironmentVariable("SONA_SPEECH_API_KEY");
        if (string.IsNullOrWhiteSpace(modelPath) || !File.Exists(modelPath) || port is <= 0 or > 65535 || string.IsNullOrWhiteSpace(apiKey))
        {
            Console.Error.WriteLine("Missing required --model, --port, or SONA_SPEECH_API_KEY.");
            return 2;
        }
        Environment.SetEnvironmentVariable("SONA_SPEECH_API_KEY", null);

        runtimeDir = string.IsNullOrWhiteSpace(runtimeDir) ? AppContext.BaseDirectory : Path.GetFullPath(runtimeDir);
        TranscribeNative.ConfigureResolver(runtimeDir);

        VerifyAbiSizes();
        _keepLogCallbackAlive = (_, _, _) => { };
        TranscribeNative.transcribe_log_set(_keepLogCallbackAlive, nint.Zero);

        var wantCuda = device.StartsWith("cuda", StringComparison.OrdinalIgnoreCase);
        var backendParams = new TranscribeNative.BackendInitParams();
        TranscribeNative.transcribe_backend_init_params_init(ref backendParams);
        var dirUtf8 = Marshal.StringToCoTaskMemUTF8(runtimeDir);
        try
        {
            backendParams.ArtifactDir = dirUtf8;
            backendParams.AllowedBackends = wantCuda
                ? TranscribeNative.BackendMaskCpu | TranscribeNative.BackendMaskCuda
                : TranscribeNative.BackendMaskCpu;
            var initStatus = TranscribeNative.transcribe_init_backends_ex(ref backendParams);
            if (initStatus != TranscribeNative.TranscribeOk)
            {
                Console.Error.WriteLine($"Backend init failed: {TranscribeNative.StatusMessage(initStatus)}");
                return 3;
            }
        }
        finally
        {
            Marshal.FreeCoTaskMem(dirUtf8);
        }

        if (wantCuda && !TranscribeNative.transcribe_backend_available(TranscribeNative.BackendCuda))
        {
            Console.Error.WriteLine("Requested CUDA backend is unavailable.");
            return 4;
        }

        var loadParams = new TranscribeNative.ModelLoadParams();
        TranscribeNative.transcribe_model_load_params_init(ref loadParams);
        loadParams.Backend = wantCuda ? TranscribeNative.BackendCuda : TranscribeNative.BackendCpu;

        var sessionParams = new TranscribeNative.SessionParams();
        TranscribeNative.transcribe_session_params_init(ref sessionParams);
        sessionParams.NThreads = threads;

        var openStatus = TranscribeNative.transcribe_open(modelPath, ref loadParams, ref sessionParams, out var session);
        if (openStatus != TranscribeNative.TranscribeOk || session == nint.Zero)
        {
            Console.Error.WriteLine($"Failed to open model: {TranscribeNative.StatusMessage(openStatus)}");
            return 5;
        }

        try
        {
            var model = TranscribeNative.transcribe_get_model(session);
            var actualBackend = TranscribeNative.ReadUtf8(TranscribeNative.transcribe_model_backend(model));
            var variant = TranscribeNative.ReadUtf8(TranscribeNative.transcribe_model_variant_string(model));
            var version = TranscribeNative.ReadUtf8(TranscribeNative.transcribe_version());
            var supportsVocab = TranscribeNative.transcribe_model_supports(model, TranscribeNative.FeatureVocabulary);
            var supportsPrompt = TranscribeNative.transcribe_model_supports(model, TranscribeNative.FeatureContextPrompt);

            if (wantCuda && !actualBackend.StartsWith("cuda", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"Expected cuda backend, got '{actualBackend}'.");
                return 6;
            }

            using var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();

            using var shutdown = new CancellationTokenSource();
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; shutdown.Cancel(); listener.Stop(); };

            while (!shutdown.IsCancellationRequested)
            {
                HttpListenerContext ctx;
                try { ctx = await listener.GetContextAsync().ConfigureAwait(false); }
                catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { break; }

                _ = Task.Run(() => HandleAsync(ctx, session, apiKey, actualBackend, variant, version, modelId ?? variant, supportsVocab, supportsPrompt));
            }
        }
        finally
        {
            TranscribeNative.transcribe_session_free(session);
        }

        return 0;
    }

    private static void VerifyAbiSizes()
    {
        CheckSize(TranscribeNative.AbiBackendInitParams, Marshal.SizeOf<TranscribeNative.BackendInitParams>(), nameof(TranscribeNative.BackendInitParams));
        CheckSize(TranscribeNative.AbiModelLoadParams, Marshal.SizeOf<TranscribeNative.ModelLoadParams>(), nameof(TranscribeNative.ModelLoadParams));
        CheckSize(TranscribeNative.AbiSessionParams, Marshal.SizeOf<TranscribeNative.SessionParams>(), nameof(TranscribeNative.SessionParams));
        CheckSize(TranscribeNative.AbiRunParams, Marshal.SizeOf<TranscribeNative.RunParams>(), nameof(TranscribeNative.RunParams));
    }

    private static void CheckSize(int which, int managedSize, string name)
    {
        var nativeSize = (int)TranscribeNative.transcribe_abi_struct_size(which);
        if (nativeSize <= 0 || nativeSize != managedSize)
            throw new InvalidOperationException($"ABI struct size mismatch for {name}: native={nativeSize}, managed={managedSize}");
    }

    private static async Task HandleAsync(
        HttpListenerContext ctx, nint session, string apiKey,
        string backend, string variant, string version, string modelId,
        bool supportsVocab, bool supportsPrompt)
    {
        try
        {
            var path = ctx.Request.Url?.AbsolutePath ?? "/";
            if (ctx.Request.HttpMethod == "GET" && path == "/ready")
            {
                await WriteJsonAsync(ctx.Response, 200, new
                {
                    ready = true,
                    device = backend.StartsWith("cuda", StringComparison.OrdinalIgnoreCase) ? "cuda:0" : "cpu",
                    backend,
                    variant,
                    version,
                    model = modelId
                }).ConfigureAwait(false);
                return;
            }

            if (!Authorized(ctx.Request.Headers["Authorization"], apiKey))
            {
                await WriteJsonAsync(ctx.Response, 401, new { error = "Unauthorized" }).ConfigureAwait(false);
                return;
            }

            if (ctx.Request.HttpMethod == "POST" && path == "/v1/audio/transcriptions")
            {
                if (ctx.Request.ContentLength64 > MaxUploadBytes)
                {
                    await WriteJsonAsync(ctx.Response, 413, new { error = "Payload too large" }).ConfigureAwait(false);
                    return;
                }

                var rawBody = await ReadBoundedAsync(ctx.Request.InputStream, MaxUploadBytes).ConfigureAwait(false);
                byte[]? wav = null;
                float[]? pcm = null;
                try
                {
                    var parts = ParseMultipart(ctx.Request.ContentType, rawBody);
                    if (!parts.Files.TryGetValue("file", out wav))
                    {
                        await WriteJsonAsync(ctx.Response, 400, new { error = "Missing file" }).ConfigureAwait(false);
                        return;
                    }

                    pcm = DecodePcm16Mono16kWav(wav);
                    parts.Fields.TryGetValue("language", out var language);
                    parts.Fields.TryGetValue("vocabulary", out var vocabulary);
                    parts.Fields.TryGetValue("prompt", out var prompt);
                    var text = await RunTranscribeAsync(session, pcm, language, vocabulary, prompt, supportsVocab, supportsPrompt).ConfigureAwait(false);
                    await WriteJsonAsync(ctx.Response, 200, new { text }).ConfigureAwait(false);
                }
                finally
                {
                    Array.Clear(rawBody);
                    if (wav != null) Array.Clear(wav);
                    if (pcm != null) Array.Clear(pcm);
                }
                return;
            }

            await WriteJsonAsync(ctx.Response, 404, new { error = "Not found" }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            try { await WriteJsonAsync(ctx.Response, 500, new { error = ex.Message }).ConfigureAwait(false); }
            catch { /* Ignore response write failures */ }
        }
    }

    private static async Task<string> RunTranscribeAsync(
        nint session, float[] pcm, string? language, string? vocabulary, string? prompt,
        bool supportsVocab, bool supportsPrompt)
    {
        await ComputeGate.WaitAsync().ConfigureAwait(false);
        nint langPtr = nint.Zero, promptPtr = nint.Zero;
        var vocabPtrs = new List<nint>();
        nint vocabArrayPtr = nint.Zero;
        try
        {
            var runParams = new TranscribeNative.RunParams();
            TranscribeNative.transcribe_run_params_init(ref runParams);
            runParams.Task = TranscribeNative.TaskTranscribe;
            runParams.Timestamps = TranscribeNative.TimestampsNone;
            runParams.Pnc = TranscribeNative.PncDefault;
            runParams.Itn = TranscribeNative.ItnDefault;
            runParams.Diarize = TranscribeNative.DiarizeDefault;
            runParams.TranscriptStyle = TranscribeNative.StyleDefault;

            if (!string.IsNullOrWhiteSpace(language) && !string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase))
            {
                langPtr = Marshal.StringToCoTaskMemUTF8(language.Trim());
                runParams.Language = langPtr;
            }

            var rawTerms = !string.IsNullOrWhiteSpace(vocabulary) ? vocabulary : prompt;
            var terms = string.IsNullOrWhiteSpace(rawTerms)
                ? []
                : rawTerms.Split(['\r', '\n', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(60)
                    .ToArray();
            if (supportsVocab && terms.Length > 0)
            {
                foreach (var t in terms) vocabPtrs.Add(Marshal.StringToCoTaskMemUTF8(t));
                vocabArrayPtr = Marshal.AllocCoTaskMem(vocabPtrs.Count * nint.Size);
                Marshal.Copy(vocabPtrs.ToArray(), 0, vocabArrayPtr, vocabPtrs.Count);
                runParams.Vocabulary = vocabArrayPtr;
                runParams.NVocabulary = vocabPtrs.Count;
            }
            if (supportsPrompt)
            {
                var contextPrompt = !string.IsNullOrWhiteSpace(prompt) ? prompt : terms.Length > 0 ? string.Join(", ", terms) : null;
                if (!string.IsNullOrWhiteSpace(contextPrompt))
                {
                    promptPtr = Marshal.StringToCoTaskMemUTF8(contextPrompt);
                    runParams.Prompt = promptPtr;
                }
            }

            var status = TranscribeNative.transcribe_run(session, pcm, pcm.Length, ref runParams);
            if (status != TranscribeNative.TranscribeOk)
                throw new IOException($"Transcription failed: {TranscribeNative.StatusMessage(status)} ({status})");

            return TranscribeNative.ReadUtf8(TranscribeNative.transcribe_full_text(session)).Trim();
        }
        finally
        {
            if (langPtr != nint.Zero) Marshal.FreeCoTaskMem(langPtr);
            if (promptPtr != nint.Zero) Marshal.FreeCoTaskMem(promptPtr);
            if (vocabArrayPtr != nint.Zero) Marshal.FreeCoTaskMem(vocabArrayPtr);
            foreach (var p in vocabPtrs) Marshal.FreeCoTaskMem(p);
            ComputeGate.Release();
        }
    }

    private static float[] DecodePcm16Mono16kWav(byte[] wav)
    {
        if (wav.Length < 44 || Encoding.ASCII.GetString(wav, 0, 4) != "RIFF" || Encoding.ASCII.GetString(wav, 8, 4) != "WAVE")
            throw new IOException("Invalid WAV header.");

        var pos = 12;
        ushort format = 0, channels = 0, bits = 0;
        uint sampleRate = 0;
        int dataOffset = -1, dataLength = 0;

        while (pos + 8 <= wav.Length)
        {
            var chunkId = Encoding.ASCII.GetString(wav, pos, 4);
            var chunkSize = BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(pos + 4, 4));
            pos += 8;
            if (chunkSize < 0 || pos + chunkSize > wav.Length) break;

            if (chunkId == "fmt " && chunkSize >= 16)
            {
                format = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(pos, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(pos + 2, 2));
                sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(pos + 4, 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(wav.AsSpan(pos + 14, 2));
            }
            else if (chunkId == "data")
            {
                dataOffset = pos;
                dataLength = chunkSize;
                break;
            }
            pos += chunkSize + (chunkSize & 1);
        }

        if (format != 1 || channels != 1 || sampleRate != 16000 || bits != 16 || dataOffset < 0 || dataLength < 2)
            throw new IOException("Expected 16 kHz mono 16-bit PCM WAV.");

        var sampleCount = dataLength / 2;
        var samples = new float[sampleCount];
        var span = wav.AsSpan(dataOffset, sampleCount * 2);
        for (var i = 0; i < sampleCount; i++)
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(span.Slice(i * 2, 2)) / 32768f;
        return samples;
    }

    private sealed record MultipartData(Dictionary<string, string> Fields, Dictionary<string, byte[]> Files);

    private static MultipartData ParseMultipart(string? contentType, byte[] body)
    {
        if (string.IsNullOrWhiteSpace(contentType)) throw new IOException("Missing Content-Type.");
        var boundaryPrefix = "boundary=";
        var idx = contentType.IndexOf(boundaryPrefix, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) throw new IOException("Missing multipart boundary.");
        var boundary = contentType[(idx + boundaryPrefix.Length)..].Trim().Trim('"');
        var semi = boundary.IndexOf(';');
        if (semi >= 0) boundary = boundary[..semi].Trim().Trim('"');
        var delimiter = Encoding.ASCII.GetBytes("--" + boundary);
        var headerEndMarker = "\r\n\r\n"u8.ToArray();

        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);

        var offset = IndexOf(body, delimiter, 0);
        while (offset >= 0)
        {
            offset += delimiter.Length;
            if (offset + 2 <= body.Length && body[offset] == (byte)'-' && body[offset + 1] == (byte)'-') break;
            if (offset + 2 <= body.Length && body[offset] == (byte)'\r' && body[offset + 1] == (byte)'\n') offset += 2;

            var nextDelimiter = IndexOf(body, delimiter, offset);
            if (nextDelimiter < 0) break;

            var headerEnd = IndexOf(body, headerEndMarker, offset);
            if (headerEnd < 0 || headerEnd >= nextDelimiter) { offset = nextDelimiter; continue; }

            var headers = Encoding.UTF8.GetString(body, offset, headerEnd - offset);
            var contentStart = headerEnd + 4;
            var contentEnd = nextDelimiter;
            if (contentEnd >= 2 && body[contentEnd - 2] == (byte)'\r' && body[contentEnd - 1] == (byte)'\n')
                contentEnd -= 2;

            var name = ExtractParam(headers, "name");
            if (!string.IsNullOrEmpty(name))
            {
                var length = Math.Max(0, contentEnd - contentStart);
                if (ExtractParam(headers, "filename") != null)
                {
                    var bytes = new byte[length];
                    Buffer.BlockCopy(body, contentStart, bytes, 0, length);
                    files[name] = bytes;
                }
                else
                {
                    fields[name] = Encoding.UTF8.GetString(body, contentStart, length);
                }
            }

            offset = nextDelimiter;
        }

        return new MultipartData(fields, files);
    }

    private static string? ExtractParam(string headers, string key)
    {
        foreach (var line in headers.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (!line.StartsWith("Content-Disposition:", StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var rawPart in line.Split(';'))
            {
                var part = rawPart.Trim();
                if (!part.StartsWith(key + "=", StringComparison.OrdinalIgnoreCase)) continue;
                var val = part[(key.Length + 1)..].Trim();
                if (val.Length >= 2 && val[0] == '"' && val[^1] == '"') val = val[1..^1];
                return val;
            }
        }
        return null;
    }

    private static int IndexOf(byte[] haystack, byte[] needle, int start)
    {
        var span = haystack.AsSpan(start);
        var rel = span.IndexOf(needle);
        return rel < 0 ? -1 : start + rel;
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream input, int limit)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        try
        {
            int read;
            while ((read = await input.ReadAsync(buf).ConfigureAwait(false)) > 0)
            {
                if (ms.Length + read > limit) throw new IOException("Upload exceeded limit.");
                ms.Write(buf, 0, read);
            }
            return ms.ToArray();
        }
        finally
        {
            Array.Clear(buf);
            if (ms.TryGetBuffer(out var seg) && seg.Array != null) Array.Clear(seg.Array);
        }
    }

    private static bool Authorized(string? header, string expectedKey)
    {
        if (string.IsNullOrWhiteSpace(header) || !header.StartsWith("Bearer ", StringComparison.Ordinal)) return false;
        var supplied = Encoding.UTF8.GetBytes(header[7..]);
        var expected = Encoding.UTF8.GetBytes(expectedKey);
        return CryptographicOperations.FixedTimeEquals(supplied, expected);
    }

    private static async Task WriteJsonAsync(HttpListenerResponse response, int statusCode, object payload)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload);
        response.StatusCode = statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
        response.Close();
    }
}
