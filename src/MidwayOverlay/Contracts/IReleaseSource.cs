using MidwayOverlay.Services;

namespace MidwayOverlay.Contracts;

internal interface IReleaseSource
{
    Task<(ReleaseOffer? Offer, string Status)> CheckAsync(string current, CancellationToken ct);
    Task DownloadAsync(ReleaseOffer offer, string stage, CancellationToken ct);
}
