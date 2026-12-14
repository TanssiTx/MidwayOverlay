using System.Globalization;
using System.Text.Json;
using MidwayOverlay.Models;
using ProtoBuf;
using ProtoBuf.Meta;
using SteamKit2;
using SteamKit2.GC;
using SteamKit2.GC.Dota.Internal;
using SteamKit2.Internal;
using GcHello = SteamKit2.GC.Dota.Internal.CMsgClientHello;

namespace MidwayOverlay.Services;

// SteamKit 的通用模型不包含 Dota 的 GC 消息。只生成实际收发的类型，不启用运行时反射。
#pragma warning disable PBN9001 // protobuf-net 的编译期模型 API 仍标记为实验性。
[ProtoModel, ProtoSerializable(typeof(GcHello)), ProtoSerializable(typeof(CMsgGCMatchDetailsRequest)),
 ProtoSerializable(typeof(CMsgGCMatchDetailsResponse))]
internal partial class CaptureGcModel : TypeModel { }
#pragma warning restore PBN9001

internal sealed class CaptureConfigurationException(string message) : Exception(message);

internal static class SteamSession
{
    private const uint AppId = 570;
    private const string AccountVariable = "MIDWAY_GC_ACCOUNT", TokenVariable = "MIDWAY_GC_REFRESH_TOKEN";
    public static async Task<ReplayLocation> LocateAsync(ulong matchId, ulong? playingAccount, uint? desktopAccount, CancellationToken ct)
    {
        string? name = Environment.GetEnvironmentVariable(AccountVariable), token = Environment.GetEnvironmentVariable(TokenVariable);
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(token))
            throw new CaptureConfigurationException("Valve 下载需要配置独立 Steam 采集账号。");
        ulong subject = ReadSubject(token); // 仅作本机防误用检查；认证由 Steam 完成。
        if (subject == playingAccount || desktopAccount == (uint)(subject & uint.MaxValue))
            throw new CaptureConfigurationException("采集账号与游戏账号相同。请改用独立账号。");

