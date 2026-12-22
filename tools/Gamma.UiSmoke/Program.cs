using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gamma.Audio.Input;
using Gamma.Core.Audio;
using Gamma.Core.Training;
using Gamma.Data;
using Gamma.Desktop.Services;
using Gamma.Desktop.ViewModels;
using Gamma.Desktop.Views;
using ReactiveUI.Avalonia;

// Explicit opt-in hardware probe. Count incoming blocks only, never save samples.
if (args is ["--asio-input", var driver, var number])
{
    var channels = GuitarCapture.AsioChannels(driver);
    int channel = int.Parse(number) - 1;
    Console.WriteLine(string.Join(", ", channels));
    using var audio = new Gamma.Audio.GuitarAudioEngine();
    audio.SetClickVolume(0);
    audio.SetMusicVolume(0);
    for (int pass = 0; pass < 2; pass++)
    {
        using var capture = new GuitarCapture(asio: true);
        int updates = 0;
        string? failure = null;
        if (pass == 1) capture.Strike += _ => { };
        capture.Level += _ => Interlocked.Increment(ref updates);
        capture.Fault += message => Volatile.Write(ref failure, message);
        Task.Run(() => capture.Start(driver, channel)).GetAwaiter().GetResult();
        audio.StartAsync().AsTask().GetAwaiter().GetResult();
        if (!audio.OutputAvailable) throw new InvalidOperationException("Аудиовыход недоступен");
        var plan = new Gamma.Core.Training.RhythmPlan(2, 120, Gamma.Core.Training.RhythmPattern.Gallop,
            Gamma.Core.Training.PickStyle.Pattern, Gamma.Core.Training.RhythmSound.LowE);
        audio.BeginRhythm(plan, false, true, null);
        Thread.Sleep(1500);
        if (audio.RhythmClock.Elapsed < .25) throw new InvalidOperationException("Не движется звуковая дорожка");
        audio.PauseAsync().AsTask().GetAwaiter().GetResult();
        Console.WriteLine($"{capture.Info} · обновлений уровня {updates}");
        if (Volatile.Read(ref failure) != null || updates < 10)
            throw new InvalidOperationException(failure ?? "Нет данных ASIO");
    }
    return;
}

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

void CheckChordTheory()
{
    var trainer = vm.Chords;
    var guide = trainer.Theory;
    var card = trainer.Current;
    var next = trainer.Upcoming;
    vm.Navigate("theory");
    vm.ChordGuideCommand.Execute().Subscribe();
    Check(vm.IsChords && trainer.InTheory && guide.Topics.Count == 8 && guide.Chord.Symbol == "C" && guide.ShowScale,
        "Уроки аккордов доступны из общей теории");
    Render("chords-triad");
    foreach (var topic in guide.Topics)
    {
        topic.SelectCommand.Execute().Subscribe();
        foreach (var variant in guide.Variants)
        {
            variant.SelectCommand.Execute().Subscribe();
            if (guide.Chord.Symbol != variant.Id || guide.Notes.Count != guide.Chord.Formula.Count)
                throw new InvalidOperationException(variant.Id);
        }
    }
    guide.Topics.Single(t => t.Id == "chord-seventh").SelectCommand.Execute().Subscribe();
    Check(guide.Focus is { Name: "B", Semitones: 11 } && guide.Chord.Symbol == "Cmaj7", "Большая септима от C");
    guide.Variants.Single(v => v.Id == "C7").SelectCommand.Execute().Subscribe();
    Render("chords-seventh");
    var diagram = window.GetVisualDescendants().OfType<ChordTheoryView>().Single()
        .GetVisualDescendants().OfType<ChordDiagram>().Single();
    Check(diagram.Tone is { Name: "Bb", Semitones: 10 } && diagram.Chord == guide.Chord && guide.Voicing.Contains("G (5)"),
        "C7 показывает малую септиму и объясняет пропуск квинты");
    output.Plucked.Clear();
    Wait(guide.PlayFormulaAsync());
    Check(output.Plucked.SequenceEqual([48, 52, 55, 58]) && guide.Focus.Name == "Bb", "Полная формула C7 по нотам");
    output.Plucked.Clear();
    Wait(guide.PlayGripAsync());
    Check(output.Plucked.SequenceEqual([48, 52, 58, 60, 64]), "Аппликатура C7 без G");
    guide.Notes.Single(n => n.Label == "G").SelectCommand.Execute().Subscribe();
    Check(diagram.Tone?.Name == "G" && output.Plucked.Last() == 55, "Прослушивание отдельной ступени");
    window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
    window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    Check(!trainer.InTheory && trainer.Current == card && trainer.Upcoming == next, "Возврат из теории сохраняет очередь");
}

