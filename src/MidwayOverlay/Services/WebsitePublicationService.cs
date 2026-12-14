using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MidwayOverlay.Models;

namespace MidwayOverlay.Services;

internal sealed class WebsitePublicationService
{
    private static readonly HttpClient Transport=new(new SocketsHttpHandler { AllowAutoRedirect=false,UseCookies=false }) { Timeout=TimeSpan.FromSeconds(18) };
    internal static readonly Uri Production=new("https://mwmr.tydesc.com/");
    private readonly Uri _site;
    private readonly HttpClient _http;
    private readonly string? _receipts;
    internal bool IsLocal=>_site.IsLoopback;
    internal string HostLabel=>IsLocal?"本机预览服务":_site.Host;
    internal WebsitePublicationService(string? directory,Uri? site=null,HttpClient? http=null)
    {
        _site=site??Production;
        bool validScheme=(_site.Scheme=="https" && !string.IsNullOrWhiteSpace(_site.Host)) ||
                         (_site.Scheme=="http" && _site.Host=="127.0.0.1");
        if(!validScheme || _site.AbsolutePath!="/" || _site.Query!="" || _site.Fragment!="" || _site.UserInfo!="")
            throw new ArgumentException("作品发布服务仅允许 HTTPS 根地址或本机 127.0.0.1 回环服务。");
        _http=http??Transport;
        string bucket=IsLocal?"local-"+_site.Port:
            _site==Production?"website":"https-"+_site.Host.ToLowerInvariant()+(_site.IsDefaultPort?"":"-"+_site.Port);
        _receipts=directory is null? null:Path.Combine(directory,"publication-owners",bucket);
    }
    internal Uri? Link(PublicationReceipt r)=>WebsitePublicationCodec.ValidId(r.Id)?new(_site,"s/"+r.Id):null;
    internal List<PublicationReceipt> List()
    {
        if(_receipts is null||!Directory.Exists(_receipts))return [];
        return Directory.EnumerateFiles(_receipts,"*.json").Select(path=>{
            var r=CaptureFiles.Read(path,OverlayJsonContext.Default.PublicationReceipt);
            if(!Guid.TryParseExact(r.Key,"N",out _) || Path.GetFileNameWithoutExtension(path)!=r.Key)
                throw new InvalidDataException("本机回执文件无效。");
            return r;
        }).OrderByDescending(r=>r.CreatedUtc).ToList();
    }
    private string PathFor(PublicationReceipt r)=>_receipts is not null && Guid.TryParseExact(r.Key,"N",out _) ?
        Path.Combine(_receipts,r.Key+".json") : throw new IOException("无法在本机保管管理凭据，未提交作品。");
    private void Save(PublicationReceipt r)
    {
        var path=PathFor(r);Directory.CreateDirectory(_receipts!);CaptureFiles.Write(path,r,OverlayJsonContext.Default.PublicationReceipt);
    }
    private static string Protect(string token)
    {
        if(!OperatingSystem.IsWindows()) throw new InvalidOperationException("发布凭据需要 Windows 当前用户保护。");
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.ASCII.GetBytes(token),null,DataProtectionScope.CurrentUser));
    }
    private static string Token(PublicationReceipt r)
    {
        if(!OperatingSystem.IsWindows())throw new InvalidOperationException("无法读取 Windows 用户凭据。");
        return Encoding.ASCII.GetString(ProtectedData.Unprotect(Convert.FromBase64String(r.ProtectedToken),null,DataProtectionScope.CurrentUser));
    }
    internal async Task<PublicationReceipt> PublishAsync(WebsitePublication p,bool submit,CancellationToken ct)
    {
        byte[] body=WebsitePublicationCodec.Request(p,submit);
        string fingerprint=Convert.ToHexString(SHA256.HashData(body));
        var receipt=List().FirstOrDefault(r=>r.State=="sending" && r.Fingerprint==fingerprint);
        if(receipt is null)
        {
            string token=System.Buffers.Text.Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
            receipt=new(Guid.NewGuid().ToString("N"),p.Title,fingerprint,"sending",null,Protect(token),DateTimeOffset.UtcNow);
            Save(receipt); // 不能持久保存撤回能力时，不发送永久有效的作品。
        }
        var reply=await SendAsync(HttpMethod.Post,"api/publications",receipt,body,ct).ConfigureAwait(false);
        return Update(receipt,reply);
    }
    private PublicationReceipt Update(PublicationReceipt old,PublicationReply? reply)
    {
        if(reply is null || !WebsitePublicationCodec.ValidId(reply.Id) || reply.State is not ("link" or "pending" or "listed" or "blocked"))
            throw new InvalidDataException("网站未返回有效回执。可在我的发布中检查。");
        var r=old with {Id=reply.Id,State=reply.State}; Save(r);return r;
    }
    internal async Task<PublicationReceipt> RefreshAsync(PublicationReceipt r,CancellationToken ct)=>
        Update(r,await SendAsync(HttpMethod.Get,"api/publications/receipt",r,null,ct).ConfigureAwait(false));
    internal async Task UnlistAsync(PublicationReceipt r,CancellationToken ct)
    {
        if(Link(r) is null)throw new InvalidOperationException("请先检查回执。");
        await SendAsync(HttpMethod.Post,"api/publications/"+r.Id+"/unlist",r,null,ct).ConfigureAwait(false);
        await RefreshAsync(r,ct).ConfigureAwait(false);
    }
    internal async Task RevokeAsync(PublicationReceipt r,CancellationToken ct)
    {
        if(Link(r) is null)r=await RefreshAsync(r,ct).ConfigureAwait(false);
        try {await SendAsync(HttpMethod.Delete,"api/publications/"+r.Id,r,null,ct).ConfigureAwait(false);}
        catch(HttpRequestException e) when(e.StatusCode==HttpStatusCode.NotFound){ }
        File.Delete(PathFor(r));
    }
    private async Task<PublicationReply?> SendAsync(HttpMethod method,string route,PublicationReceipt r,byte[]? body,CancellationToken ct)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(18));
        using var req=new HttpRequestMessage(method,new Uri(_site,route));
        req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Token(r));
        if(body is not null){req.Content=new ByteArrayContent(body);req.Content.Headers.ContentType=new("application/json");}
        using var resp=await _http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);
        if(!resp.IsSuccessStatusCode)throw new HttpRequestException(resp.StatusCode switch {
            HttpStatusCode.TooManyRequests=>"发布过于频繁，请稍后重试。",
            (HttpStatusCode)413=>"作品太大。可改发仅 Build，或导出文件分享。",
            (HttpStatusCode)507=>"网站存储空间已满。草稿已保留，也可导出文件分享。",
            HttpStatusCode.ServiceUnavailable=>"服务或广场投稿暂未开放。请保留草稿，或选择仅链接分享。",
            HttpStatusCode.BadRequest=>"服务器未接受此作品的字段，请检查内容和版本。",
            HttpStatusCode.Forbidden=>"没有管理权限，或此客户端尚未获准发布。",
            HttpStatusCode.NotFound=>"未找到有效回执或服务尚未上线。",
            _=>$"网站操作未完成（HTTP {(int)resp.StatusCode}）。"},null,resp.StatusCode);
        if(resp.StatusCode==HttpStatusCode.NoContent)return null;
        await using var input=await resp.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false);
        byte[] buf=new byte[4097];int n=await input.ReadAtLeastAsync(buf,buf.Length,false,deadline.Token).ConfigureAwait(false);
        if(n==buf.Length)throw new InvalidDataException("网站回执过大。");
        return JsonSerializer.Deserialize(buf.AsSpan(0,n),OverlayJsonContext.Default.PublicationReply);
    }
}
