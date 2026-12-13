using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Sona.App.Audio;

internal static class AudioFileDecoder
{
    private static readonly TimeSpan MaximumDuration = TimeSpan.FromMinutes(5);

    public static byte[] DecodeTo16kMonoWav(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            throw new IOException("Selected audio file was not found.");

        using var reader = OpenReader(path);
        if (reader.TotalTime > MaximumDuration)
            throw new InvalidOperationException("Audio files longer than 5 minutes are not supported yet. Trim the clip under 5 minutes and try again.");

        var samples = reader.ToSampleProvider();
        if (samples.WaveFormat.Channels > 1)
            samples = new StereoToMonoSampleProvider(samples) { LeftVolume = 0.5f, RightVolume = 0.5f };
        if (samples.WaveFormat.SampleRate != 16000)
            samples = new WdlResamplingSampleProvider(samples, 16000);

        var pcm16 = new SampleToWaveProvider16(samples);
        using var output = new MemoryStream();
        using (var writer = new WaveFileWriter(output, new WaveFormat(16000, 16, 1)))
        {
            var buffer = new byte[32768];
            var maxPcmBytes = (long)(MaximumDuration.TotalSeconds * 16000 * 2) + 32000;
            long written = 0;
            try
            {
                int read;
                while ((read = pcm16.Read(buffer, 0, buffer.Length)) > 0)
                {
                    written += read;
                    if (written > maxPcmBytes)
                        throw new InvalidOperationException("Audio files longer than 5 minutes are not supported yet. Trim the clip under 5 minutes and try again.");
                    writer.Write(buffer, 0, read);
                }
            }
            finally { Array.Clear(buffer); }
            if (written == 0)
                throw new InvalidOperationException("The selected audio file contains no decodable speech audio.");
        }
        return output.ToArray();
    }

    private static WaveStream OpenReader(string path)
    {
        var ext = Path.GetExtension(path);
        if (ext.Equals(".wav", StringComparison.OrdinalIgnoreCase))
        {
            var wav = new WaveFileReader(path);
            if (wav.WaveFormat.Encoding is WaveFormatEncoding.Pcm or WaveFormatEncoding.IeeeFloat)
                return wav;
            wav.Dispose();
        }
        try
        {
            return new AudioFileReader(path);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new MediaFoundationReader(path);
        }
    }
}
