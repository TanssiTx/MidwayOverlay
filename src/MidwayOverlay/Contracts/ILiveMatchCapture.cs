namespace MidwayOverlay.Contracts;

public interface ILiveMatchCapture : IDisposable
{
    string Status { get; }
    event Action<string>? StatusChanged;
    void Enable(bool enabled);
    void Retry();
    string? MatchStatus(ulong matchId);
}
