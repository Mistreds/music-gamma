using Avalonia.Controls;
using Avalonia.Input;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Space)
            return;

        var focused = FocusManager?.GetFocusedElement();
        if (focused is TextBox or NumericUpDown or Button or ComboBox or Slider)
            return;

        if (DataContext is not MainWindowViewModel viewModel)
            return;

        e.Handled = true;
        viewModel.Player.TogglePlayPause();
    }
}
