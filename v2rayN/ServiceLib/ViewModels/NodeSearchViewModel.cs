namespace ServiceLib.ViewModels;

/// <summary>
/// 节点搜索弹窗的ViewModel - 控制抓取流程和导入逻辑
/// </summary>
public partial class NodeSearchViewModel : MyReactiveObject, ICloseable
{
    public event EventHandler? RequestClose;

    private static readonly string _tag = "NodeSearchViewModel";
    private CancellationTokenSource? _cts;
    private readonly NodeScraperService _scraper;

    public Interaction<string, bool> ShowYesNoInteraction { get; } = new();
    public Interaction<RxVoid, bool> AuthorizeSearchInteraction { get; } = new();

    [Reactive]
    public partial bool IsRunning { get; set; }

    [Reactive]
    public partial bool CanStart { get; set; }

    [Reactive]
    public partial bool CanImport { get; set; }

    [Reactive]
    public partial string LogText { get; set; }

    [Reactive]
    public partial int FoundCount { get; set; }

    [Reactive]
    public partial string StatusText { get; set; }

    public ReactiveCommand<RxVoid, RxVoid> StartCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> StopCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> ImportCmd { get; }
    public ReactiveCommand<RxVoid, RxVoid> CloseCmd { get; }

    private List<string> _scrapedLinks = [];
    private SubItem? _importGroup;
    private bool _isImporting;
    private bool _isAuthorizing;
    private bool _isClosed;

    public NodeSearchViewModel()
    {
        _config = AppManager.Instance.Config;
        _scraper = new NodeScraperService(
            msg => AppendLog(msg),
            count => RxSchedulers.MainThreadScheduler.Schedule(() => FoundCount = count),
            async msg => await ConfirmScrapeAsync(msg));

        IsRunning = false;
        CanStart = true;
        CanImport = false;
        LogText = string.Empty;
        FoundCount = 0;
        StatusText = ResUI.NodeSearchReady;

        StartCmd = ReactiveCommand.CreateFromTask(async () => await StartScrapeAsync());
        StopCmd = ReactiveCommand.CreateFromTask(async () => await StopScrapeAsync());
        ImportCmd = ReactiveCommand.CreateFromTask(
            async () => await ImportNodesAsync(),
            this.WhenAnyValue(x => x.CanImport));
        CloseCmd = ReactiveCommand.Create(() =>
        {
            NotifyClosed();
            RequestClose?.Invoke(this, EventArgs.Empty);
        });
    }

    public void NotifyClosed()
    {
        _isClosed = true;
        _cts?.Cancel();
    }

    private void AppendLog(string message)
    {
        RxSchedulers.MainThreadScheduler.Schedule(() =>
        {
            LogText += message + Environment.NewLine;
        });
    }

    /// <summary>
    /// 抓取过程中询问用户是否继续
    /// </summary>
    private async Task<bool> ConfirmScrapeAsync(string message)
    {
        var tcs = new TaskCompletionSource<bool>();
        RxSchedulers.MainThreadScheduler.Schedule(async () =>
        {
            try
            {
                var result = await ShowYesNoInteraction.HandleSafe(message);
                tcs.TrySetResult(result);
                if (!result)
                {
                    _cts?.Cancel();
                }
            }
            catch
            {
                tcs.TrySetResult(true);
            }
        });
        return await tcs.Task;
    }

    private async Task StartScrapeAsync()
    {
        if (IsRunning || _isImporting || _isAuthorizing || _isClosed) return;

        _isAuthorizing = true;
        CanStart = false;
        var couldImport = CanImport;
        CanImport = false;
        try
        {
            if (OperatingSystem.IsWindows()
                && !await AuthorizeSearchInteraction.Handle(RxVoid.Default))
            {
                return;
            }
            if (_isClosed)
            {
                return;
            }
        }
        catch (Exception ex)
        {
            Logging.SaveLog(_tag, ex);
            StatusText = ResUI.NodeSearchAccessFailed;
            AppendLog(string.Format(ResUI.NodeSearchError, ex.Message));
            NoticeManager.Instance.Enqueue($"{ResUI.NodeSearchAccessFailed}: {ex.Message}");
            return;
        }
        finally
        {
            _isAuthorizing = false;
            CanStart = true;
            CanImport = couldImport;
        }

        IsRunning = true;
        CanStart = false;
        CanImport = false;
        FoundCount = 0;
        LogText = string.Empty;
        StatusText = ResUI.NodeSearchSearching;
        _scrapedLinks = [];

        _cts = new CancellationTokenSource();

        try
        {
            // ScrapeAllAsync 内部已处理取消，会返回已抓取的部分结果
            var links = await Task.Run(async () => await _scraper.ScrapeAllAsync(_cts.Token));
            _scrapedLinks = links;
            FoundCount = links.Count;

            if (links.Count > 0)
            {
                CanImport = true;
                StatusText = string.Format(ResUI.NodeSearchComplete, links.Count);
                AppendLog(Environment.NewLine + StatusText);
                AppendLog(ResUI.NodeSearchImportHint);
            }
            else
            {
                StatusText = ResUI.NodeSearchEmpty;
                AppendLog(Environment.NewLine + StatusText);
            }
        }
        catch (Exception ex)
        {
            StatusText = ResUI.NodeSearchFailed;
            AppendLog(Environment.NewLine + string.Format(ResUI.NodeSearchError, ex.Message));
            Logging.SaveLog(_tag, ex);
        }
        finally
        {
            IsRunning = false;
            CanStart = true;
        }
    }

