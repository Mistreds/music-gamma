using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Gamma.Audio;
using Gamma.Data;
using Gamma.Desktop.Services;
using Gamma.Desktop.ViewModels;
using Gamma.Desktop.Views;

namespace Gamma.Desktop;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            _ = StartAsync(window, desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartAsync(MainWindow window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        try
        {
            var path = DatabaseLocator.Resolve();
            var session = await TheorySession.OpenAsync(GammaDatabase.FileConnectionString(path)).ConfigureAwait(true);
            var gateway = new TheoryGateway(session);
            var viewModel = new MainWindowViewModel(gateway, new GuitarPlaybackAdapter(new GuitarAudioEngine()));
            window.DataContext = viewModel;
            if (Current is not null)
                await viewModel.InitializeAsync(Current).ConfigureAwait(true);
            desktop.ShutdownRequested += (_, _) => _ = viewModel.DisposeAsync();
        }
        catch (Exception ex)
        {
            var viewModel = new MainWindowViewModel();
            window.DataContext = viewModel;
            viewModel.ReportStartupFailure(ex.Message);
        }
    }
}
