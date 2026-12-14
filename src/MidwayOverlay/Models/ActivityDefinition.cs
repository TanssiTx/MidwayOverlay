namespace MidwayOverlay.Models;

/// <summary>与某一版客户端对应的词条；Targets 是强化作用的技能或纪念品，不是镶嵌载体。</summary>
public sealed record ActivityDefinition(string Key, string Name, string Kind, int? Id,
    string[] Targets, string? Pool, string Description, string? IconKey, ActivityProperty[]? Properties = null);
public sealed record ActivityProperty(string Key, string Label, string[] Values);
public sealed record ActivityDefinitions(string Build, ActivityDefinition[] Entries, Dictionary<string,string> WebpAssets);
