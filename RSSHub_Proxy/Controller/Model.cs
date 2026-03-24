using System;

namespace RSSHub_Proxy.Controller;

public record LeanRssItem(
    string Title,
    string Summary,
    string Link,
    DateTimeOffset PublishDate
);
