using System.Collections.Specialized;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Control_app_v1.Protocol;
using Control_app_v1.ViewModels;

namespace Control_app_v1.Views;

public partial class MainWindow : Window
{
    private const int AllBlackBoxLogsCount = 1024;
    private static readonly TimeSpan LogReadIdleTimeout = TimeSpan.FromSeconds(1);
    private MainViewModel? _currentViewModel;
    private LogProgressWindow? _logProgressWindow;

    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_currentViewModel is not null)
        {
            _currentViewModel.LogLines.CollectionChanged -= OnLogLinesChanged;
            _currentViewModel.DeviceMessages.CollectionChanged -= OnDeviceMessagesChanged;
            _currentViewModel.BlackBoxLogs.CollectionChanged -= OnBlackBoxLogsChanged;
            _currentViewModel.ErrorPopupRequested -= OnErrorPopupRequested;
        }

        if (DataContext is MainViewModel viewModel)
        {
            _currentViewModel = viewModel;
            viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
            viewModel.DeviceMessages.CollectionChanged += OnDeviceMessagesChanged;
            viewModel.BlackBoxLogs.CollectionChanged += OnBlackBoxLogsChanged;
            viewModel.ErrorPopupRequested += OnErrorPopupRequested;
            ScrollLogToBottom();
            ScrollDeviceMessagesToBottom();
            ScrollBlackBoxToBottom();
        }
        else
            _currentViewModel = null;
    }

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollLogToBottom();
    private void OnDeviceMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollDeviceMessagesToBottom();
    private void OnBlackBoxLogsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        ScrollBlackBoxToBottom();
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
            _logProgressWindow?.AddDownloaded(e.NewItems.Count);
    }

    private async void OnReadAllBlackBoxLogsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        if (!viewModel.BlackBoxConnected)
        {
            await viewModel.ReadAllBlackBoxLogsCommand.ExecuteAsync(null);
            return;
        }

        await RunLogReadWithProgressAsync(
            AllBlackBoxLogsCount,
            () => viewModel.ReadAllBlackBoxLogsCommand.ExecuteAsync(null));
    }

    private async void OnReadLastBlackBoxLogsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        if (!int.TryParse(viewModel.LastLogsCount, NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count <= 0 ||
            !viewModel.BlackBoxConnected)
        {
            await viewModel.ReadLastBlackBoxLogsCommand.ExecuteAsync(null);
            return;
        }

        await RunLogReadWithProgressAsync(
            count,
            () => viewModel.ReadLastBlackBoxLogsCommand.ExecuteAsync(null));
    }

    private async void OnFillBlackBoxWithDummyDataClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        await RunLogReadWithProgressAsync(
            MainViewModel.DummyLogCount,
            () => viewModel.FillBlackBoxWithDummyDataCommand.ExecuteAsync(null));
    }

    private async Task RunLogReadWithProgressAsync(int total, Func<Task> readLogsAsync)
    {
        var progressWindow = new LogProgressWindow(total);
        _logProgressWindow = progressWindow;
        var dialogTask = progressWindow.ShowDialog(this);

        try
        {
            await readLogsAsync();
            progressWindow.StartIdleTimer();
            while (progressWindow.DownloadedCount < total &&
                   DateTime.UtcNow - progressWindow.LastProgressAt < LogReadIdleTimeout &&
                   !dialogTask.IsCompleted)
            {
                await Task.Delay(100);
            }
        }
        finally
        {
            _logProgressWindow = null;
            progressWindow.Close();
        }

        await dialogTask;
    }

    private void ScrollLogToBottom() =>
        Dispatcher.UIThread.Post(() => LogScrollViewer.ScrollToEnd(), DispatcherPriority.Background);

    private void ScrollDeviceMessagesToBottom() =>
        Dispatcher.UIThread.Post(() => DeviceMessageScrollViewer.ScrollToEnd(), DispatcherPriority.Background);

    private void ScrollBlackBoxToBottom() =>
        Dispatcher.UIThread.Post(() => BlackBoxScrollViewer.ScrollToEnd(), DispatcherPriority.Background);

    private async void OnClearBlackBoxLogsClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel viewModel)
            return;

        var dialog = new Window
        {
            Title = "Clear black box logs",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(18),
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = "Are you sure you want to clear all logs? This operation cannot be reverted",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Spacing = 8,
                        Children =
                        {
                            new Button { Content = "Yes", MinWidth = 80 },
                            new Button { Content = "No", MinWidth = 80, IsDefault = true, IsCancel = true }
                        }
                    }
                }
            }
        };
        var buttons = (StackPanel)((StackPanel)dialog.Content!).Children[1]!;
        ((Button)buttons.Children[0]!).Click += (_, _) => dialog.Close(true);
        ((Button)buttons.Children[1]!).Click += (_, _) => dialog.Close(false);

        if (await dialog.ShowDialog<bool>(this))
            await viewModel.ClearBlackBoxLogsAsync();
    }

    private async void OnErrorPopupRequested(object? sender, string error)
    {
        var dialog = new Window
        {
            Title = "Device error",
            Width = 420,
            SizeToContent = SizeToContent.Height,
            MinHeight = 140,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(18),
                Spacing = 16,
                Children =
                {
                    new TextBlock { Text = error, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                    new Button { Content = "OK", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right, MinWidth = 80 }
                }
            }
        };
        if (dialog.Content is StackPanel panel && panel.Children[1] is Button button)
            button.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
    }

    private void OnMotorPressed(object? sender, EventArgs e)
    {
        if (sender is not MotorHoldButton button || DataContext is not MainViewModel viewModel)
            return;

        viewModel.StartMotorCommand.Execute(new MotorCommand(button.Axis, button.Direction));
    }

    private void OnMotorReleased(object? sender, EventArgs e)
    {
        if (sender is not MotorHoldButton button || DataContext is not MainViewModel viewModel)
            return;

        viewModel.ReleaseMotorCommand.Execute(new MotorCommand(button.Axis, button.Direction));
    }

    private async void OnWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
            await viewModel.DisposeAsync();
    }
}
