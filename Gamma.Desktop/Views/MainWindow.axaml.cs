using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gamma.Desktop.ViewModels;

namespace Gamma.Desktop.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel? model;
    private StudyWindow? studyWindow;

    public MainWindow()
    {
        InitializeComponent();
        SizeChanged += (_, e) => Classes.Set("compact", e.NewSize.Width <= 1040 || e.NewSize.Height < 700);
        DataContextChanged += (_, _) =>
        {
            if (model is not null)
            {
                model.CloseRequested -= Close;
                model.Player.PropertyChanged -= OnPlayerChanged;
                studyWindow?.Close();
            }
            model = DataContext as MainWindowViewModel;
            if (model is not null)
            {
                model.CloseRequested += Close;
                model.Player.PropertyChanged += OnPlayerChanged;
            }
        };
        Closed += (_, _) => DataContext = null;
        Closing += (_, args) =>
        {
            if (model?.CanClose() == false)
                args.Cancel = true;
        };
        LeavePrompt.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && LeavePrompt.IsVisible)
                Dispatcher.UIThread.Post(() => StayButton.Focus());
        };
    }

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PlayerBarViewModel.IsPlaying) || model is null) return;
        var player = model.Player;
        if (!player.IsPlaying || !player.Study)
        {
            studyWindow?.Close();
            return;
        }

        studyWindow = new StudyWindow { DataContext = model };
        studyWindow.Closed += (_, _) =>
        {
            studyWindow = null;
            if (player.IsPlaying && player.Study) player.Pause();
        };
        studyWindow.Show(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || model is null)
            return;
        if (model.ConfirmLeave && e.Key == Key.Escape)
        {
            model.StayCommand.Execute().Subscribe();
            e.Handled = true;
            return;
        }
        if (model.IsChords && model.Chords.InTheory)
        {
            if (e.Key == Key.Escape)
            {
                model.Chords.CloseTheory();
                e.Handled = true;
            }
            return;
        }
        if (model.IsChords && model.Chords.Inspecting && !model.ConfirmLeave && e.Key == Key.Escape)
        {
            model.Chords.CloseInspection();
            e.Handled = true;
            return;
        }
        if (model.IsChords && !model.ConfirmLeave && e.KeyModifiers == KeyModifiers.None &&
            e.Key is Key.Right or Key.Space)
        {
            if (FocusManager?.GetFocusedElement() is Control focused && focused.GetSelfAndVisualAncestors()
                .Any(c => c is TextBox or NumericUpDown or ComboBox or Slider or CheckBox)) return;
            if (e.Key == Key.Space && model.Chords.Timed) model.Chords.ToggleTimer();
            else model.Chords.Advance();
            e.Handled = true;
            return;
        }
        if (model.IsRhythm && model.Rhythm.InProgram && e.Key == Key.Escape)
        {
            model.Navigate("profile");
            e.Handled = true;
            return;
        }
        if (model.Workout is { } workout)
        {
            if (e.Key == Key.Escape)
            {
                model.Navigate("profile");
                e.Handled = true;
                return;
            }
            if (workout.Busy || workout.ResultVisible) return;
        }
        if (e.Key != Key.Space || e.KeyModifiers != KeyModifiers.None || (!model.HasPlayer && !model.IsRhythm) ||
            model.Progress.Visible || (model.HasPlayer && model.Exercise?.Tab.Selecting == true) ||
            model.IsLoading || model.ConfirmLeave)
            return;

        if (FocusManager?.GetFocusedElement() is Control control &&
            control.GetSelfAndVisualAncestors().Any(c => c is TextBox or NumericUpDown or Button or ComboBox or Slider or CheckBox))
            return;

        e.Handled = true;
        if (model.IsRhythm) _ = model.Rhythm.ToggleAsync();
        else model.Player.TogglePlayPause();
    }
}
