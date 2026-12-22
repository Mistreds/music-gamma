using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

public partial class TabStaffView : UserControl
{
    private TabStaffViewModel? tab;

    public TabStaffView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (tab is not null)
                tab.PropertyChanged -= OnTabChanged;
            tab = DataContext as TabStaffViewModel;
            if (tab is not null)
                tab.PropertyChanged += OnTabChanged;
            StaffScroll.Offset = default;
            Dispatcher.UIThread.Post(Follow);
        };
        StaffScroll.SizeChanged += (_, _) => Dispatcher.UIThread.Post(Follow);
    }

    private void OnTabChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TabStaffViewModel.CurrentIndex))
            Follow();
    }

    private void Follow()
    {
        if (tab?.Selecting == true) return;
        if (tab is null || !tab.HasSteps || (tab.CurrentIndex < 0 && !tab.Fragment))
        {
            StaffScroll.Offset = default;
            return;
        }

        var width = StaffScroll.Viewport.Width;
        var step = StaffScroll.Extent.Width / tab.Notes.Count;
        var left = (tab.CurrentIndex < 0 ? tab.Start : tab.CurrentIndex) * step;
        var offset = StaffScroll.Offset.X;
        if (left < offset || left + step > offset + width)
            StaffScroll.Offset = new Vector(Math.Max(0, left - width / 4), 0);
    }
}
