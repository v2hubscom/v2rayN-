using System.Net.Http;
using System.Text.RegularExpressions;

namespace ServiceLib.Services;

/// <summary>
/// 节点抓取服务 - 从GitHub和网页中抓取免费代理节点
/// 算法参考 v2rayCatch 项目
/// </summary>
public class NodeScraperService
{
    private static readonly string _tag = "NodeScraperService";
    private readonly HttpClient _httpClient;
    private readonly Action<string>? _log;
    private readonly Action<int>? _progress;
    private readonly Func<string, Task<bool>>? _confirmCallback;
    private List<string> _collectedLinks = [];

    // 智能策略：失败URL缓存（避免重复请求404等永久失败的URL）
    private Dictionary<string, DateTime> _failedUrlCache = new();
    private static readonly string FailedUrlCacheFile = "nodeScraperFailed.json";
    private static readonly TimeSpan FailedUrlTTL = TimeSpan.FromDays(7);

    // 智能策略：跟踪空仓库（抓取后未发现任何内容的仓库）
    private HashSet<string> _emptyRepos = new(StringComparer.OrdinalIgnoreCase);

    // 用户确认策略：每超过一定数量节点后询问是否继续
    private const int ConfirmMilestoneInterval = 3000;
    private int _lastPromptMilestone;

    // GitHub 目标仓库（长期维护的免费节点分享仓库）
    private static readonly string[] GitHubRepos =
    [
        "Pawdroid/Free-servers",
        "skka3134/Free-servers",
        "free18/v2ray",
        "yebekhe/TelegramV2rayCollector",
        "barry-far/V2ray-Configs",
        "Mahdi007/V2Ray-Configs",
        "SasanLab/sasanlab",
        "w1770946466/Auto_proxy",
        "AzaTReYY/sub",
        "MhdiTahworworker/v2ray",
        "MrPooyaX/V2ray-Configs",
        "ALIILAPRO/v2ray-config-telegram",
        "yebekhe/V2Hub",
        "soroushmirzaei/telegram-configs-collector",
        "soroushmirzaei/free-configs-for-all",
        "ArdaYGN/V2ray-Free-Config-Collector",
        "Epodonios/v2ray-configs",
        "Iam54Ran/V2ray",
        "Capital-Network/V2ray-Collector",
        "V2Hub2/V2Hub",
        "maskook/warp",
        "amin4139/share_file",
        "coldwater-10/V2Hub3",
        "roosterkid/openern",
        "yebekhe/MTProtoCollector",
    ];

    // GitHub 搜索词（覆盖多种关键词组合）
    private static readonly string[] GitHubSearchQueries =
    [
        "free v2ray nodes",
        "free v2ray subscription",
        "free clash nodes",
        "v2ray free config",
        "v2ray subscription link",
        "free proxy v2ray",
        "clash subscription txt",
        "vless vmess ss trojan free",
        "free server v2ray",
        "v2ray node share",
        "auto v2ray config",
        "free vpn v2ray",
    ];

    // 网页目标
    private static readonly string[] WebTargets =
    [
        "https://www.mibei77.com/",
        "https://v2rayshare.net/",
        "https://freenodes.github.io/freenodes/",
        "https://oneclash.cc/",
        "https://clashgithub.com/",
        "https://wanzhuanmi.com/",
    ];

    // 已知站点的 .txt URL 生成规则
    private static readonly Dictionary<string, (string Txt, string Yaml)> KnownTxtPatterns = new()
    {
        ["v2rayshare.net"] = ("https://static.v2rayshare.net/{Y}/{M}/{Ymd}.txt", "https://static.v2rayshare.net/{Y}/{M}/{Ymd}.yaml"),
        ["oneclash.cc"] = ("https://oss.oneclash.cc/{Y}/{M}/{Ymd}.txt", "https://oss.oneclash.cc/{Y}/{M}/{Ymd}.yaml"),
        ["clashgithub.com"] = ("https://clashgithub.com/wp-content/uploads/rss/{Ymd}.txt", "https://clashgithub.com/wp-content/uploads/rss/{Ymd}.yml"),
        ["wanzhuanmi.com"] = ("https://wanzhuanmi.cczzuu.top/node/{Ymd}.txt", "https://wanzhuanmi.cczzuu.top/node/{Ymd}.yaml"),
    };

    // 代理协议链接匹配正则
    private static readonly Regex ProxyLinkRegex = new(
        @"(vmess|vless|ss(?!r|ocks)|ssr|trojan|hysteria2|socks)://[^\s<>""']+",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // 别名中的 IP:port 匹配（用于清理别名中的地址信息）
    private static readonly Regex AliasAddressRegex = new(
        @"\s*[:：_\-|,，\s]\s*(\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3})(:\d+)?\s*",
        RegexOptions.Compiled);

    // 别名中的推广/品牌文案（按长度降序排列，优先匹配更长的文本）
    private static readonly string[] AliasPromoTexts =
    [
        "米贝节点分享",
        "mibei77.com",
        "节点分享",
        "免费节点",
        "免费订阅",
        "免费代理",
        "科学上网",
        "节点订阅",
        "节点更新",
        "每日更新",
        "关注获取",
        "关注公众号",
        "欢迎关注",
        "tg群",
        "TG群",
        "t.me",
        "github.com",
    ];

    public NodeScraperService(Action<string>? log = null, Action<int>? progress = null, Func<string, Task<bool>>? confirmCallback = null)
    {
        _log = log;
        _progress = progress;
        _confirmCallback = confirmCallback;
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 3,
            ServerCertificateCustomValidationCallback = (_, _, _, _) => true,
        };
        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(15),
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/120.0.0.0 Safari/537.36");
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
    }

