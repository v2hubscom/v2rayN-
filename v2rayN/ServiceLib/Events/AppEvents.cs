namespace ServiceLib.Events;

public static class AppEvents
{
    public static readonly EventChannel<RxVoid> AddServerViaClipboardRequested = new();
    public static readonly EventChannel<bool> HasUpdateNotified = new();

    public static readonly EventChannel<ServerSpeedItem> DispatcherStatisticsRequested = new();

    public static readonly EventChannel<string> SendSnackMsgRequested = new();
    public static readonly EventChannel<string> SendMsgViewRequested = new();

    public static readonly EventChannel<RxVoid> AppExitRequested = new();
    public static readonly EventChannel<bool> ShutdownRequested = new();

    public static readonly EventChannel<ESysProxyType> SysProxyChangeRequested = new();

    /// <summary>
    /// Published when servers were imported outside the main window(e.g. the
    /// node search), the main window then reloads the server list
    /// </summary>
    public static readonly EventChannel<RxVoid> ServerListReloadRequested = new();

    /// <summary>
    /// Published when subscription groups were added/updated outside the
    /// subscription settings window(e.g. node search), so the
    /// main window and the subscription settings window can refresh the group list
    /// </summary>
    public static readonly EventChannel<RxVoid> SubscriptionsReloadRequested = new();
}
