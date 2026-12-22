using Avalonia.Controls;
using Avalonia.Input;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

public partial class StudyWindow : Window
{
    public StudyWindow() => InitializeComponent();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Key is Key.Space or Key.Escape && DataContext is MainWindowViewModel model)
        {
            e.Handled = true;
            model.Player.Pause();
        }
    }
}
