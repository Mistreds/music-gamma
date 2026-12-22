using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Gamma.Audio.Input;
using Gamma.Data;
using Gamma.Desktop.Services;
using Gamma.Desktop.ViewModels;
using Gamma.Desktop.Views;
using ReactiveUI.Avalonia;

// No desktop lifetime or DatabaseLocator. All edits, settings and history are in memory.
AppBuilder.Configure<Gamma.Desktop.App>()
    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .UseSkia().WithInterFont().UseReactiveUI(_ => { }).SetupWithoutStarting();
var gateway = new TheoryGateway(TheorySession.OpenMemoryAsync().GetAwaiter().GetResult());
var output = new TestOutput();
TestInput? input = null;
var vm = new MainWindowViewModel(gateway, output, () => input = new TestInput());
var window = new MainWindow { DataContext = vm, Width = 1280, Height = 800 };
window.Show();

void Until(Func<bool> ready, string condition)
{
    var timeout = Environment.TickCount64 + 10000;
    do
    {
        Dispatcher.UIThread.RunJobs();
        if (ready()) return;
        using var tick = new CancellationTokenSource(15);
        Dispatcher.UIThread.MainLoop(tick.Token);
    } while (Environment.TickCount64 < timeout);
    throw new TimeoutException($"{condition} · {vm.BannerText} · {vm.Player.Feedback}");
}

void Wait(Task task)
{
    Until(() => task.IsCompleted, "Завершение команды");
    task.GetAwaiter().GetResult();
    Dispatcher.UIThread.RunJobs();
}

void Check(bool ok, string name)
{
    if (!ok) throw new InvalidOperationException($"{name} · {vm.BannerText} · {vm.Player.Feedback}");
    Console.WriteLine(name);
}

void Render(string name, Window? target = null)
{
    Dispatcher.UIThread.RunJobs();
    using var frame = (target ?? window).CaptureRenderedFrame() ?? throw new InvalidOperationException(name);
    if (args is ["--screenshots"])
    {
        using var file = File.Create(Path.Combine(AppContext.BaseDirectory, name + ".png"));
        frame.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }
}

void Start()
{
    vm.Player.TogglePlayPause();
    Until(() => vm.Player.IsPlaying, "Старт");
}

