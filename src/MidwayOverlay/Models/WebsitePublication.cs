using System.Collections.Immutable;
using System.Text.Json;

namespace MidwayOverlay.Models;

// Public payloads deliberately have no local plan ID, match ID, player identity or management credential.
public sealed record PublicationBuild(int Revision,string? HeroKey,ImmutableArray<BuildGoal> Goals,BuildLoadout? Loadout);
public sealed record WebsitePublication(string Format,string Title,string Description,string Author,string CatalogRevision,
    PublicationBuild? Build,JsonElement? Report);
public sealed record PublicationFile(string Format,string PublicationId,WebsitePublication Publication);
internal sealed record PublicationRequest(string Visibility,WebsitePublication Publication);
internal sealed record PublicationReply(string Id,string State,string Url);
internal sealed record PublicationReceipt(string Key,string Title,string Fingerprint,string State,string? Id,string ProtectedToken,DateTimeOffset CreatedUtc);
