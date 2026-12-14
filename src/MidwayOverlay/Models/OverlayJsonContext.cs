using System.Text.Json;
using System.Text.Json.Serialization;

namespace MidwayOverlay.Models;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Skip,
    WriteIndented = true)]
[JsonSerializable(typeof(GcReply))]
#if !MIDWAY_GC_HELPER
[JsonSerializable(typeof(Dictionary<string,string>))]
[JsonSerializable(typeof(MidwayOverlay.Services.GithubRelease))]
[JsonSerializable(typeof(OverlayDataPack))]
[JsonSerializable(typeof(GuideLatestManifest))]
[JsonSerializable(typeof(GuideActivePointer))]
[JsonSerializable(typeof(GameLiveSnapshot))]
[JsonSerializable(typeof(UserOverlayPrefs))]
[JsonSerializable(typeof(OverlayStyleSettings))]
[JsonSerializable(typeof(ActivityDefinitions))]
[JsonSerializable(typeof(MatchRun))]
[JsonSerializable(typeof(MatchReport))]
[JsonSerializable(typeof(BuildPlan))]
[JsonSerializable(typeof(BuildPackage))]
[JsonSerializable(typeof(PublicationFile))]
[JsonSerializable(typeof(PublicationRequest))]
[JsonSerializable(typeof(PublicationReply))]
[JsonSerializable(typeof(PublicationReceipt))]
[JsonSerializable(typeof(BuildLibraryState))]
[JsonSerializable(typeof(CaptureRun))]
[JsonSerializable(typeof(CaptureInput))]
[JsonSerializable(typeof(CaptureAttempt))]
[JsonSerializable(typeof(CaptureSettings))]
#endif
internal sealed partial class OverlayJsonContext : JsonSerializerContext;