    /// <summary>
    /// 执行完整抓取任务，返回所有抓取到的节点链接
    /// </summary>
    public async Task<List<string>> ScrapeAllAsync(CancellationToken ct = default)
    {
        _collectedLinks = [];
        _lastPromptMilestone = 0;
        _progress?.Invoke(0);
        var allLinks = new List<string>();
        var cancelled = false;
        var userStopped = false;

        // 加载智能缓存（失败URL + 空仓库记录）
        LoadFailedUrlCache();

        // 1. 网页抓取（优先搜索指定网站，速度更快更稳定）
        try
        {
            Log(string.Format(ResUI.NodeSearchSourceStart, "Web"));
            var webLinks = await ScrapeWebAsync(ct);
            CollectLinks(allLinks, webLinks);
            Log(string.Format(ResUI.NodeSearchSourceCount, "Web", webLinks.Count));
        }
        catch (OperationCanceledException) { cancelled = true; Log(string.Format(ResUI.NodeSearchSourceCancelled, "Web")); }
        catch (Exception ex) { Log(string.Format(ResUI.NodeSearchSourceError, "Web", ex.Message)); }

        // Web 完成后询问用户是否继续抓取 GitHub
        if (!cancelled && _collectedLinks.Count > 0)
        {
            var shouldContinue = await RequestConfirmationAsync(
                string.Format(ResUI.NodeSearchConfirmContinueGitHub, _collectedLinks.Count));
            if (!shouldContinue)
            {
                userStopped = true;
                Log(ResUI.NodeSearchUserStopped);
            }
        }

        // 2. GitHub 仓库抓取
        if (!cancelled && !userStopped)
        {
            try
            {
                Log(string.Format(ResUI.NodeSearchSourceStart, "GitHub"));
                var githubLinks = await ScrapeGitHubAsync(ct);
                CollectLinks(allLinks, githubLinks);
                Log(string.Format(ResUI.NodeSearchSourceCount, "GitHub", githubLinks.Count));
            }
            catch (OperationCanceledException) { cancelled = true; Log(string.Format(ResUI.NodeSearchSourceCancelled, "GitHub")); }
            catch (Exception ex) { Log(string.Format(ResUI.NodeSearchSourceError, "GitHub", ex.Message)); }
        }

        // 3. GitHub Code Search
        if (!cancelled && !userStopped)
        {
            try
            {
                Log(string.Format(ResUI.NodeSearchSourceStart, "GitHub Code Search"));
                var codeLinks = await ScrapeGitHubCodeSearchAsync(ct);
                CollectLinks(allLinks, codeLinks);
                Log(string.Format(ResUI.NodeSearchSourceCount, "GitHub Code", codeLinks.Count));
            }
            catch (OperationCanceledException) { cancelled = true; Log(string.Format(ResUI.NodeSearchSourceCancelled, "GitHub Code")); }
            catch (Exception ex) { Log(string.Format(ResUI.NodeSearchSourceError, "GitHub Code", ex.Message)); }
        }

        // 4. 去重（字符串精确去重 + 按协议+地址+端口智能去重）
        var uniqueLinks = _collectedLinks.ToList();
        Log(string.Format(cancelled ? ResUI.NodeSearchCancelledCount : ResUI.NodeSearchUniqueCount, uniqueLinks.Count));

        // 5. 清理别名中的地址信息
        var cleanedLinks = uniqueLinks.Select(CleanNodeAlias).ToList();

        // 保存智能缓存
        SaveFailedUrlCache();

        return cleanedLinks;
    }

    private void CollectLinks(List<string> target, IEnumerable<string> links)
    {
        var batch = links.ToList();
        target.AddRange(batch);
        var previousCount = _collectedLinks.Count;
        _collectedLinks = DeduplicateLinks([.. _collectedLinks, .. batch]);
        if (_collectedLinks.Count != previousCount)
        {
            _progress?.Invoke(_collectedLinks.Count);
            _ = CheckMilestoneAsync(previousCount, _collectedLinks.Count);
        }
    }

    /// <summary>
    /// 检查是否达到节点数量里程碑，如果是则询问用户是否继续
    /// </summary>
    private async Task CheckMilestoneAsync(int previousCount, int currentCount)
    {
        if (_confirmCallback == null || currentCount <= 0) return;

        var currentMilestone = currentCount / ConfirmMilestoneInterval;
        if (currentMilestone > _lastPromptMilestone)
        {
            _lastPromptMilestone = currentMilestone;
            var shouldContinue = await RequestConfirmationAsync(
                string.Format(ResUI.NodeSearchConfirmContinueMilestone, currentCount));
            if (!shouldContinue)
            {
                Log(ResUI.NodeSearchUserStopped);
            }
        }
    }

