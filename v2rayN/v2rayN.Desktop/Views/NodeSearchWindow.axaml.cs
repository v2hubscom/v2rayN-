using v2rayN.Desktop.Base;
using v2rayN.Desktop.Common;

namespace v2rayN.Desktop.Views;

public partial class NodeSearchWindow : WindowBase<NodeSearchViewModel>
{
    public NodeSearchWindow()
    {
        InitializeComponent();
        Closed += (_, _) => ViewModel?.NotifyClosed();

        btnClose.Click += (_, _) => Close();

        this.WhenActivated(disposables =>
        {
            ViewModel.AuthorizeSearchInteraction.RegisterHandler(async interaction =>
            {
#if WINDOWS
                var allowed = await StoreIntegration.WindowsStoreNodeSearchAccess.RequestAsync(
                    TryGetPlatformHandle()?.Handle ?? 0,
                    async message => await UI.ShowYesNo(message) == ButtonResult.Yes);
                interaction.SetOutput(allowed);
#else
                NoticeManager.Instance.Enqueue(ResUI.NodeSearchStoreUnsupported);
                await Task.CompletedTask;
                interaction.SetOutput(false);
#endif
            }).DisposeWith(disposables);

            this.BindCommand(ViewModel, vm => vm.StartCmd, v => v.btnStart).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.StopCmd, v => v.btnStop).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.ImportCmd, v => v.btnImport).DisposeWith(disposables);
            this.BindCommand(ViewModel, vm => vm.CloseCmd, v => v.btnClose).DisposeWith(disposables);

            ViewModel.ShowYesNoInteraction.RegisterHandler(async interaction =>
            {
                var message = interaction.Input;
                var result = await UI.ShowYesNo(message);
                interaction.SetOutput(result == ButtonResult.Yes);
            }).DisposeWith(disposables);

            this.OneWayBind(ViewModel, vm => vm.LogText, v => v.txtLog.Text).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.StatusText, v => v.txtStatus.Text).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.FoundCount, v => v.txtFoundCount.Text, count => count.ToString()).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.CanStart, v => v.btnStart.IsEnabled).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.IsRunning, v => v.btnStop.IsEnabled).DisposeWith(disposables);
            this.OneWayBind(ViewModel, vm => vm.CanImport, v => v.btnImport.IsEnabled).DisposeWith(disposables);
        });

        // 自动滚动到底部
        txtLog.GetObservable(TextBox.TextProperty).Subscribe(_ =>
        {
            txtLog.CaretIndex = txtLog.Text?.Length ?? 0;
        });
    }
}
