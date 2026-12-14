namespace MidwayOverlay.Services;

/// <summary>进程启动时确定服务地址。图鉴内容、导入文件和分享链接都不能改写请求目标。</summary>
internal sealed record ServiceEndpoints(Uri Guide, Uri Publications)
{
    internal static readonly Uri DefaultGuide = new("https://dota2.tydesc.com/");
    internal static readonly Uri DefaultPublications = new("https://mwmr.tydesc.com/");
    private static readonly Lazy<ServiceEndpoints> Configured = new(() => Parse(
        Environment.GetEnvironmentVariable("MWMR_GUIDE_URL"),
        Environment.GetEnvironmentVariable("MWMR_PUBLIC_URL")));

    internal static ServiceEndpoints Current => Configured.Value;

    internal static ServiceEndpoints Parse(string? guide, string? publications) => new(
        ReadRoot("MWMR_GUIDE_URL", guide, DefaultGuide),
        ReadRoot("MWMR_PUBLIC_URL", publications, DefaultPublications));

    private static Uri ReadRoot(string name, string? raw, Uri defaultSite)
    {
        if (raw is null) return defaultSite;
        if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && IsRoot(uri)) return uri;
        throw new InvalidDataException($"{name} 必须是 HTTPS 站点根地址或 http://127.0.0.1:端口，不得包含账号、路径、查询参数或片段。");
    }

    internal static bool IsRoot(Uri site) =>
        site.IsAbsoluteUri && site.IsWellFormedOriginalString() &&
        (site.Scheme == "https" || (site.Scheme == "http" && site.Host == "127.0.0.1")) &&
        site.Host.Length > 0 && site.Port > 0 && site.AbsolutePath == "/" && site.UserInfo.Length == 0 &&
        site.Query.Length == 0 && site.Fragment.Length == 0 && !site.OriginalString.Contains('@') &&
        !site.OriginalString.AsSpan(site.Scheme.Length + 3).TrimEnd('/').Contains('/');

    // 保留默认实例的既有缓存；切换自建站不能继续使用另一站下发的活动资料。
    internal string GuideWorkspace(string workspace) => Guide == DefaultGuide
        ? workspace : Path.Combine(workspace, "guide-sites", Uri.EscapeDataString(Guide.GetLeftPart(UriPartial.Authority)));
}
