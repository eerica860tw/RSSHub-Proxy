using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RSSHub_Proxy.Controller;

public record RssItem(
    string Title,
    string Summary,
    string Link,
    DateTimeOffset PublishDate
);

public record RouteInfo(
    [property: JsonPropertyName("name")]string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("rsshubRoute")] string RsshubRoute
);

public record CategoryItem(
    [property: JsonPropertyName("categoryName")] string CategoryName,
    [property: JsonPropertyName("categoryDescription")] string CategoryDescription,
    [property: JsonPropertyName("sources")] List<RouteInfo> Sources
);