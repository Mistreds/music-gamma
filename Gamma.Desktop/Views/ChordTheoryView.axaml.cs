using System.ComponentModel;
using Avalonia.Controls;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

public partial class ChordTheoryView : UserControl
{
    private ChordTheoryViewModel? theory;

    public ChordTheoryView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (theory != null) theory.PropertyChanged -= OnPageChanged;
            theory = (DataContext as ChordTrainerViewModel)?.Theory;
            if (theory != null) theory.PropertyChanged += OnPageChanged;
        };
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(ChordTheoryViewModel.Variants)) Page.ScrollToHome();
    }
}
