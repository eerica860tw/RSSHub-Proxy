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

    [HttpGet]
    [Produces("application/json")]
    public IActionResult GetRouteList()
    {
        var categoryList = _worker.GetCategoryList();
        return Ok(categoryList);
    }

    [HttpGet]
    [Produces("application/json")]
    public IActionResult GetNewsTitles([FromQuery] string route)
    {
        var news = _worker.GetNewsCache(route);
        if (news == null) return NotFound(new { error = "Cache not found. Ensure route is pre-fetched or exists in route list." });
        return Ok(news.Select(x => new { x.Title, x.Link, SequenceID = news.ToList().IndexOf(x) }));
    }

    [HttpGet]
    [Produces("application/json")]
    public IActionResult GetNewsItems([FromQuery] string route, [FromQuery] int sequenceID)
    {
        var news = _worker.GetNewsCache(route);
        if (news == null) return NotFound(new { error = "Cache not found. Ensure route is pre-fetched or exists in route list." });
        if (sequenceID < 0 || sequenceID >= news.Count()) return NotFound(new { error = "Sequence ID out of range." });
        return Ok(news.ElementAt(sequenceID));
    }
}
