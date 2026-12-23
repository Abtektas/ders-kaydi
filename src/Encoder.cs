using System.Threading;
using System.Threading.Tasks;

namespace DersKaydi;

/// <summary>Picks the best video encoder that really works on this computer.</summary>
internal static class Encoder
{
    /// <summary>Works everywhere. It is H.264, because no ordinary processor can make H.265 at this speed.</summary>
    public const string Software = "-c:v libx264 -preset superfast -crf 20";

    // Quality settings are on the generous side, so that small text stays sharp.
    private static readonly string[] Hardware =
    {
        "-c:v hevc_nvenc -preset p4 -rc vbr -cq 22 -b:v 0",
        "-c:v hevc_qsv -preset fast -global_quality 22",
        "-c:v hevc_amf -quality balanced -rc cqp -qp_i 21 -qp_p 23",
        "-c:v hevc_mf -hw_encoding 1 -rate_control quality -quality 80",
        "-c:v h264_nvenc -preset p4 -rc vbr -cq 21 -b:v 0",
        "-c:v h264_qsv -preset fast -global_quality 21",
        "-c:v h264_amf -quality balanced -rc cqp -qp_i 20 -qp_p 22",
        "-c:v h264_mf -hw_encoding 1 -rate_control quality -quality 80",
    };

    private static Task<string>? _best;

    /// <summary>Encodes a short test picture with each candidate. Runs once, while the user looks at the window.</summary>
    public static Task<string> FindBestAsync() => _best ??= Task.Run(async () =>
    {
        foreach (string encoder in Hardware)
        {
            var (exitCode, _) = await FFmpeg.RunAsync(
                "-f lavfi -i testsrc2=size=1920x1080:rate=60 -frames:v 30 -vf format=nv12 " +
                $"{encoder} -f null -", null, CancellationToken.None);
            if (exitCode == 0)
                return encoder;
        }
        return Software;
    });
}