        var client = new SteamClient();
        var user = client.GetRequiredHandler<SteamUser>();
        var gc = client.GetRequiredHandler<SteamGameCoordinator>();
        bool registered = false, requested = false;
        try
        {
            ct.ThrowIfCancellationRequested();
            client.Connect();
            Task? nextHello = null;
            var pending = client.WaitForCallbackAsync(ct);
            while (true)
            {
                if (nextHello is not null && await Task.WhenAny(pending, nextHello).ConfigureAwait(false) == nextHello)
                {
                    ct.ThrowIfCancellationRequested();
                    var hello = new ClientGCMsgProtobuf<GcHello>((uint)EGCBaseClientMsg.k_EMsgGCClientHello, CaptureGcModel.Instance);
                    hello.Body.engine = ESourceEngine.k_ESE_Source2;
                    gc.Send(hello, AppId);
                    nextHello = Task.Delay(TimeSpan.FromSeconds(5), ct);
                    continue;
                }
                var callback = await pending.ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                switch (callback)
                {
                    case SteamClient.ConnectedCallback:
                        user.LogOn(new SteamUser.LogOnDetails
                        {
                            Username = name,
                            AccessToken = token,
                            ShouldRememberPassword = true,
                            LoginID = (uint)Random.Shared.Next(1, int.MaxValue)
                        });
                        break;
                    case SteamUser.LoggedOnCallback logged:
                        if (logged.Result != EResult.OK)
                        {
                            if (IsPermanentAuthFailure(logged.Result))
                                throw new CaptureConfigurationException($"Steam 未接受采集会话（{logged.Result}）。请检查独立账号的授权。");
                            throw new IOException($"Steam 暂时无法建立采集会话（{logged.Result}），稍后将自动重试。");
                        }
                        if (logged.ClientSteamID?.ConvertToUInt64() != subject)
                            throw new CaptureConfigurationException("Steam 返回的账号与指定采集会话不一致。");
                        var play = new ClientMsgProtobuf<CMsgClientGamesPlayed>(EMsg.ClientGamesPlayed, SteamKitProtobuf.Model);
                        play.Body.games_played.Add(new() { game_id = AppId });
                        client.Send(play); // 不发送 ClientKickPlayingSession。
                        registered = true;
                        nextHello = Task.Delay(TimeSpan.FromSeconds(2), ct);
                        break;
                    case SteamUser.PlayingSessionStateCallback state when state.PlayingBlocked:
                        throw new IOException("采集账号正在其他设备上游戏。待其空闲后将自动重试。");
                    case SteamGameCoordinator.MessageCallback msg when msg.AppID == AppId && msg.IsProto:
                        if (msg.EMsg == (uint)EGCBaseClientMsg.k_EMsgGCClientWelcome && registered && !requested)
                        {
                            nextHello = null;
                            var request = new ClientGCMsgProtobuf<CMsgGCMatchDetailsRequest>((uint)EDOTAGCMsg.k_EMsgGCMatchDetailsRequest, CaptureGcModel.Instance);
                            request.Body.match_id = matchId;
                            requested = true;
                            gc.Send(request, AppId);
                        }
                        else if (requested && msg.EMsg == (uint)EDOTAGCMsg.k_EMsgGCMatchDetailsResponse)
                        {
                            var response = new ClientGCMsgProtobuf<CMsgGCMatchDetailsResponse>(msg.Message, CaptureGcModel.Instance);
                            return LocationFromResponse(matchId, response.Body);
                        }
                        break;
                    case SteamUser.LoggedOffCallback off:
                        throw new IOException($"Steam 已结束本次采集会话（{off.Result}）。");
                    case SteamClient.DisconnectedCallback:
                        throw new IOException("独立采集会话与 Steam 断开。");
                }
                pending = client.WaitForCallbackAsync(ct);
            }
        }
        finally { client.Disconnect(); }
    }

    private static bool IsPermanentAuthFailure(EResult result) => result is
        EResult.InvalidPassword or EResult.AccessDenied or EResult.Expired or
        EResult.AccountDisabled or EResult.AccountLockedDown or EResult.AccountLogonDenied or
        EResult.AccountLoginDeniedNeedTwoFactor or EResult.InvalidLoginAuthCode or
        EResult.TwoFactorCodeMismatch or EResult.AccountNotFound or EResult.InvalidName or
        EResult.AccountLogonDeniedNoMail or EResult.AccountLogonDeniedVerifiedEmailRequired or
        EResult.Revoked or EResult.Banned;

    internal static ReplayLocation LocationFromResponse(ulong id, CMsgGCMatchDetailsResponse response)
    {
        var match = response.match;
        if (response.result != (uint)EResult.OK || match is null)
            throw new IOException($"Valve 暂未返回比赛详情（{(EResult)response.result}）。");
        if (match.match_id != id) throw new InvalidDataException("Valve 返回的比赛号与目标不符。");
        if (match.cluster == 0 || match.replay_salt == 0) throw new IOException("Valve 尚未提供元数据下载位置。");
        var roster = match.players.Where(p => p.ShouldSerializeplayer_slot() && p.hero_id > 0)
            .Select(p => new CapturePlayer(checked((int)p.player_slot), p.hero_id, p.ShouldSerializelevel() ? checked((int)p.level) : null)).ToArray();
        if (roster.Any(p => p.Slot is < 0 or > 255) || roster.DistinctBy(p => p.Slot).Count() != roster.Length)
            throw new InvalidDataException("Valve 比赛详情中的玩家槽位无效。");
        return new(id, match.cluster, match.replay_salt, roster);
    }

    private static ulong ReadSubject(string token)
    {
        try
        {
            string[] parts = token.Split('.');
            if (parts.Length == 3 && parts[1].Length is > 0 and < 16384)
            {
                using var doc = JsonDocument.Parse(System.Buffers.Text.Base64Url.DecodeFromChars(parts[1]));
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("sub", out var sub) &&
                    sub.ValueKind == JsonValueKind.String && ulong.TryParse(sub.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0) return id;
            }
        }
        catch (Exception ex) when (ex is JsonException or FormatException) { /* 不回显含凭据的输入。 */ }
        throw new CaptureConfigurationException("无法确认独立采集会话的账号，请检查 Steam 刷新令牌。");
    }
}
