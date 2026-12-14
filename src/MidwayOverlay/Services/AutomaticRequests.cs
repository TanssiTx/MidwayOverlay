namespace MidwayOverlay.Services;

/// <summary>同一开关下的自动请求共享取消令牌；重新开启时不恢复旧请求。</summary>
internal sealed class AutomaticRequests : IDisposable
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _source;

    internal CancellationToken Token
    {
        get { lock (_gate) return _source?.Token ?? new CancellationToken(canceled: true); }
    }

    internal void SetEnabled(bool enabled)
    {
        CancellationTokenSource? previous;
        lock (_gate)
        {
            if (enabled)
            {
                _source ??= new();
                return;
            }
            previous = _source;
            _source = null;
        }
        if (previous is null) return;
        using (previous) previous.Cancel();
    }

    public void Dispose() => SetEnabled(false);
}
