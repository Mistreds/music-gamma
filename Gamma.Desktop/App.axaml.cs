using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Gamma.Audio;
using Gamma.Core.Themes;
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
        ThemeManager.Apply(this, ThemeCatalog.DefaultId);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var window = new MainWindow();
            desktop.MainWindow = window;
            _ = StartAsync(window);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static async Task StartAsync(MainWindow window)
    {
        try
        {
            var path = DatabaseLocator.Resolve();
            var session = await TheorySession.OpenAsync(GammaDatabase.FileConnectionString(path)).ConfigureAwait(true);
            var gateway = new TheoryGateway(session);
            var viewModel = new MainWindowViewModel(gateway, new GuitarPlaybackAdapter(new GuitarAudioEngine()));
            window.Closed += async (_, _) => await viewModel.DisposeAsync();
            window.DataContext = viewModel;
            if (Current is not null)
                await viewModel.InitializeAsync(Current).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            var viewModel = new MainWindowViewModel();
            window.DataContext = viewModel;
            viewModel.ReportStartupFailure(ex.Message);
        }
    }
}
