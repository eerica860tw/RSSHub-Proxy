using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;
using System.Net.Http;
using System.Xml;
using System.ServiceModel.Syndication;
using System.Text.RegularExpressions;
using System.IO;
using System.Text.Json;
using RSSHub_Proxy.Controller;

namespace RSSHub_Proxy.Worker
{
    /// <summary>
    /// Background service that manages news fetching, caching, and auto-updates.
    /// </summary>
    public partial class NewsCacheWorker : BackgroundService
    {
        private readonly ILogger<NewsCacheWorker> _logger;
        private readonly IConfiguration _configuration;
        private readonly ConcurrentDictionary<string, ScheduledTaskEntry> _tasks = new();
        
        private List<CategoryItem> _categoryList;
        private ConcurrentDictionary<string, IEnumerable<NewsItem>> _newsCache;

        public NewsCacheWorker(ILogger<NewsCacheWorker> logger, IConfiguration configuration)
        {
            _logger = logger;
            _configuration = configuration;
            _newsCache = new ConcurrentDictionary<string, IEnumerable<NewsItem>>();
            
            using FileStream openStream = System.IO.File.OpenRead("RouteList.json");
            _categoryList = JsonSerializer.Deserialize<List<CategoryItem>>(openStream) ?? new List<CategoryItem>();
            
            PrefetchNews(CancellationToken.None).Wait();
            RegisterTask("PrefetchNews", PrefetchNews, TimeSpan.FromMinutes(30));
        }

        public IReadOnlyList<CategoryItem> GetCategoryList() => _categoryList.AsReadOnly();

        public IEnumerable<NewsItem>? GetNewsCache(string route)
        {
            return _newsCache.TryGetValue(route, out var news) ? news : null;
        }

        private async Task<bool> PrefetchNews(CancellationToken token)
        {
            try
            {
                foreach (CategoryItem category in _categoryList)
                {
                    _logger.LogInformation("Prefetching category: {CategoryName}", category.CategoryName);
                    foreach (RouteInfo source in category.Sources)
                    {
                        _logger.LogInformation("Prefetching source: {Source}", source.RsshubRoute);
                        if (token.IsCancellationRequested) break;
                        await PrefetchSource(source.RsshubRoute, token);
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during News Prefetch.");
                return false;
            }
        }

        private string CleanHtml(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            var noStyle = Regex.Replace(input, "<style.*?>.*?</style>", String.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var noScript = Regex.Replace(noStyle, "<script.*?>.*?</script>", String.Empty, RegexOptions.IgnoreCase | RegexOptions.Singleline);
            var noHtml = Regex.Replace(noScript, "<.*?>", String.Empty); // 移除標籤
            var noComments = Regex.Replace(noHtml, @"\/\*.+\*\/", String.Empty);
            return Regex.Replace(noComments, @"\s+", " ").Trim(); // 壓縮空白字元
        }

        private async Task<bool> PrefetchSource(string route, CancellationToken token)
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
                using var stream = await httpClient.GetStreamAsync(route, token);
                using var xmlReader = XmlReader.Create(stream);
                
                // 1. 解析 RSS Feed
                var feed = SyndicationFeed.Load(xmlReader);
                
                // 2. 轉換與過濾邏輯
                var items = feed.Items.Select((item, index) => new NewsItem(
                    SequenceID: index,
                    Title: item.Title.Text,
                    // 清除 HTML 標籤以節省 Token
                    Content: CleanHtml(item.Summary?.Text ?? item.Copyright?.Text ?? ""), 
                    Link: item.Links.FirstOrDefault()?.Uri.ToString() ?? "",
                    Categories: item.Categories.Select(x => x.Name).ToList(),
                    PublishDate: item.PublishDate.LocalDateTime
                )).ToList();
                _newsCache[route] = items;
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during News Prefetch.");
                return false;
            }
        }

        /// <summary>
        /// Register a new scheduled task.
        /// </summary>
        public bool RegisterTask(string name, Func<CancellationToken, Task> action, TimeSpan interval)
        {
            var entry = new ScheduledTaskEntry(name, action, interval);
            if (_tasks.TryAdd(name, entry))
            {
                LogTaskRegistered(name, interval.TotalMinutes);
                return true;
            }
            LogTaskAlreadyExists(name);
            return false;
        }

        /// <summary>
        /// Remove a scheduled task by name.
        /// </summary>
        public bool RemoveTask(string name)
        {
            if (_tasks.TryRemove(name, out _))
            {
                LogTaskRemoved(name);
                return true;
            }
            return false;
        }

        /// <summary>
        /// Get a list of all registered task names.
        /// </summary>
        public IReadOnlyList<string> GetRegisteredTasks()
        {
            return _tasks.Keys.ToList().AsReadOnly();
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            LogWorkerStarted();

            while (!stoppingToken.IsCancellationRequested)
            {
                foreach (var kvp in _tasks)
                {
                    var entry = kvp.Value;
                    if (DateTime.UtcNow - entry.LastExecution >= entry.Interval)
                    {
                        entry.LastExecution = DateTime.UtcNow;
                        // Fire-and-forget: execute the task without blocking the loop
                        _ = ExecuteTaskSafe(entry, stoppingToken);
                    }
                }

                // Check every second
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }

            LogWorkerStopped();
        }

        private async Task ExecuteTaskSafe(ScheduledTaskEntry entry, CancellationToken cancellationToken)
        {
            try
            {
                LogTaskExecuting(entry.Name);
                await entry.Action(cancellationToken);
                LogTaskCompleted(entry.Name);
            }
            catch (OperationCanceledException)
            {
                // Expected during shutdown
            }
            catch (Exception ex)
            {
                LogTaskFailed(entry.Name, ex);
            }
        }

        #region Log Messages

        [LoggerMessage(Level = LogLevel.Information, Message = "NewsCacheWorker started.")]
        private partial void LogWorkerStarted();

        [LoggerMessage(Level = LogLevel.Information, Message = "NewsCacheWorker stopped.")]
        private partial void LogWorkerStopped();

        [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled task registered: '{Name}' (interval: {Minutes} min)")]
        private partial void LogTaskRegistered(string Name, double Minutes);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Scheduled task already exists: '{Name}'")]
        private partial void LogTaskAlreadyExists(string Name);

        [LoggerMessage(Level = LogLevel.Information, Message = "Scheduled task removed: '{Name}'")]
        private partial void LogTaskRemoved(string Name);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Executing scheduled task: '{Name}'")]
        private partial void LogTaskExecuting(string Name);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Scheduled task completed: '{Name}'")]
        private partial void LogTaskCompleted(string Name);

        [LoggerMessage(Level = LogLevel.Error, Message = "Scheduled task failed: '{Name}'")]
        private partial void LogTaskFailed(string Name, Exception ex);

        #endregion

        /// <summary>
        /// Internal entry for a registered scheduled task.
        /// </summary>
        private class ScheduledTaskEntry
        {
            public string Name { get; }
            public Func<CancellationToken, Task> Action { get; }
            public TimeSpan Interval { get; }
            public DateTime LastExecution { get; set; }

            public ScheduledTaskEntry(string name, Func<CancellationToken, Task> action, TimeSpan interval)
            {
                Name = name;
                Action = action;
                Interval = interval;
                // Set to UtcNow so the first execution happens after a full interval
                LastExecution = DateTime.UtcNow;
            }
        }
    }
}