void CheckChords()
{
    vm.Navigate("chords");
    var trainer = vm.Chords;
    var selection = trainer.Selection;
    void Select(string label) => selection.Options.Single(o => o.Label == label).ToggleCommand.Execute().Subscribe();
    void ClickChord(string symbol, bool checkbox = false)
    {
        Dispatcher.UIThread.RunJobs();
        var option = selection.Options.Single(o => o.Label == symbol);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b =>
            b.DataContext == option && b.Command == (checkbox ? option.ToggleCommand : option.RowCommand));
        var point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        window.MouseMove(point);
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
    Check(vm.IsChords && !trainer.Timed && selection.Active.Count == 8, "Базовые аккорды без таймера");
    Render("chords-compact");
    window.Width = 1280;
    window.Height = 800;
    Select("Пауэр-аккорды");
    Check(selection.Active.Count == 20, "Несколько категорий в одном наборе");
    Select("Септаккорды");
    selection.Level = 3;
    Check(selection.Active.Count > 0 && selection.Active.All(c => (int)c.Level == 3), "Сложность фильтрует набор");
    selection.Level = 0;
    Check(selection.Active.Count == 68, "Снятие фильтра восстанавливает набор");
    selection.ClearCommand.Execute().Subscribe();
    trainer.Advance();
    Check(!trainer.HasChord && trainer.Current == null, "Пустой набор");
    Render("chords-empty");
    selection.TabCommand.Execute("individual").Subscribe();
    selection.GroupIndex = selection.Groups.ToList().IndexOf("Пауэр-аккорды");
    Check(selection.Options.Count == 12 && selection.Options.All(o => o.Label.EndsWith('5')), "Выбор внутри категории");
    selection.GroupIndex = 0;
    selection.Search = "Am";
    var diagram = window.GetVisualDescendants().OfType<ChordTrainerView>().Single()
        .GetVisualDescendants().OfType<ChordDiagram>().Single();
    int savedChanges = 0;
    trainer.SettingsChanged += _ => savedChanges++;
    ClickChord("Am");
    Check(trainer.Inspecting && diagram.Chord?.Symbol == "Am" && trainer.HasChord && !trainer.HasNext
        && selection.Active.Count == 0 && !selection.Symbols.Any() && !selection.Options.First().Selected,
        "Название открывает Am при пустом наборе без установки галочки");
    Render("chords-preview-empty");
    output.Plucked.Clear();
    Wait(trainer.PreviewAsync());
    Check(output.Plucked.SequenceEqual([45, 52, 57, 60, 64]), "Образец Am пропускает шестую струну");
    trainer.OpenTheory(true);
    Check(trainer.Theory.Chord?.Symbol == "Am", "Разбор использует аккорд из просмотра");
    trainer.CloseTheory();
    trainer.CloseInspectionCommand.Execute().Subscribe();
    Check(!trainer.Inspecting && !trainer.HasChord && savedChanges == 0, "Просмотр не сохраняет изменения набора");
    ClickChord("Am", checkbox: true);
    Check(trainer.Current?.Symbol == "Am" && !trainer.HasNext && !trainer.Inspecting && selection.Active.Count == 1,
        "Галочка добавляет Am в пустой набор");
    selection.Search = "F";
    ClickChord("F", checkbox: true);
    Check(trainer.Current?.Symbol == "F" && diagram.Chord == trainer.Current && trainer.Upcoming == "Am"
        && selection.Active.Count == 2, "Галочка сразу показывает аппликатуру F и сохраняет Am");
    Render("chords-search");
    selection.Search = "";
    selection.SelectedOnly = true;
    Check(selection.Options.Count == 2, "Просмотр выбранных аккордов");
    trainer.ModeCommand.Execute("timed").Subscribe();
    var before = (trainer.Current, trainer.Counter, trainer.Upcoming, savedChanges);
    trainer.ToggleTimer();
    ClickChord("Am");
    Check(!trainer.Running && trainer.Inspecting && diagram.Chord?.Symbol == "Am" && selection.Active.Count == 2,
        "Клик по выбранному Am открывает карточку и останавливает таймер без снятия галочки");
    double pausedTime = trainer.Remaining;
    window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    Check(!trainer.Inspecting && (trainer.Current, trainer.Counter, trainer.Upcoming, savedChanges) == before
        && trainer.Remaining == pausedTime, "Esc возвращает прежнюю очередь и оставшееся время");
    ClickChord("F", checkbox: true);
    Check(trainer.Current?.Symbol == "Am" && selection.Active.Count == 1, "Галочка убирает F без смены Am");
    selection.SelectedOnly = false;
    selection.GroupIndex = selection.Groups.ToList().IndexOf("Мажор и минор с баррэ");
    ClickChord("F");
    Check(trainer.Current?.Symbol == "F" && diagram.Chord == trainer.Current && trainer.Inspecting
        && selection.Active.Single().Symbol == "Am" && !selection.Options.Single(o => o.Label == "F").Selected,
        "Клик по названию F показывает схему без добавления в набор");
    Render("chords-preview");
    trainer.ToggleTimer();
    Check(trainer.Running && diagram.Chord?.Symbol == "Am" && !trainer.Inspecting,
        "Таймер возобновляет тренировку только с аккордами из набора");
    ClickChord("F");
    ClickChord("F", checkbox: true);
    Check(!trainer.Inspecting && trainer.Current?.Symbol == "F" && selection.Active.Count == 2 && trainer.Upcoming == "Am",
        "Галочка в режиме просмотра добавляет показанный аккорд");
    Render("chords-picked");
    trainer.ModeCommand.Execute("slow").Subscribe();
    selection.GroupIndex = 0;
    selection.TabCommand.Execute("groups").Subscribe();
    Render("chords");
    CheckChordTheory();
    window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
    window.KeyReleaseQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
    Check(trainer.Current?.Symbol == "Am", "Стрелка вправо меняет аккорд");
    trainer.Advance();
    Wait(trainer.ToggleCheckAsync());
    Check(trainer.Checking && trainer.Target?.Midi == 41 && vm.Input.IsOpen, "Проверка F начинается с шестой струны");
    input!.Hit(42, GuitarCapture.Now);
    Check(trainer.Target?.Midi == 41 && trainer.Feedback.Contains("Слышу"), "Ошибка не меняет струну");
    input.Hit(41, GuitarCapture.Now);
    Check(trainer.Target?.StringIndex == 4 && diagram.Target == trainer.Target && diagram.Chord == trainer.Current,
        "Подсветка следующей струны");
    Render("chords-check");
    foreach (var midi in new[] { 48, 53, 57, 60, 65 }) input.Hit(midi, GuitarCapture.Now);
    Check(trainer.Current?.Symbol == "Am" && trainer.Target?.Midi == 45, "Аккорд проверен, переход к следующему");
    input.Disconnect();
    Check(!trainer.Checking && input.Released && trainer.Feedback.Contains("Прерван") && !vm.Player.NeedsInput,
        "Обрыв входа аккордов не меняет состояние тренажёра гамм");
    Wait(trainer.ToggleStrumAsync());
    Check(trainer.Strumming && trainer.Target == null && vm.Input.IsOpen, "Аккорд одним ударом");
    input.PlayChord(new(GuitarCapture.Now, [45, 52, 57, 59, 64], []));
    Check(trainer.Current?.Symbol == "Am" && trainer.Feedback.Contains("B3") && trainer.Feedback.Contains("C4")
        && diagram.Result?.Strings[4].Status == StringStatus.WrongFret, "Неверная вторая струна подсвечена на схеме");
    Render("chords-strum");
    window.Width = 960;
    window.Height = 640;
    input.PlayChord(new(GuitarCapture.Now, [40, 45, 57, 59], [64]));
    Render("chords-strum-compact");
    input.PlayChord(new(GuitarCapture.Now, [], [], StrumQuality.Clipped));
    Check(diagram.Result == null && trainer.Feedback.Contains("Перегрузка"), "Перегрузка сбрасывает разбор");
    var started = GuitarCapture.Now;
    input.PlayChord(new(started, [45, 52, 57, 60, 64], []));
    Check(trainer.Result?.Correct == true && trainer.Current?.Symbol == "Am", "Результат виден до перехода");
    Render("chords-strum-ok");
    Until(() => trainer.Current?.Symbol == "F", "Удачный удар автоматически меняет аккорд");
    input.PlayChord(new(started, [45, 52, 57, 60, 64], []));
    Check(trainer.Result == null && diagram.Result == null, "Предыдущий удар не относится к новой карточке");
    input.PlayChord(new(GuitarCapture.Now, [41, 48, 53, 57, 60, 65], []));
    trainer.Advance();
    var previous = input;
    Wait(trainer.ToggleCheckAsync());
    previous.PlayChord(new(GuitarCapture.Now, [45, 52, 57, 60, 64], []));
    Check(previous.Released && trainer.ByString && trainer.Result == null && trainer.Target?.Midi == 45,
        "Переход к уточнению по струнам освобождает вход и игнорирует запоздалый результат");
    vm.Navigate("library");
    Check(input.Released && !trainer.Checking, "При выходе проверка прекращается");
    vm.Navigate("chords");
    trainer.ModeCommand.Execute("timed").Subscribe();
    trainer.Seconds = 1;
    trainer.ToggleTimer();
    Until(() => trainer.Current?.Symbol == "F", "Автоматическая смена аккорда");
    Check(trainer.Running && !vm.Input.IsOpen, "На скорость без микрофона");
    window.Width = 960;
    window.Height = 640;
    Until(() => trainer.Remaining < .85, "Отсчёт");
    Render("chords-timer");
    Wait(trainer.ToggleStrumAsync());
    input.PlayChord(new(GuitarCapture.Now, [41, 48, 53, 57, 60, 65], []));
    Check(trainer.Running && trainer.Strumming && trainer.Result?.Correct == true, "Проверка с таймером");
    Render("chords-strum-timer");
    vm.Navigate("settings");
    double paused = trainer.Remaining;
    Check(!trainer.Running && paused is > 0 and < .9 && input.Released && trainer.Result == null,
        "Выход ставит таймер на паузу и освобождает вход");
    vm.Navigate("chords");
    trainer.ToggleTimer();
    Check(trainer.Running && trainer.Remaining <= paused, "Продолжение отсчёта");
    trainer.OpenTheory(true);
    Check(!trainer.Running && trainer.Theory.Chord == trainer.Current, "Разбор текущего аккорда приостанавливает отсчёт");
    trainer.CloseTheory();
    var saved = gateway.ReadAsync((s, ct) => s.Repository.GetUserSettingsAsync(ct), CancellationToken.None);
    Wait(saved);
    using var restored = new ChordTrainerViewModel(output, vm.Input);
    restored.Restore(saved.Result.Chords);
    Check(restored.Timed && restored.Seconds == 1 && restored.Selection.Active.Count == 2 && !restored.Running,
        "Восстановление личного набора и режима без автозапуска");
    trainer.ModeCommand.Execute("slow").Subscribe();
    selection.Restore(["Abmaj9#11"], 0);
    Render("chords-advanced");
    trainer.OpenTheory(true);
    Render("chords-analysis");
    trainer.Theory.Topics.Single(t => t.Id == "chord-seventh").SelectCommand.Execute().Subscribe();
    Render("chords-seventh-compact");
    trainer.CloseTheory();
}