    /// <summary>
    /// 请求用户确认是否继续抓取
    /// </summary>
    private async Task<bool> RequestConfirmationAsync(string message)
    {
        if (_confirmCallback == null) return true;
        try
        {
            return await _confirmCallback(message);
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    /// 智能去重：先精确去重，再按「协议+地址+端口」指纹去重，
    /// 同一服务器只保留首次出现的链接
    /// </summary>
    public static List<string> DeduplicateLinks(List<string> links)
    {
        // 第一步：精确字符串去重
        var distinct = links.Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        // 第二步：按服务器指纹去重（protocol://address:port）
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<string>();
        var subscriptionUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var link in distinct)
        {
            // 订阅URL单独去重（同一订阅源只保留一次）
            if (link.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || link.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                var normalizedUrl = NormalizeSubscriptionUrl(link);
                if (subscriptionUrls.Add(normalizedUrl))
                {
                    result.Add(link);
                }
                continue;
            }

            // 提取协议链接的指纹
            var fingerprint = ExtractLinkFingerprint(link);
            if (fingerprint != null)
            {
                if (seen.Add(fingerprint))
                {
                    result.Add(link);
                }
            }
            else
            {
                // 无法解析指纹的链接直接保留
                result.Add(link);
            }
        }

        return result;
    }

    /// <summary>
    /// 提取代理链接的指纹：protocol://address:port
    /// </summary>
    private static string? ExtractLinkFingerprint(string link)
    {
        try
        {
            var uri = new Uri(link);
            var scheme = uri.Scheme.ToLowerInvariant();
            if (!Regex.IsMatch(scheme, "^(vmess|vless|ss|ssr|trojan|hysteria2|socks|tuic)$"))
                return null;
            var host = uri.Host.ToLowerInvariant();
            var port = uri.Port > 0 ? uri.Port : 0;
            return $"{scheme}://{host}:{port}";
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 规范化订阅URL，去除查询参数和尾部斜杠，用于去重比较
    /// </summary>
    private static string NormalizeSubscriptionUrl(string url)
    {
        try
        {
            var uri = new Uri(url);
            return $"{uri.Scheme}://{uri.Host}{uri.AbsolutePath}".TrimEnd('/');
        }
        catch
        {
            return url.TrimEnd('/');
        }
    }

    #region GitHub Scraper

    private async Task<List<string>> ScrapeGitHubAsync(CancellationToken ct)
    {
        var allLinks = new List<string>();
        var repos = new Dictionary<string, string>();

        // 添加固定仓库
        foreach (var repo in GitHubRepos)
        {
            repos[repo] = "";
        }

        // 搜索仓库
        foreach (var query in GitHubSearchQueries)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var url = $"https://api.github.com/search/repositories?q={Uri.EscapeDataString(query)}&sort=updated&per_page=10";
                var response = await HttpGetAsync(url, ct);
                if (response == null) continue;

                var result = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(response);
                if (result.TryGetProperty("items", out var items))
                {
                    foreach (var item in items.EnumerateArray())
                    {
                        if (item.TryGetProperty("full_name", out var fullName))
                        {
                            // 智能策略：排除长时间未更新的仓库
                            if (item.TryGetProperty("pushed_at", out var pushedAt))
                            {
                                if (DateTime.TryParse(pushedAt.GetString(), out var pushedDate))
                                {
                                    var daysSinceUpdate = (DateTime.Now - pushedDate).TotalDays;
                                    if (daysSinceUpdate > 30)
                                    {
                                        Log(string.Format(ResUI.NodeSearchRepoSkippedStale, fullName.GetString(), (int)daysSinceUpdate));
                                        continue;
                                    }
                                }
                            }

                            var branch = item.TryGetProperty("default_branch", out var b) ? b.GetString() ?? "" : "";
                            repos[fullName.GetString()!] = branch;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log(string.Format(ResUI.NodeSearchRequestFailed, "GitHub", query, ex.Message));
            }
            // GitHub API 限速保护
            await Task.Delay(3000, ct);
        }

        Log(string.Format(ResUI.NodeSearchRepositories, repos.Count));

        // 抓取每个仓库
        foreach (var (repo, defaultBranch) in repos)
        {
            if (ct.IsCancellationRequested) break;

            // 智能策略：跳过上次已确认无内容的仓库
            if (_emptyRepos.Contains(repo))
            {
                Log(string.Format(ResUI.NodeSearchRepoSkippedEmpty, repo));
                continue;
            }

            try
            {
                var links = await ScrapeGitHubRepoAsync(repo, defaultBranch, ct);
                CollectLinks(allLinks, links);
                Log(string.Format(ResUI.NodeSearchTargetCount, "GitHub", repo, links.Count));

                // 智能策略：记录无内容的仓库
                if (links.Count == 0)
                {
                    _emptyRepos.Add(repo);
                }
            }
            catch (Exception ex)
            {
                Log(string.Format(ResUI.NodeSearchRequestFailed, "GitHub", repo, ex.Message));
            }
        }

        return allLinks;
    }

    private async Task<List<string>> ScrapeGitHubRepoAsync(string repo, string defaultBranch, CancellationToken ct)
    {
        var links = new List<string>();
        var branch = defaultBranch.IsNotEmpty() ? defaultBranch : "main";

        // 1. 抓取 README
        var branches = new[] { branch, "main", "master" }.Where(b => b.IsNotEmpty()).Distinct().ToArray();
        string? readmeContent = null;
        foreach (var b in branches)
        {
            var readmeUrl = $"https://raw.githubusercontent.com/{repo}/{b}/README.md";
            readmeContent = await HttpGetAsync(readmeUrl, ct);
            if (readmeContent != null)
            {
                branch = b;
                break;
            }
        }

        if (readmeContent != null)
        {
            CollectLinks(links, ExtractProxyLinks(readmeContent));
            var subUrls = ExtractSubscriptionUrls(readmeContent);
            foreach (var subUrl in subUrls)
            {
                if (ct.IsCancellationRequested) break;
                var subLinks = await FetchSubscriptionAsync(subUrl, ct);
                CollectLinks(links, subLinks);
            }
        }

        // 2. 发现订阅文件
        var files = await FindSubscriptionFilesAsync(repo, branch, ct);
        foreach (var file in files)
        {
            if (ct.IsCancellationRequested) break;
            var encodedPath = string.Join("/", file.Split('/').Select(Uri.EscapeDataString));
            var fileUrl = $"https://raw.githubusercontent.com/{repo}/{Uri.EscapeDataString(branch)}/{encodedPath}";
            var content = await HttpGetAsync(fileUrl, ct);
            if (content != null)
            {
                CollectLinks(links, ParseBase64Subscription(content));
                CollectLinks(links, ExtractProxyLinks(content));
            }
        }

        return links.Distinct().ToList();
    }

    private async Task<List<string>> FindSubscriptionFilesAsync(string repo, string branch, CancellationToken ct)
    {
        var result = new List<string>();
        try
        {
            var url = $"https://api.github.com/repos/{repo}/git/trees/{Uri.EscapeDataString(branch)}?recursive=1";
            var response = await HttpGetAsync(url, ct);
            if (response == null) return result;

            var json = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(response);
            if (!json.TryGetProperty("tree", out var tree)) return result;

            var priorityFiles = new List<string>();
            var otherFiles = new List<string>();

            foreach (var entry in tree.EnumerateArray())
            {
                if (entry.GetProperty("value").GetString() != "blob") continue;
                var path = entry.GetProperty("path").GetString();
                if (path == null) continue;
                if (!Regex.IsMatch(path, @"\.(?:txt|ya?ml)$", RegexOptions.IgnoreCase)) continue;
                if (entry.TryGetProperty("size", out var size) && size.GetInt64() > 1048576) continue;
                if (Regex.IsMatch(path, @"(?:^|/)(?:readme|license|changelog|code_of_conduct)(?:\.|$)", RegexOptions.IgnoreCase)) continue;
                if (Regex.IsMatch(path, @"(?:^|/)\.github/", RegexOptions.IgnoreCase)) continue;

                if (Regex.IsMatch(path, @"(?:^|/)(?:sub|nodes?|proxies?|clash|v2ray|list)(?:[._-][^/]*)?(?:/|\.|$)", RegexOptions.IgnoreCase))
                    priorityFiles.Add(path);
                else
                    otherFiles.Add(path);
            }

            result.AddRange(priorityFiles);
            result.AddRange(otherFiles);
            if (result.Count > 12) result = result.Take(12).ToList();
        }
        catch (Exception ex)
        {
            Log(string.Format(ResUI.NodeSearchRequestFailed, "GitHub", repo, ex.Message));
        }
        return result;
    }

    /// <summary>
    /// 通过 GitHub Code Search API 直接搜索含代理节点链接的公开文件
    /// </summary>
    private async Task<List<string>> ScrapeGitHubCodeSearchAsync(CancellationToken ct)
    {
        var allLinks = new List<string>();

        // Code Search 查询词（搜索包含节点链接的文件）
        var codeQueries = new[]
        {
            "vmess:// extension:txt",
            "vless:// extension:txt",
            "vmess:// path:sub",
            "vless:// path:sub",
            "vmess:// path:nodes",
            "trojan:// extension:txt",
            "ss:// extension:txt",
            "vmess:// filename:README",
        };

        foreach (var query in codeQueries)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var url = $"https://api.github.com/search/code?q={Uri.EscapeDataString(query)}&per_page=5";
                var response = await HttpGetAsync(url, ct);
                if (response == null) continue;

                var result = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(response);
                if (!result.TryGetProperty("items", out var items)) continue;

                var fileCount = 0;
                foreach (var item in items.EnumerateArray())
                {
                    if (ct.IsCancellationRequested) break;

                    // 提取仓库和文件路径
                    var repo = item.TryGetProperty("repository", out var repoEl)
                        && repoEl.TryGetProperty("full_name", out var repoName)
                        ? repoName.GetString() : null;
                    var path = item.TryGetProperty("path", out var pathEl) ? pathEl.GetString() : null;

                    if (repo == null || path == null) continue;

                    var rawUrl = $"https://raw.githubusercontent.com/{repo}/HEAD/{path}";
                    Log(string.Format(ResUI.NodeSearchDownload, "GitHub Code", $"{repo}/{path}"));
                    var content = await HttpGetAsync(rawUrl, ct);
                    if (content == null) continue;

                    var links = ParseBase64Subscription(content);
                    links.AddRange(ExtractProxyLinks(content));
                    var distinct = links.Distinct().ToList();
                    CollectLinks(allLinks, distinct);
                    fileCount++;
                    Log(string.Format(ResUI.NodeSearchSourceCount, "GitHub Code", distinct.Count));

                    // 限制每个查询最多处理 5 个文件
                    if (fileCount >= 5) break;
                }

                // GitHub API 未认证时限速 10次/分钟，等待一下
                await Task.Delay(6000, ct);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex)
            {
                Log(string.Format(ResUI.NodeSearchRequestFailed, "GitHub Code", query, ex.Message));
            }
        }

        return allLinks.Distinct().ToList();
    }

    #endregion

    #region Web Scraper

    private async Task<List<string>> ScrapeWebAsync(CancellationToken ct)
    {
        var allLinks = new List<string>();
        foreach (var target in WebTargets)
        {
            if (ct.IsCancellationRequested) break;
            try
            {
                var links = await ScrapeSiteAsync(target, ct);
                CollectLinks(allLinks, links);
                Log(string.Format(ResUI.NodeSearchTargetCount, "Web", target, links.Count));
            }
            catch (Exception ex)
            {
                Log(string.Format(ResUI.NodeSearchRequestFailed, "Web", target, ex.Message));
            }
        }
        return allLinks.Distinct().ToList();
    }

    private async Task<List<string>> ScrapeSiteAsync(string url, CancellationToken ct)
    {
        var host = new Uri(url).Host.Replace("www.", "");

        if (KnownTxtPatterns.ContainsKey(host))
        {
            return await ScrapeKnownSiteAsync(url, host, ct);
        }

        return await ScrapeGenericSiteAsync(url, ct);
    }

    private async Task<List<string>> ScrapeKnownSiteAsync(string baseUrl, string host, CancellationToken ct)
    {
        var links = new List<string>();
        var patterns = KnownTxtPatterns[host];

        // 策略1: 按日期预测 .txt URL
        var dates = new[]
        {
            DateTime.Now.ToString("yyyyMMdd"),
            DateTime.Now.AddDays(-1).ToString("yyyyMMdd"),
            DateTime.Now.AddDays(-2).ToString("yyyyMMdd"),
        };

        foreach (var date in dates)
        {
            if (ct.IsCancellationRequested) break;
            var txtUrl = patterns.Txt
                .Replace("{Ymd}", date)
                .Replace("{Y}", date[..4])
                .Replace("{M}", int.Parse(date[4..6]).ToString());

            Log(string.Format(ResUI.NodeSearchPredictUrl, txtUrl));
            var txtLinks = await FetchAndParseTxtAsync(txtUrl, ct);
            if (txtLinks.Count > 0)
            {
                Log(string.Format(ResUI.NodeSearchNodeCount, txtLinks.Count));
                CollectLinks(links, txtLinks);
                break;
            }
        }

        // 策略2: 从最新文章详情页提取
        if (links.Count == 0)
        {
            Log(ResUI.NodeSearchPredictionMiss);
            var html = await HttpGetAsync(baseUrl, ct);
            if (html != null)
            {
                var articles = ExtractLatestArticles(html, baseUrl);
                Log(string.Format(ResUI.NodeSearchArticles, articles.Count));
                foreach (var articleUrl in articles.Take(3))
                {
                    if (ct.IsCancellationRequested) break;
                    Log(string.Format(ResUI.NodeSearchArticle, articleUrl));
                    var articleLinks = await ScrapeArticleDetailAsync(articleUrl, ct);
                    Log(string.Format(ResUI.NodeSearchSourceCount, "Web", articleLinks.Count));
                    CollectLinks(links, articleLinks);
                }
            }
        }

        return links.Distinct().ToList();
    }

    private async Task<List<string>> ScrapeGenericSiteAsync(string url, CancellationToken ct)
    {
        var html = await HttpGetAsync(url, ct);
        if (html == null) return [];

        var links = new List<string>();

        var articles = ExtractLatestArticles(html, url);
        Log(string.Format(ResUI.NodeSearchArticles, articles.Count));

        foreach (var articleUrl in articles.Take(3))
        {
            if (ct.IsCancellationRequested) break;
            Log(string.Format(ResUI.NodeSearchArticle, articleUrl));
            var articleLinks = await ScrapeArticleDetailAsync(articleUrl, ct);
            Log(string.Format(ResUI.NodeSearchSourceCount, "Web", articleLinks.Count));
            CollectLinks(links, articleLinks);
        }

        CollectLinks(links, ExtractProxyLinks(html));
        CollectLinks(links, await FetchSubscriptionFromUrlsAsync(html, ct));
        CollectLinks(links, ExtractFromCodeBlocks(html));

        return links.Distinct().ToList();
    }

    private async Task<List<string>> ScrapeArticleDetailAsync(string url, CancellationToken ct)
    {
        var html = await HttpGetAsync(url, ct);
        if (html == null) return [];

        var links = new List<string>();

        // 提取 .txt/.yaml 订阅文件链接
        var txtUrls = ExtractTxtUrlsFromPage(html, url);
        foreach (var txtUrl in txtUrls)
        {
            if (ct.IsCancellationRequested) break;
            Log(string.Format(ResUI.NodeSearchTextFile, txtUrl));
            var txtLinks = await FetchAndParseTxtAsync(txtUrl, ct);
            Log(string.Format(ResUI.NodeSearchNodeCount, txtLinks.Count));
            CollectLinks(links, txtLinks);
        }

        CollectLinks(links, ExtractProxyLinks(html));

        // 提取订阅 URL
        var subUrls = ExtractSubscriptionUrls(html);
        foreach (var subUrl in subUrls.Take(3))
        {
            if (ct.IsCancellationRequested) break;
            if (txtUrls.Contains(subUrl)) continue;
            Log(string.Format(ResUI.NodeSearchSubscription, subUrl));
            var subLinks = await FetchSubscriptionAsync(subUrl, ct);
            Log(string.Format(ResUI.NodeSearchNodeCount, subLinks.Count));
            CollectLinks(links, subLinks);
        }

        CollectLinks(links, ExtractFromCodeBlocks(html));
        CollectLinks(links, ExtractBase64FromDivs(html));

        return links.Distinct().ToList();
    }

    private async Task<List<string>> FetchAndParseTxtAsync(string url, CancellationToken ct)
    {
        var content = await HttpGetAsync(url, ct);
        if (content == null) return [];
        Log(string.Format(ResUI.NodeSearchTextDownloaded, url, content.Length));
        return ParseBase64Subscription(content);
    }

    private async Task<List<string>> FetchSubscriptionAsync(string url, CancellationToken ct)
    {
        url = url.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}');
        url = Regex.Replace(url, @"^https?://github\.com/([^/]+/[^/]+)/blob/([^/]+)/(.*)$",
            "https://raw.githubusercontent.com/$1/$2/$3");
        var content = await HttpGetAsync(url, ct);
        if (content == null) return [];
        return ParseBase64Subscription(content).Concat(ExtractProxyLinks(content)).Distinct().ToList();
    }

    private async Task<List<string>> FetchSubscriptionFromUrlsAsync(string html, CancellationToken ct)
    {
        var links = new List<string>();
        var subUrls = ExtractSubscriptionUrls(html).Take(3);
        foreach (var subUrl in subUrls)
        {
            if (ct.IsCancellationRequested) break;
            Log(string.Format(ResUI.NodeSearchSubscription, subUrl));
            var subLinks = await FetchSubscriptionAsync(subUrl, ct);
            CollectLinks(links, subLinks);
        }
        return links;
    }

    #endregion

    #region HTML Parsing

    /// <summary>
    /// 从文本中提取所有代理链接
    /// </summary>
    public static List<string> ExtractProxyLinks(string text)
    {
        var links = new List<string>();
        var matches = ProxyLinkRegex.Matches(text);
        foreach (Match match in matches)
        {
            var link = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', ']', '}', '\'', '"');
            links.Add(link);
        }
        return links.Distinct().ToList();
    }

    /// <summary>
    /// 从文本中提取订阅URL
    /// </summary>
    public static List<string> ExtractSubscriptionUrls(string text)
    {
        var urls = new List<string>();
        var patterns = new[]
        {
            @"https?://[^\s<>""'\)]+?\.txt",
            @"https?://[^\s<>""'\)]+?\.ya?ml",
            @"https?://[^\s<>""'\)]+(?:sub|subscribe|subscription|link|clash|proxy|node|config)[^\s<>""'\)]*",
            @"https?://raw\.githubusercontent\.com/[^\s<>""'\)]+",
            @"https?://gist\.githubusercontent\.com/[^\s<>""'\)]+",
        };
        foreach (var pattern in patterns)
        {
            var matches = Regex.Matches(text, pattern, RegexOptions.IgnoreCase);
            foreach (Match match in matches)
            {
                urls.Add(match.Value.TrimEnd('.', ',', ';'));
            }
        }
        return urls.Distinct().ToList();
    }

    /// <summary>
    /// 解析base64编码的订阅内容
    /// </summary>
    public static List<string> ParseBase64Subscription(string content)
    {
        var links = new List<string>();
        content = content.Trim();
        if (string.IsNullOrEmpty(content)) return links;

        // 策略1: 直接提取明文协议链接
        var directLinks = ExtractProxyLinks(content);
        if (directLinks.Count >= 3) return directLinks;

        // 策略2: 尝试整体 base64 解码
        var cleanContent = Regex.Replace(content, @"[\r\n\s]+", "");
        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(cleanContent));
            if (decoded.Length > 10)
            {
                var decodedLinks = ExtractProxyLinks(decoded);
                if (decodedLinks.Count > directLinks.Count)
                {
                    directLinks = decodedLinks;
                }
            }
        }
        catch { }

        // 策略3: 逐行处理
        var perLineLinks = new List<string>();
        var lines = content.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;

            if (Regex.IsMatch(trimmed, @"^(vmess|vless|ss|ssr|trojan|hysteria2|socks)://", RegexOptions.IgnoreCase))
            {
                perLineLinks.Add(trimmed);
                continue;
            }

            try
            {
                var lineDecoded = Encoding.UTF8.GetString(Convert.FromBase64String(trimmed));
                if (Regex.IsMatch(lineDecoded, @"^(vmess|vless|ss|ssr|trojan|hysteria2|socks)://", RegexOptions.IgnoreCase))
                {
                    perLineLinks.Add(lineDecoded);
                }
                else
                {
                    var subLines = lineDecoded.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                    foreach (var subLine in subLines)
                    {
                        if (Regex.IsMatch(subLine.Trim(), @"^(vmess|vless|ss|ssr|trojan|hysteria2|socks)://", RegexOptions.IgnoreCase))
                        {
                            perLineLinks.Add(subLine.Trim());
                        }
                    }
                }
            }
            catch { }
        }

        return directLinks.Count >= perLineLinks.Count
            ? directLinks.Distinct().ToList()
            : perLineLinks.Distinct().ToList();
    }

    /// <summary>
    /// 从HTML中提取文章链接
    /// </summary>
    private List<string> ExtractLatestArticles(string html, string baseUrl)
    {
        var candidates = new List<(string Url, int Score)>();
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri);
        if (baseUri == null) return [];
        var baseHost = baseUri.Host;

        // 策略A: 从语义化容器提取
        var containerPattern = @"<(?:article|div|li|section)[^>]*(?:class|id)=[""'][^""']*(?:post|article|entry|item|list|card|content)[^""']*[""'][^>]*>(.*?)</(?:article|div|li|section)>";
        var containers = Regex.Matches(html, containerPattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        foreach (Match container in containers)
        {
            var linkMatches = Regex.Matches(container.Value, @"<a[^>]+href=[""']([^""']+)[""'][^>]*>", RegexOptions.IgnoreCase);
            foreach (Match linkMatch in linkMatches)
            {
                var link = ResolveUrl(linkMatch.Groups[1].Value, baseUrl);
                if (IsArticleUrl(link, baseHost))
                {
                    candidates.Add((link, 50));
                }
            }
        }

        // 策略B: 日期URL模式
        var dateMatches = Regex.Matches(html, @"<a[^>]+href=[""']([^""']*/\d{4}[/\-]\d{1,2}(?:[/\-]\d{1,2})?/[^""']*)[""'][^>]*>", RegexOptions.IgnoreCase);
        foreach (Match match in dateMatches)
        {
            var link = ResolveUrl(match.Groups[1].Value, baseUrl);
            if (IsArticleUrl(link, baseHost))
            {
                candidates.Add((link, 60));
            }
        }

        // 策略C: 常见文章URL模式
        var urlPatterns = @"<a[^>]+href=[""']([^""']*(?:/archives/|/posts/|/p/|/a/|/article/|/post/|\.html)[^""']*)[""'][^>]*>";
        var urlMatches = Regex.Matches(html, urlPatterns, RegexOptions.IgnoreCase);
        foreach (Match match in urlMatches)
        {
            var link = ResolveUrl(match.Groups[1].Value, baseUrl);
            if (IsArticleUrl(link, baseHost))
            {
                candidates.Add((link, 40));
            }
        }

        // 策略D: 关键词匹配
        var keywords = "订阅|节点|免费|clash|v2ray|ssr|vmess|vless|trojan|shadowsocks|代理|科学上网|翻墙";
        var keywordPattern = $@"<a[^>]+href=[""']([^""']+)[""'][^>]*>[^<]*(?:{keywords})[^<]*</a>";
        var keywordMatches = Regex.Matches(html, keywordPattern, RegexOptions.IgnoreCase);
        foreach (Match match in keywordMatches)
        {
            var link = ResolveUrl(match.Groups[1].Value, baseUrl);
            if (IsArticleUrl(link, baseHost))
            {
                candidates.Add((link, 55));
            }
        }

        // 去重并排序
        var unique = candidates
            .GroupBy(c => c.Url.TrimEnd('/'))
            .Select(g => (Url: g.Key, Score: g.Max(c => c.Score)))
            .OrderByDescending(c => c.Score)
            .Take(5)
            .Select(c => c.Url)
            .ToList();

        return unique;
    }

    /// <summary>
    /// 从页面HTML中提取 .txt/.yaml 订阅文件URL
    /// </summary>
    private List<string> ExtractTxtUrlsFromPage(string html, string pageUrl)
    {
        var urls = new List<string>();

        // 从文本中提取 .txt/.yaml URL
        var fullText = StripHtmlTags(html);
        var matches = Regex.Matches(fullText, @"https?://[^\s<>""']+?\.(?:txt|yaml|yml)", RegexOptions.IgnoreCase);
        foreach (Match match in matches)
        {
            urls.Add(ResolveUrl(match.Value, pageUrl));
        }

        // 从 <a> 标签提取
        matches = Regex.Matches(html, @"<a[^>]+href=[""']([^""']+\.txt)[""'][^>]*>", RegexOptions.IgnoreCase);
        foreach (Match match in matches)
        {
            urls.Add(ResolveUrl(match.Groups[1].Value, pageUrl));
        }

        return urls.Distinct().ToList();
    }

    /// <summary>
    /// 从 code/pre 标签提取 base64 内容并解析
    /// </summary>
    private List<string> ExtractFromCodeBlocks(string html)
    {
        var links = new List<string>();
        var matches = Regex.Matches(html, @"<(code|pre)[^>]*>(.*?)</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        foreach (Match match in matches)
        {
            var text = StripHtmlTags(match.Groups[2].Value).Trim();
            if (string.IsNullOrEmpty(text)) continue;
            links.AddRange(ParseBase64Subscription(text));
            links.AddRange(ExtractProxyLinks(text));
        }
        return links.Distinct().ToList();
    }

    /// <summary>
    /// 从 div/section 提取 base64 编码的订阅内容
    /// </summary>
    private List<string> ExtractBase64FromDivs(string html)
    {
        var links = new List<string>();
        var pattern = @"<(?:div|section|p|span)[^>]*(?:class|id)=[""'][^""']*(?:content|text|body|detail|info|hide|secret|node|sub|clash|link|subscribe|download|panel|card)[^""']*[""'][^>]*>(.*?)</(?:div|section|p|span)>";
        var matches = Regex.Matches(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline);
        foreach (Match match in matches)
        {
            var text = StripHtmlTags(match.Groups[1].Value).Trim();
            if (text.Length < 20) continue;
            links.AddRange(ParseBase64Subscription(text));
            links.AddRange(ExtractProxyLinks(text));
        }
        return links.Distinct().ToList();
    }

    #endregion

    #region Smart Cache

    private void LoadFailedUrlCache()
    {
        try
        {
            var cachePath = Utils.GetTempPath(FailedUrlCacheFile);
            if (File.Exists(cachePath))
            {
                var json = File.ReadAllText(cachePath);
                var cached = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, DateTime>>(json);
                if (cached != null)
                {
                    // 只保留未过期的条目
                    var now = DateTime.Now;
                    _failedUrlCache = cached.Where(kv => now - kv.Value < FailedUrlTTL)
                                            .ToDictionary(kv => kv.Key, kv => kv.Value);
                }
            }

            if (_failedUrlCache.Count > 0)
                Log(string.Format(ResUI.NodeSearchCacheLoaded, _failedUrlCache.Count));
        }
        catch (Exception ex)
        {
            Log(string.Format(ResUI.NodeSearchCacheLoadFailed, ex.Message));
            _failedUrlCache = new();
        }
    }

    private void SaveFailedUrlCache()
    {
        try
        {
            var cachePath = Utils.GetTempPath(FailedUrlCacheFile);
            var json = System.Text.Json.JsonSerializer.Serialize(_failedUrlCache);
            File.WriteAllText(cachePath, json);
            Log(string.Format(ResUI.NodeSearchCacheSaved, _failedUrlCache.Count, _emptyRepos.Count));
        }
        catch (Exception ex)
        {
            Log(string.Format(ResUI.NodeSearchCacheSaveFailed, ex.Message));
        }
    }

    #endregion

    #region Helpers

    private async Task<string?> HttpGetAsync(string url, CancellationToken ct)
    {
        // 智能策略：跳过已知失败的URL
        if (_failedUrlCache.TryGetValue(url, out var failTime))
        {
            if (DateTime.Now - failTime < FailedUrlTTL)
            {
                return null;
            }
            _failedUrlCache.Remove(url); // TTL过期，重试
        }

        try
        {
            var response = await _httpClient.GetAsync(url, ct);

            // 永久失败的HTTP状态码，缓存以避免重复请求
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound
                || response.StatusCode == System.Net.HttpStatusCode.Gone)
            {
                _failedUrlCache[url] = DateTime.Now;
                Log(string.Format(ResUI.NodeSearchRequestFailed, "HTTP", url, (int)response.StatusCode));
                return null;
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(ct);
        }
        catch (Exception ex)
        {
            Log(string.Format(ResUI.NodeSearchRequestFailed, "HTTP", url, ex.Message));
            return null;
        }
    }

    private string ResolveUrl(string link, string baseUrl)
    {
        if (link.StartsWith("//"))
        {
            Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri);
            return $"{baseUri?.Scheme}:{link}";
        }
        if (Uri.TryCreate(link, UriKind.Absolute, out _)) return link;
        if (Uri.TryCreate(new Uri(baseUrl), link, out var resolved)) return resolved.ToString();
        return link;
    }

    private bool IsArticleUrl(string url, string baseHost)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Host != baseHost) return false;
        if (Regex.IsMatch(url, @"\.(css|js|png|jpg|gif|ico|pdf|xml|json|zip|rar|svg|woff|ttf|txt|yaml|yml)$", RegexOptions.IgnoreCase)) return false;
        if (Regex.IsMatch(url, @"/(tag|category|page|author|login|register|about|contact|feed|sitemap|search|wp-admin|wp-login)", RegexOptions.IgnoreCase)) return false;
        var path = uri.AbsolutePath;
        if (path == "/" || path == "/index.html" || path == "/index.php") return false;
        return true;
    }

    private static string StripHtmlTags(string html)
    {
        html = Regex.Replace(html, @"<script[^>]*>.*?</script>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<style[^>]*>.*?</style>", "", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        html = Regex.Replace(html, @"<(br|p|div|li|h[1-6])[^>]*>", "\n", RegexOptions.IgnoreCase);
        var text = Regex.Replace(html, "<[^>]+>", "");
        return System.Net.WebUtility.HtmlDecode(text);
    }

    /// <summary>
    /// 清理节点别名，去掉别名（fragment/#部分）中的 IP 地址、端口和推广文案
    /// 例如 "🇺🇸US_1.2.3.4:443_米贝节点分享" → "🇺🇸US"
    /// </summary>
    public static string CleanNodeAlias(string link)
    {
        if (string.IsNullOrEmpty(link)) return link;

        try
        {
            // vmess JSON 格式: vmess://base64({"ps":"..."})
            if (link.StartsWith("vmess://", StringComparison.OrdinalIgnoreCase))
            {
                var base64Part = link[8..];
                var json = Encoding.UTF8.GetString(Convert.FromBase64String(base64Part));
                var obj = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(json);
                if (obj.TryGetProperty("ps", out var psEl))
                {
                    var cleaned = CleanAliasText(psEl.GetString() ?? "");
                    if (cleaned.Length > 0)
                    {
                        var dict = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, System.Text.Json.JsonElement>>(json)!;
                        dict["ps"] = System.Text.Json.JsonSerializer.SerializeToElement(cleaned);
                        var newJson = System.Text.Json.JsonSerializer.Serialize(dict);
                        return "vmess://" + Convert.ToBase64String(Encoding.UTF8.GetBytes(newJson));
                    }
                }
                return link;
            }

            // 标准格式: protocol://...#fragment
            var hashIndex = link.IndexOf('#');
            if (hashIndex < 0) return link;

            var alias = Uri.UnescapeDataString(link[(hashIndex + 1)..]);
            var cleanedAlias = CleanAliasText(alias);

            if (cleanedAlias.Length == 0 || cleanedAlias == alias) return link;

            return link[..(hashIndex + 1)] + Uri.EscapeDataString(cleanedAlias);
        }
        catch
        {
            return link;
        }
    }

    /// <summary>
    /// 清理别名字符串：去掉 IP:port 和推广文案，再去掉多余的分隔符
    /// </summary>
    private static string CleanAliasText(string text)
    {
        // 去掉推广文案
        foreach (var promo in AliasPromoTexts)
        {
            text = text.Replace(promo, "");
        }
        // 去掉 IP:port
        text = AliasAddressRegex.Replace(text, "");
        // 去掉首尾多余的分隔符
        return text.Trim(' ', '_', '-', '|', ',', '，', ':', '：', '\t');
    }

    private void Log(string message)
    {
        _log?.Invoke(message);
        Logging.SaveLog($"{_tag} - {message}");
    }

    #endregion
}
