using Microsoft.AspNetCore.Mvc;
using System.Linq;
using RSSHub_Proxy.Worker;

namespace RSSHub_Proxy.Controller;

[Route("proxy/[action]")]
[ApiController]
public class ProxyController : ControllerBase
{
    private readonly NewsCacheWorker _worker;

    public ProxyController(NewsCacheWorker worker)
    {
        _worker = worker;
    }

    [HttpPost]
    [Produces("application/json")]
    public IActionResult GetRouteList()
    {
        var categoryList = _worker.GetCategoryList();
        return Ok(categoryList);
    }

    [HttpPost]
    [Produces("application/json")]
    public IActionResult GetNewsTitles([FromBody] ProxyRequest body)
    {
        string? route = body.Route;
        if (string.IsNullOrEmpty(route)) return BadRequest(new { error = "Route is required in JSON body." });
        var news = _worker.GetNewsCache(route);
        if (news == null) return NotFound(new { error = "Cache not found. Ensure route is pre-fetched or exists in route list." });
        return Ok(news.Select(x => new { x.SequenceID, x.Title, x.PublishDate, x.Categories }));
    }

    [HttpPost]
    [Produces("application/json")]
    public IActionResult GetNewsItems([FromBody] ProxyRequest body)
    {
        string? route = body.Route;
        int? sequenceID = body.SequenceID;

        if (string.IsNullOrEmpty(route)) return BadRequest(new { error = "Route is required in JSON body." });
        if (!sequenceID.HasValue) return BadRequest(new { error = "SequenceID is required in JSON body." });

        var news = _worker.GetNewsCache(route);
        if (news == null) return NotFound(new { error = "Cache not found. Ensure route is pre-fetched or exists in route list." });
        if (sequenceID < 0 || sequenceID >= news.Count()) return NotFound(new { error = "Sequence ID out of range." });
        NewsItem item = news.ElementAt(sequenceID.Value);
        return Ok(new { item.Title, item.Content, item.Link, item.PublishDate });
    }
}
