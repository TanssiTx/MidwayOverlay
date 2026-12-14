using System.Globalization;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Models;
using MidwayOverlay.Services;
using SteamKit2.GC.Dota.Internal;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        GcReply reply;
        try
        {
            if (args is ["--self-check"]) reply = new(CheckCodec());
            else if (args is ["--locate", var number, var player, var desktop] && ulong.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0)
            {
                // 即使父进程意外退出，短时采集会话也不会常驻。
                using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(180));
                reply = new(await SteamSession.LocateAsync(id, ulong.TryParse(player, out var p) ? p : null,
                    uint.TryParse(desktop, out var d) ? d : null, stop.Token));
            }
            else throw new InvalidDataException("采集组件参数无效。");
        }
        catch (CaptureConfigurationException ex) { reply = new(null, ex.Message, true); }
        catch (Exception ex)
        {
            reply = new(null, ex is IOException or InvalidDataException ? ex.Message : $"Steam 会话未完成（{ex.GetType().Name}）。");
        }
        Console.Write(JsonSerializer.Serialize(reply, OverlayJsonContext.Default.GcReply));
        return reply.Location is null ? 2 : 0;
    }

    private static ReplayLocation CheckCodec()
    {
        const ulong id = 4294967307;
        using var bytes = new MemoryStream();
        CaptureGcModel.Instance.Serialize(bytes, new CMsgGCMatchDetailsRequest { match_id = id });
        bytes.Position = 0;
        if (CaptureGcModel.Instance.Deserialize<CMsgGCMatchDetailsRequest>(bytes).match_id != id)
            throw new InvalidDataException("GC 请求的 uint64 比赛号未通过自检。");
        bytes.SetLength(0);
        var response = new CMsgGCMatchDetailsResponse { result = 1, match = new() { match_id = id, cluster = 413, replay_salt = 17 } };
        response.match.players.Add(new() { player_slot = 0, hero_id = 40, level = 26 });
        CaptureGcModel.Instance.Serialize(bytes, response); bytes.Position = 0;
        var location = SteamSession.LocationFromResponse(id, CaptureGcModel.Instance.Deserialize<CMsgGCMatchDetailsResponse>(bytes));
        try { SteamSession.LocationFromResponse(id + 1, response); }
        catch (InvalidDataException) { return location; }
        throw new InvalidDataException("GC 错号响应未被拒绝。");
    }
}
