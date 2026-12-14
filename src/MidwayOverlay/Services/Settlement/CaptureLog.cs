using System.Diagnostics;
using System.Text;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

// 只记录采集判定和运行状态，不接收原始 GSI、认证令牌或 Steam 登录信息。
internal sealed class CaptureLog(string directory)
{
    private readonly object _gate = new();
    private readonly Dictionary<string,string> _last = [];
    private DateOnly? _cleaned;
    private DateTimeOffset _frameWritten;
    internal string FilePath => Path.Combine(directory,"capture.log");
    internal bool Write(string category, string message, bool changesOnly = false)
    {
        lock (_gate)
        {
            try
            {
                var now = DateTimeOffset.Now;
                var day = DateOnly.FromDateTime(now.LocalDateTime);
                Directory.CreateDirectory(directory);
                if (_cleaned != day)
                {
                    foreach (var name in new[] { "capture.log","capture.log.previous" })
                    {
                        var f = new FileInfo(Path.Combine(directory,name));
                        if (f.Exists && f.LastWriteTimeUtc < now.UtcDateTime.AddDays(-7)) f.Delete();
                    }
                    _last.Clear();
                    _cleaned = day;
                }
                if (changesOnly && _last.GetValueOrDefault(category) == message &&
                    (category != "推送" || now - _frameWritten < TimeSpan.FromMinutes(1))) return true;
                var line = Encoding.UTF8.GetBytes($"{now:yyyy-MM-dd HH:mm:ss.fff zzz}  [{category}] {message.ReplaceLineEndings(" ")}");
                CaptureFiles.AppendLine(FilePath,line,256*1024);
                _last[category] = message;
                if (category == "推送") _frameWritten = now;
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            { Trace.TraceWarning($"采集诊断日志写入失败：{e.GetType().Name}"); return false; }
        }
    }

    internal void Frame(GameLiveSnapshot s,string decision)
    {
        string state = s.GameState switch {
            "DOTA_GAMERULES_STATE_POST_GAME" => "赛后（POST_GAME）",
            "DOTA_GAMERULES_STATE_GAME_IN_PROGRESS" => "对局中",
            null or "" => "未提供",
            { Length: <= 60 } v when v.StartsWith("DOTA_GAMERULES_STATE_",StringComparison.Ordinal) && v.All(c=>char.IsAsciiLetterUpper(c)||c=='_') => v[21..],
            _ => "未识别" };
        string role = s.IsLocalParticipant switch { true => "本人", false => "观战、菜单或非本人", _ => "未确认" };
        string name = s.CustomGameName ?? "";
        name = string.IsNullOrWhiteSpace(name) ? "未提供" : GameLiveSnapshot.HasReadableActivityName(name) ? name : "未显示（非常规标识）";
        Write("推送",$"比赛 {s.MatchId?.ToString() ?? "缺号"} · 状态：{state} · 视角：{role} · 活动名：{name} · {decision}",true);
    }
}