try
{
    Wait(vm.InitializeAsync(Application.Current!));
    Check(vm.Workspace?.Tab.Notes.Count == 23 && vm.Workspace.Fretboard.Rows.All(r => r.Cells.Count == 25),
        "Ля-минорная пентатоника · 23 шага, гриф 0–24");
    vm.Player.Metronome = true;
    Start();
    Check(output.Metronome == (true, false), "Метроном по умолчанию играет четверти");
    vm.Player.MetronomeDivisionIndex = 1;
    Check(output.Metronome == (true, true), "Переход на восьмые во время игры");
    vm.Player.PauseBars = 2;
    Check(output.PauseBars == 2, "Пауза на два такта");
    output.Tick(22, GuitarCapture.Now);
    Check(vm.Workspace!.Tab.Columns[22].IsCurrent, "Подсветка последней ноты");
    output.Rest();
    Check(vm.Player.IsPlaying && vm.Workspace.Current == null, "Пауза без подсветки и остановки плеера");
    output.Tick(0, GuitarCapture.Now);
    Check(vm.Workspace.Tab.Columns[0].IsCurrent && !vm.Workspace.Tab.Columns[22].IsCurrent, "Возврат к первой ноте");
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
    Render("inputs");
    var settingsInput = new GuitarInputViewModel(output, () => new TestInput());
    settingsInput.Restore("""{"Device":"Test","Channel":2,"Delay":55}""");
    Check(!settingsInput.UseAsio && settingsInput.Channel == 2 && settingsInput.Delay == 55, "Настройки до ASIO");
    if (settingsInput.SupportsAsio)
    {
        settingsInput.Restore("""{"Device":"Test ASIO","Channel":3,"Delay":12,"Asio":true}""");
        string saved = "";
        settingsInput.SettingsChanged += json => saved = json;
        settingsInput.Delay = 19;
        var restored = new GuitarInputViewModel(output, () => new TestInput());
        restored.Restore(saved);
        Check(restored.UseAsio && restored.Device == "Test ASIO" && restored.Channel == 3 && restored.Delay == 19,
            "Восстановление четвёртого входа ASIO и компенсации");
    }
    CheckChords();
    vm.Navigate("rhythm");
    Check(vm.IsRhythm && !vm.Player.IsPlaying, "Открыта ритмика");
    var rhythm = vm.Rhythm;
    Render("rhythm-compact");
    window.Width = 1280;
    window.Height = 800;
    Render("rhythm");
    window.Width = 960;
    window.Height = 640;
    rhythm.Bpm = 120;
    Wait(rhythm.ToggleAsync());
    Check(rhythm.Running && !output.RhythmExample && vm.Input.IsOpen, "Ритм с проверкой без образца");
    var origin = GuitarCapture.Now;
    input!.Hit(40, origin);
    input.Hit(40, origin + .5);
    Check(!rhythm.Running && rhythm.Feedback.Contains("отсчёта"), "Защита от попадания метронома на вход");
    vm.Input.Delay = 80;
    Wait(rhythm.ToggleAsync());
    origin = GuitarCapture.Now;
    output.RhythmClock = new(0, origin);
    foreach (var t in new[] { 0, .25, .375, .5, .75, .875, 1, 1.25, 1.375, 1.5, 1.75, 1.875 })
        input!.Hit(40, origin + t + .08);
    output.RhythmClock = new(2.10, origin + 2.10);
    Until(() => rhythm.Summary.Contains("12/12"), "Ритм галопа");
    Check(rhythm.Accuracy == "100%", "Проверка 12 ударов галопа на 120 BPM");
    Check(rhythm.Heard.Count == 12 && Math.Abs(rhythm.Heard.Last() - 15) < .001, "Атаки показаны с учётом задержки");
    Render("rhythm-live");
    Wait(rhythm.ToggleAsync());
    Check(!rhythm.Running && input!.Released, "Пауза закрывает вход ритмики");
    Wait(rhythm.ToggleAsync());
    Check(rhythm.Running && output.RhythmClock.Elapsed == 2.10, "Продолжение с прежнего места");
    input!.Disconnect();
    Check(!rhythm.Running && input.Released && rhythm.Feedback.Contains("Прерван"), "Обрыв входа ритмики");
    vm.Input.Delay = 0;
    rhythm.PatternIndex = 2;
    rhythm.SoundIndex = 2;
    Check(rhythm.Heard.Count == 0, "Смена упражнения убирает прежние атаки");
    Wait(rhythm.ToggleAsync());
    origin = GuitarCapture.Now;
    output.RhythmClock = new(0, origin);
    foreach (var t in new[] { 0, .125, .25, .375, .455, .625, .785, .875, 1.0, 1.164 })
        input!.Hit(40, origin + t);
    output.RhythmClock = new(1.31, origin + 1.31);
    Until(() => rhythm.Summary.Contains("Рано 1") && rhythm.Summary.Contains("Поздно 2"), "Смещение атак шестнадцатых");
    Check(Math.Abs(rhythm.Heard.Last() - 1.164 / .125) < .001, "Дорожка не округляет время удара");
    rhythm.Pause();
    Check(!rhythm.Running && rhythm.HasSession && rhythm.Heard.Count == 10, "Пауза сохраняет метки ударов");
    Render("rhythm-attacks");
    rhythm.Stop();
    Check(rhythm.Heard.Count == 0, "Остановка убирает метки ударов");
    rhythm.ModeIndex = 1;
    rhythm.MeterIndex = 1;
    rhythm.PatternIndex = 5;
    rhythm.SoundIndex = 2;
    Wait(rhythm.ToggleAsync());
    Check(rhythm.Running && output.RhythmExample && !vm.Input.IsOpen && rhythm.Plan.Beats == 4, "Бой 4/4 с образцом");
    vm.Navigate("settings");
    Check(!rhythm.Running, "Дорожка остановлена при выходе");
    vm.Themes.Last().SelectCommand.Execute().Subscribe();
    rhythm.Stop();
    vm.Navigate("rhythm");
    Render("rhythm-paper");
    vm.Navigate("chords");
    Render("chords-paper");
    vm.Navigate("settings");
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
