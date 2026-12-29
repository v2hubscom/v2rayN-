using v2rayN.Base;

namespace v2rayN.Views;

public partial class NodeSearchWindow
{
    public NodeSearchWindow()
    {
        InitializeComponent();
        Closed += (_, _) => ViewModel?.NotifyClosed();

        this.WhenActivated(disposables =>
        {
            ViewModel.AuthorizeSearchInteraction.RegisterHandler(async interaction =>
            {
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
                {
                    throw new PlatformNotSupportedException(ResUI.NodeSearchStoreUnsupported);
                }
                var allowed = await StoreIntegration.WindowsStoreNodeSearchAccess.RequestAsync(
                    new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle(),
                    message => Task.FromResult(UI.ShowYesNo(message) == MessageBoxResult.Yes));
                interaction.SetOutput(allowed);
            }).DisposeWith(disposables);

            this.BindCommand(ViewModel, vm => vm.StartCmd, v => v.btnStart).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.StopCmd, v => v.btnStop).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.ImportCmd, v => v.btnImport).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.CloseCmd, v => v.btnClose).DisposeWith(disposables);

            ViewModel.ShowYesNoInteraction.RegisterHandler(interaction =>
            {
                var message = interaction.Input;
                var result = UI.ShowYesNo(message) != MessageBoxResult.No;
                interaction.SetOutput(result);
            }).DisposeWith(disposables);

            this.OneWayBind(ViewModel, vm => vm.LogText, v => v.txtLog.Text).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusText, v => v.txtStatus.Text).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.FoundCount, v => v.txtFoundCount.Text, count => count.ToString()).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.CanStart, v => v.btnStart.IsEnabled).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.IsRunning, v => v.btnStop.IsEnabled).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.CanImport, v => v.btnImport.IsEnabled).DisposeWith(disposables);
        });

        // 自动滚动到底部
        txtLog.TextChanged += (s, e) =>
        {
            txtLog.ScrollToEnd();
        };
    }
}
