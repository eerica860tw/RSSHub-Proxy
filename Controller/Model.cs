using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace RSSHub_Proxy.Controller;

public record NewsItem(
    int SequenceID,
    string Title,
    string Content,
    string Link,
    List<string> Categories,
    DateTimeOffset PublishDate
);

public record RouteInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("description")] string Description,
    [property: JsonPropertyName("rsshubRoute")] string RsshubRoute
);

public record CategoryItem(
    [property: JsonPropertyName("categoryName")] string CategoryName,
    [property: JsonPropertyName("categoryDescription")] string CategoryDescription,
    [property: JsonPropertyName("sources")] List<RouteInfo> Sources
);

public record ProxyRequest(
    [property: JsonPropertyName("route")] string? Route,
    [property: JsonPropertyName("sequenceID")] int? SequenceID
);