try
{
    Wait(vm.InitializeAsync(Application.Current!));
    Check(vm.Workspace?.Tab.Notes.Count == 23 && vm.Workspace.Fretboard.Rows.All(r => r.Cells.Count == 25),
        "Ля-минорная пентатоника · 23 шага, гриф 0–24");
    Start();
    output.Tick(0, GuitarCapture.Now);
    Check(vm.Workspace!.Current is { Midi: 45, StringIndex: 5, Fret: 5 }, "A2 · шестая струна");
    output.Tick(5, GuitarCapture.Now);
    Check(vm.Workspace.Current is { Midi: 57, StringIndex: 3, Fret: 7 } &&
        vm.Workspace.Fretboard.Rows[3].Cells[7].IsActive && vm.Workspace.Tab.Columns[5].IsCurrent, "A3 · шаг 6");
    Render("studio");
    vm.Navigate("library");
    vm.Navigate("practice");
    Check(!vm.Player.IsPlaying && vm.Workspace.Current?.Midi == 57, "Пауза при переходе в библиотеку");
    vm.RootId = "G";
    Until(() => vm.Workspace.Tonic == "G", "Смена тоники");
    Check(vm.Workspace.Current == null && !vm.Workspace.Fretboard.Rows.SelectMany(r => r.Cells).Any(c => c.IsActive),
        "Сброс старой подсветки");
    vm.Simplified = true;
    Check(vm.Workspace.Fretboard.Rows[5].Cells[6].Label == "A#" &&
        vm.Workspace.Tab.Notes.Any(n => n is { StringIndex: 5, Fret: 6, Midi: 46, Name: "Bb", Degree: "b3" }),
        "Упрощённое имя на грифе и точное имя в табулатуре");
    vm.Simplified = false;
    vm.RootId = "A";
    Until(() => vm.Workspace.Tonic == "A", "Ля");
    vm.PositionIndex = 2;
    Until(() => vm.Workspace.Request.PositionId == "2", "Позиция 2");
    vm.DirectionIndex = 1;
    Until(() => vm.Workspace.Tab.Notes.Count == 12, "Вверх");
    vm.Workspace.Tab.RangeIndex = 1;
    Check(vm.Workspace.Tab.ActiveNotes.Count == 6, "Между тониками");
    vm.Workspace.Tab.RangeIndex = 0;
    vm.Workspace.Tab.ToggleFragment();
    vm.Workspace.Tab.Columns[10].Play.Execute().Subscribe();
    vm.Workspace.Tab.Columns[6].Play.Execute().Subscribe();
    Check(vm.Workspace.Tab is { Start: 6, ActiveNotes.Count: 5 }, "Фрагмент 7–11 в обратном порядке");

    vm.Navigate("library");
    vm.Catalog.Scales.First(s => s.Id == "ionian").SelectCommand.Execute().Subscribe();
    vm.TrainCommand.Execute().Subscribe();
    Until(() => vm.IsPractice && vm.Workspace.Request.PositionId == "caged-e", "CAGED");
    vm.SystemIndex = 1;
    Until(() => vm.Workspace.Tab.Notes.Count == 18, "3NPS");
    vm.Upper = true;
    Until(() => vm.Workspace.Request.PositionId.EndsWith("@12"), "Перенос на октаву");
    vm.DirectionIndex = 2;
    Until(() => vm.Workspace.Tab.Notes[0].StringIndex == 0, "Вниз");
    Check(vm.Upper, "Смена направления на верхней позиции");
    vm.DirectionIndex = 1;
    Until(() => vm.Workspace.Tab.Notes[0].StringIndex == 5, "Вверх");
    vm.LabelCommand.Execute("fingers").Subscribe();
    window.Width = 960;
    window.Height = 640;
    Render("compact");
    Check(window.Classes.Contains("compact") && vm.Workspace.Tab.Notes[0].Finger == 1, "Компактный вид и пальцы");

    Start();
    output.Tick(0, GuitarCapture.Now);
    vm.Navigate("editor");
    var step = vm.Editor!.Tab.Steps[0];
    string original = step.FretText;
    foreach (var fret in new[] { 0, 24, 25 })
    {
        step.FretText = fret.ToString();
        Check((vm.Editor.Tab.Error == "") == (fret <= 24), $"Проверка лада {fret}");
    }
    step.FretText = original;
    step.FingerIndex = 3;
    vm.Navigate("practice");
    Check(vm.ConfirmLeave, "Защита черновика");
    vm.SaveCommand.Execute().Subscribe();
    Until(() => vm.IsPractice && vm.Workspace.Tab.Notes[0].Finger == 3, "Сохранение пальца");
    Check(!vm.Player.IsPlaying && vm.Player.CurrentIndex == 0 && vm.Workspace.Current?.Finger == 3,
        "Курсор на паузе с обновлённым пальцем");
    vm.Navigate("theory");
    vm.Navigate("settings");
    vm.Themes.Last().SelectCommand.Execute().Subscribe();
    vm.Navigate("practice");
    Render("paper");
    Start();
    output.Tick(0, GuitarCapture.Now);
    output.Finish();
    vm.ProgressCommand.Execute().Subscribe();
    Until(() => vm.Progress.Visible && vm.Progress.Rows.Count > 0, "История");
    vm.Progress.Rows[0].OpenCommand.Execute().Subscribe();
    Until(() => !vm.Progress.Visible, "Возврат к упражнению");

    vm.Player.Loop = false;
    vm.Player.ModeIndex = 1;
    vm.Workspace.Tab.SelectFragment(0, 3);
    Start();
    var notes = vm.Workspace.Tab.ActiveNotes;
    var study = window.OwnedWindows.OfType<StudyWindow>().Single();
    Render("study", study);
    var pitch = study.FindControl<TextBlock>("Pitch")!;
    input!.Hit(notes[0].Midi - 1, GuitarCapture.Now);
    Check(vm.Player.CurrentIndex == 0 && pitch.Text == notes[0].Pitch, "Разбор ждёт правильную ноту");
    input.Hit(notes[0].Midi, GuitarCapture.Now);
    Check(study.IsVisible && pitch.Text == notes[1].Pitch && vm.Workspace.Current == notes[1],
        "Окно и гриф сразу показывают следующую ноту");
    study.Close();
    Check(!vm.Player.IsPlaying && input.Released, "Закрытие окна ставит разбор на паузу");
    Start();
    study = window.OwnedWindows.OfType<StudyWindow>().Single();
    Check(study.FindControl<TextBlock>("Pitch")!.Text == notes[1].Pitch, "Продолжение с той же ноты");
    foreach (var n in notes.Skip(1)) input.Hit(n.Midi, GuitarCapture.Now);
    Check(!vm.Player.IsPlaying && input.Released && !study.IsVisible, "Остановка входа и закрытие окна в конце разбора");
    vm.Player.ModeIndex = 2;
    vm.Player.Bpm = 120;
    Start();
    Check(output.Options is { MuteExample: true, CountInBeats: 4 }, "Отсчёт без образца");
    double begin = GuitarCapture.Now - 1.6;
    for (int i = 0; i < 4; i++)
    {
        output.Tick(i, begin + i * .25);
        input.Hit(notes[i].Midi + (i == 1 ? 1 : 0), begin + i * .25);
    }
    output.Finish();
    Until(() => !vm.Player.IsPlaying, "Завершение проверки");
    Check(vm.Player.Feedback.Contains("3/4") && vm.Player.Feedback.Contains("4/4"), vm.Player.Feedback);
    Render("timed");
    vm.ProgressCommand.Execute().Subscribe();
    Until(() => vm.Progress.Visible && vm.Progress.HasWeak, "Рекомендации");
    Render("chart");
    vm.Progress.RepeatCommand.Execute().Subscribe();
    Check(vm.CanReturn && vm.Player.Bpm == 110 && vm.Workspace.Tab.CurrentIndex == 1, "Повтор трудного перехода");
    vm.ReturnCommand.Execute().Subscribe();
    Check(!vm.CanReturn && vm.Player.Bpm == 120 && vm.Workspace.Tab.ActiveNotes.Count == 4, "Исходный фрагмент");

    Start();
    var old = input;
    old.Disconnect();
    Check(vm.Player.NeedsInput && !vm.Player.IsPlaying && old.Released, "Обрыв входа");
    vm.Player.ModeIndex = 1;
    Start();
    old.Hit(notes[0].Midi, GuitarCapture.Now);
    Check(vm.Player.CurrentIndex == 0, "Отброшено событие старого входа");
    input.Disconnect();
    vm.Player.IndependentCommand.Execute().Subscribe();
    Start();
    Check(!vm.Player.Checking && input.Released, "Продолжение без микрофона");
}
finally
{
    window.Close();
    Wait(vm.DisposeAsync().AsTask());
}
