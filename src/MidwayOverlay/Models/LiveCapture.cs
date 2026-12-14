namespace MidwayOverlay.Models;

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<CaptureStage>))]
public enum CaptureStage { Discovered, EndObserved, WaitingForLocation, WaitingForMetadata, RawSaved, Archived, NeedsConfiguration, Expired, Error }

public sealed record CaptureSettings
{
    public string? InputDirectory { get; init; }
    public int RequestTimeoutSeconds { get; init; } = 35;
    public int RetrySeconds { get; init; } = 30;
    public int ObservationMinutes { get; init; } = 20;
    public int MaxAttempts { get; init; } = 30;
}

public sealed record CapturePlayer(int Slot, int HeroId, int? Level);
public sealed record ReplayLocation(ulong MatchId, uint Cluster, uint ReplaySalt, CapturePlayer[] Players);
public sealed record GcReply(ReplayLocation? Location, string? Problem = null, bool NeedsConfiguration = false);
public sealed record CaptureInput(string File, string Source, string Origin, long Bytes, string Sha256,
    DateTimeOffset ReceivedUtc, bool? ManuallyAssisted);
public sealed record CaptureAttempt(DateTimeOffset Utc, int Attempt, string Step, string Result, long ElapsedMs);

public sealed record CaptureRun
{
    public required Guid CaptureRunId { get; init; }
    public required ulong MatchId { get; init; }
    public required string Trigger { get; init; }
    public required string InputContext { get; init; }
    public required DateTimeOffset DiscoveredUtc { get; init; }
    public DateTimeOffset? EndReceivedUtc { get; init; }
    public DateTimeOffset? FirstAttemptUtc { get; init; }
    public DateTimeOffset? FirstRawUtc { get; init; }
    public DateTimeOffset? ArchivedUtc { get; init; }
    public DateTimeOffset? RetryUntilUtc { get; init; }
    public DateTimeOffset? NextAttemptUtc { get; init; }
    public int Attempts { get; init; }
    public int AttemptsThisWindow { get; init; }
    public CaptureStage Stage { get; init; }
    public ReplayLocation? Location { get; init; }
    public string? LocationSource { get; init; }
    public CaptureInput? Raw { get; init; }
    public int? LocalSlot { get; init; }
    public int? LocalHero { get; init; }
    public bool ParticipantSeen { get; init; }
    public Guid? ReportId { get; init; }
    public string? Problem { get; init; }
    public string[] UnmappedKeys { get; init; } = [];
}
