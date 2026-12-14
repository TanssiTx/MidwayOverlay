using MidwayOverlay.Models;

namespace MidwayOverlay.Contracts;

public interface IMatchJournal
{
    IReadOnlyList<MatchRun> Runs { get; }
    event Action? Changed;
    Task<MatchRun> RefreshAsync(ulong matchId, CancellationToken cancellationToken);
    Task<MatchRun> ImportAsync(Stream input, string fileName, CancellationToken cancellationToken);
    Task<MatchRun> ImportForMatchAsync(ulong expectedId, Stream input, string fileName, CancellationToken cancellationToken)
        => throw new NotSupportedException("此记录源不支持按比赛号补录。");
    Task<bool> DeleteAsync(Guid runId, CancellationToken cancellationToken = default)
        => Task.FromResult(false);
}

public interface IMatchRecorder : IMatchJournal, IAsyncDisposable
{
    string StartupNotice { get; }
    Task ObserveAsync(GameLiveSnapshot snapshot, BuildPlan? referencePlan, bool lookupAfterMatch);
    Task ObserveAsync(GameLiveSnapshot snapshot, BuildPlan? referencePlan, bool lookupAfterMatch,
        CancellationToken lookupCancellation) =>
        ObserveAsync(snapshot, referencePlan, lookupAfterMatch && !lookupCancellation.IsCancellationRequested);
    Task ReferenceChangedAsync(BuildPlan? referencePlan);
}