    private Task StopScrapeAsync()
    {
        _cts?.Cancel();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 将抓取的节点导入到独立分组
    /// </summary>
    private async Task ImportNodesAsync()
    {
        if (_isImporting || IsRunning || _isAuthorizing)
        {
            return;
        }
        if (_scrapedLinks.Count == 0)
        {
            NoticeManager.Instance.Enqueue(ResUI.NodeSearchNoImport);
            return;
        }

        _isImporting = true;
        CanImport = false;
        CanStart = false;
        var imported = false;
        StatusText = ResUI.NodeSearchImporting;
        AppendLog(Environment.NewLine + StatusText);

        try
        {
            var linksText = string.Join(Environment.NewLine, _scrapedLinks);

            if (_importGroup == null)
            {
                var group = new SubItem
                {
                    Id = string.Empty,
                    Remarks = string.Format(ResUI.NodeSearchGroupName, DateTime.Now),
                    Url = string.Empty,
                    MoreUrl = string.Empty,
                    Enabled = false,
                    Memo = ResUI.NodeSearchGroupMemo
                };
                if (await ConfigHandler.AddSubItem(_config, group) != 0)
                {
                    throw new InvalidOperationException(ResUI.NodeSearchGroupFailed);
                }
                _importGroup = group;
                AppEvents.SubscriptionsReloadRequested.Publish(RxVoid.Default);
            }

            var subId = _importGroup.Id;
            var ret = await ConfigHandler.AddBatchServers(_config, linksText, subId, false);

            if (ret > 0)
            {
                var dedupResult = await ConfigHandler.DedupServerList(_config, subId);
                var profiles = await AppManager.Instance.ProfileItems(subId);
                if (profiles == null || profiles.Count == 0)
                {
                    throw new InvalidOperationException(ResUI.NodeSearchNoTestNodes);
                }
                var finalCount = profiles.Count;
                var removedCount = dedupResult.Item1 - dedupResult.Item2;

                _config.SubIndexId = subId;
                if (await ConfigHandler.SaveConfig(_config) != 0)
                {
                    throw new InvalidOperationException(ResUI.NodeSearchSaveFailed);
                }
                imported = true;
                StatusText = string.Format(ResUI.NodeSearchImported, finalCount);
                AppendLog(string.Format(ResUI.NodeSearchImportedGroup, ret, _importGroup.Remarks));
                if (removedCount > 0)
                {
                    AppendLog(string.Format(ResUI.NodeSearchDeduplicated, dedupResult.Item1, finalCount));
                }
                NoticeManager.Instance.Enqueue(string.Format(ResUI.NodeSearchImported, finalCount));

                AppEvents.SubscriptionsReloadRequested.Publish(RxVoid.Default);
                AppEvents.ServerListReloadRequested.Publish(RxVoid.Default);
            }
            else
            {
                StatusText = ResUI.NodeSearchImportFailed;
                AppendLog(ResUI.NodeSearchImportInvalid);
                NoticeManager.Instance.Enqueue(ResUI.NodeSearchImportFailed);
            }
        }
        catch (Exception ex)
        {
            StatusText = ResUI.NodeSearchImportFailed;
            AppendLog(string.Format(ResUI.NodeSearchImportError, ex.Message));
            Logging.SaveLog(_tag, ex);
            NoticeManager.Instance.Enqueue(ResUI.NodeSearchImportFailed);
        }
        finally
        {
            _isImporting = false;
            CanStart = true;
            CanImport = !imported && _scrapedLinks.Count > 0;
        }
    }
}
