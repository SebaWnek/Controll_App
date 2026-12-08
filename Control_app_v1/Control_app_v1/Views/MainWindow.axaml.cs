using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Control_app_v1.Protocol;
using Control_app_v1.ViewModels;

namespace Control_app_v1.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.LogLines.CollectionChanged += OnLogLinesChanged;
            viewModel.DeviceMessages.CollectionChanged += OnDeviceMessagesChanged;
            viewModel.ErrorPopupRequested += OnErrorPopupRequested;
            ScrollLogToBottom();
            ScrollDeviceMessagesToBottom();
        }
    }

    private void OnLogLinesChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollLogToBottom();
    private void OnDeviceMessagesChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScrollDeviceMessagesToBottom();

    private void ScrollLogToBottom() =>
        Dispatcher.UIThread.Post(() => LogScrollViewer.ScrollToEnd(), DispatcherPriority.Background);

    private void ScrollDeviceMessagesToBottom() =>
        Dispatcher.UIThread.Post(() => DeviceMessageScrollViewer.ScrollToEnd(), DispatcherPriority.Background);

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
