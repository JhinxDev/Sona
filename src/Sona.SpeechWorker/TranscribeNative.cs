using System.Runtime.InteropServices;

namespace Sona.SpeechWorker;

internal static class TranscribeNative
{
    internal const int TranscribeOk = 0;
    internal const int BackendAuto = 0;
    internal const int BackendCpu = 1;
    internal const int BackendVulkan = 3;
    internal const int BackendCuda = 5;

    internal const uint BackendMaskCpu = 0x00000001u;
    internal const uint BackendMaskVulkan = 0x00000004u;
    internal const uint BackendMaskCuda = 0x00000008u;

    internal const int AbiModelLoadParams = 0;
    internal const int AbiSessionParams = 1;
    internal const int AbiRunParams = 2;
    internal const int AbiBackendInitParams = 15;

    internal const int TaskTranscribe = 0;
    internal const int TimestampsNone = 0;
    internal const int PncDefault = 0;
    internal const int ItnDefault = 0;
    internal const int DiarizeDefault = 0;
    internal const int StyleDefault = 0;

    internal const int FeatureVocabulary = 7;
    internal const int FeatureContextPrompt = 8;

    [StructLayout(LayoutKind.Sequential)]
    internal struct BackendInitParams
    {
        public ulong StructSize;
        public nint ArtifactDir;
        public uint AllowedBackends;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ModelLoadParams
    {
        public ulong StructSize;
        public int Backend;
        public nint Device;
        public byte NoMmap;
        public byte MetadataOnly;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct SessionParams
    {
        public ulong StructSize;
        public int NThreads;
        public int KvType;
        public int NCtx;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct RunParams
    {
        public ulong StructSize;
        public int Task;
        public int Timestamps;
        public int Pnc;
        public int Itn;
        public int Diarize;
        public nint Language;
        public nint TargetLanguage;
        public byte KeepSpecialTags;
        public nint Family;
        public int SpecKDrafts;
        public nint Vocabulary;
        public int NVocabulary;
        public nint Prompt;
        public nint Prefix;
        public int TranscriptStyle;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    internal delegate void LogCallback(int level, nint message, nint userData);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern bool SetDllDirectory(string lpPathName);

    internal static void ConfigureResolver(string runtimeDir)
    {
        SetDllDirectory(runtimeDir);
        NativeLibrary.SetDllImportResolver(typeof(TranscribeNative).Assembly, (name, _, _) =>
        {
            if (name == "transcribe")
            {
                var path = Path.Combine(runtimeDir, "transcribe.dll");
                if (NativeLibrary.TryLoad(path, out var handle)) return handle;
            }
            return nint.Zero;
        });
    }

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nuint transcribe_abi_struct_size(int which);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_status_string(int status);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_version();

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_log_set(LogCallback? cb, nint userData);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_backend_init_params_init(ref BackendInitParams p);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int transcribe_init_backends_ex(ref BackendInitParams p);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool transcribe_backend_available(int kind);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_model_load_params_init(ref ModelLoadParams p);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_session_params_init(ref SessionParams p);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_run_params_init(ref RunParams p);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int transcribe_open(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string path,
        ref ModelLoadParams loadParams,
        ref SessionParams sessionParams,
        out nint outSession);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void transcribe_session_free(nint session);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_get_model(nint session);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_model_backend(nint model);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_model_variant_string(nint model);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool transcribe_model_supports(nint model, int feature);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int transcribe_run(
        nint session,
        [In] float[] pcm,
        int nSamples,
        ref RunParams runParams);

    [DllImport("transcribe", CallingConvention = CallingConvention.Cdecl)]
    internal static extern nint transcribe_full_text(nint session);

    internal static string ReadUtf8(nint ptr) => ptr == nint.Zero ? string.Empty : Marshal.PtrToStringUTF8(ptr) ?? string.Empty;

    internal static string StatusMessage(int status) => ReadUtf8(transcribe_status_string(status));
}
