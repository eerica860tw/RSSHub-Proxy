using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using System;
using System.Linq;
using System.Net.Http;
using System.ServiceModel.Syndication;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml;

namespace RSSHub_Proxy.Controller;

[Route("proxy/[action]")]
[ApiController]
public class ProxyController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public ProxyController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    // 輔助函式：移除 HTML 標籤並壓縮空白
    private string CleanHtml(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var noStyle = Regex.Replace(input, "<style.*?>.*?</style>", String.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var noScript = Regex.Replace(noStyle, "<script.*?>.*?</script>", String.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var noHtml = Regex.Replace(noScript, "<.*?>", String.Empty); // 移除標籤
        var noComments = Regex.Replace(noHtml, @"\/\*.+\*\/", String.Empty);
        return Regex.Replace(noComments, @"\s+", " ").Trim(); // 壓縮空白字元
    }

    [HttpGet]
    public async Task<IActionResult> News()
    {
        var handler = new SocketsHttpHandler
        {
            SslOptions = new System.Net.Security.SslClientAuthenticationOptions
            {
                // This callback returns true, effectively ignoring all SSL errors
                RemoteCertificateValidationCallback = (sender, certificate, chain, sslPolicyErrors) => true
            },
            ConnectTimeout = TimeSpan.FromSeconds(30)
        };
        
        using HttpClient httpClient = new HttpClient(handler);
        httpClient.BaseAddress = new Uri(_configuration.GetValue<string>("RSSHub:BaseUrl") ?? "http://ES-Lite.local:1200");
        
        try
        {
            using var stream = await httpClient.GetStreamAsync("/udn/news/breakingnews/0");
            using var xmlReader = XmlReader.Create(stream);
            
            // 1. 解析 RSS Feed
            var feed = SyndicationFeed.Load(xmlReader);
            
            // 2. 轉換與過濾邏輯
            var items = feed.Items.Select(item => new LeanRssItem(
                Title: item.Title.Text,
                // 清除 HTML 標籤以節省 Token
                Summary: CleanHtml(item.Summary?.Text ?? item.Copyright?.Text ?? ""), 
                Link: item.Links.FirstOrDefault()?.Uri.ToString() ?? "",
                PublishDate: item.PublishDate
            ));

            return Ok(items.Take(10)); // 限制數量，避免一次餵太多給 AI
        }
        catch (Exception ex)
        {
            return StatusCode(500, ex.Message);
        }
    }
}
