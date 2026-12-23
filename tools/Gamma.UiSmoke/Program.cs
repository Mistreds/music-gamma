using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Gamma.Audio.Input;
using Gamma.Audio.Output;
using Gamma.Core.Audio;
using Gamma.Core.Themes;
using Gamma.Core.Theory;
using Gamma.Core.Training;
using Gamma.Data;
using Gamma.Desktop.Services;
using Gamma.Desktop.ViewModels;
using Gamma.Desktop.Views;
using ReactiveUI.Avalonia;

// Explicit opt-in hardware probes. Mute both buses and never save samples.
if (args is ["--asio-output", var deviceName, var pairNumber])
{
    using var audio = new Gamma.Audio.GuitarAudioEngine();
    audio.SetMusicVolume(0);
    audio.SetClickVolume(0);
    audio.SetMetronome(true);
    audio.OutputFault += Console.Error.WriteLine;
    var channels = audio.GetChannels(deviceName);
    Console.WriteLine(string.Join(", ", channels.Pairs));
    var selection = new AsioOutput(deviceName, int.Parse(pairNumber) - 1);
    foreach (var route in new AsioOutput?[] { selection, null, selection })
    {
        audio.SelectOutputAsync(route).GetAwaiter().GetResult();
        audio.StartAsync().AsTask().GetAwaiter().GetResult();
        if (!audio.OutputAvailable) throw new InvalidOperationException("Аудиовыход недоступен");
        Console.WriteLine(audio.OutputInfo);
        if (route != null && !audio.GetChannels(deviceName).Outputs.SequenceEqual(channels.Outputs))
            throw new InvalidOperationException("Изменились каналы ASIO");
        audio.BeginSequence([45, 48, 50, 52], 120, true, false);
        if (!SpinWait.SpinUntil(() => audio.CurrentIndex == 2, 2000) || !audio.OutputAvailable)
            throw new InvalidOperationException("Сбой воспроизведения");
        audio.PauseAsync().AsTask().GetAwaiter().GetResult();
        audio.BeginSequence([45, 48, 50, 52], 120, true, true);
        if (!SpinWait.SpinUntil(() => audio.CurrentIndex == 3, 1000) ||
            !SpinWait.SpinUntil(() => audio.CurrentIndex == 0, 1000) || !audio.OutputAvailable)
            throw new InvalidOperationException("Сбой повтора");
        audio.StopAsync().AsTask().GetAwaiter().GetResult();
    }
    return;
}

if (args is ["--asio-input" or "--asio-duplex", var driver, var number])
{
    var channels = GuitarCapture.AsioChannels(driver);
    int channel = int.Parse(number) - 1;
    Console.WriteLine(string.Join(", ", channels));
    using var audio = new Gamma.Audio.GuitarAudioEngine();
    if (args[0] == "--asio-duplex") audio.SelectOutputAsync(new AsioOutput(driver)).GetAwaiter().GetResult();
    audio.SetClickVolume(0);
    audio.SetMusicVolume(0);
    for (int pass = 0; pass < 2; pass++)
    {
        using var capture = audio.CreateCapture(asio: true);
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

// No desktop lifetime. All edits, settings and history are in memory.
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

void CheckExportLocations()
{
    var temp = Directory.CreateTempSubdirectory("griffin-export-");
    try
    {
        var app = temp.CreateSubdirectory("portable").FullName;
        var path = DatabaseLocator.SeedSqlFile(app);
        Check(path == Path.Combine(app, "seed.sql") && DatabaseLocator.Resolve(app) == Path.Combine(app, "gamma.db"),
            "Переносимая сборка хранит базу и экспорт рядом с EXE");
        Wait(gateway.WriteAsync((s, ct) => s.ExportSeedAsync(path, ct), CancellationToken.None));
        Check(File.ReadAllText(path).Contains("minor-pentatonic"), "Экспорт вне дерева решения");
        File.WriteAllText(Path.Combine(temp.FullName, "Gamma.sln"), "");
        var data = Path.Combine(temp.FullName, "Data");
        Check(DatabaseLocator.SeedSqlFile(app) == Path.Combine(data, "seed.sql") &&
            DatabaseLocator.Resolve(app) == Path.Combine(data, "gamma.db"), "База и экспорт внутри решения остаются в Data");
    }
    finally { temp.Delete(true); }
}

void CheckPrograms()
{
    vm.DismissCommand.Execute().Subscribe();
    window.Width = 1280;
    window.Height = 800;
    vm.Themes.Single(t => t.Id == ThemeCatalog.DefaultId).SelectCommand.Execute().Subscribe();
    vm.Player.Bpm = 87;
    vm.Player.Loop = true;
    vm.Player.Metronome = false;
    var profile = vm.Profile;
    vm.Navigate("profile");
    Until(() => vm.IsProfile && profile.Stages.Count == 9, "Пять программ");
    int startXp = profile.Progress.Xp;
    Check(profile.Programs.Count == 5 && profile.Skills.Count == 13 && profile.ModeIndex == 2,
        "Профиль с программами, упражнениями и режимом проверки");
    Render("programs");
    profile.ModeIndex = 1;
    profile.StartCommand.Execute().Subscribe();
    Until(() => vm.Workout?.Index == 0 && vm.Player.IsPlaying, "Начало программы");
    var session = vm.Workout!;
    Check(vm.Player.Study && !vm.Player.Loop && vm.Exercise!.Tab.Notes.Count == 32, "Разбор первого задания");
    foreach (var note in vm.Exercise!.Tab.Notes) input!.Hit(note.Midi, GuitarCapture.Now);
    Until(() => session.Counting, "Пауза перед следующим заданием");
    Check(session.Stars == "★★☆" && session.Summary.Contains("+45 XP") && session.Unlock.Contains("Первая звезда"),
        "Две звезды за безошибочный разбор и открытие награды");
    Render("program-reward");
    Until(() => session.Index == 1 && vm.Player.IsPlaying, "Автоматическая смена упражнения");
    Check(vm.Exercise.Tab.Notes.Count == 48 && vm.Player.CurrentIndex == 0, "После Веера автоматически началась хроматика");
    foreach (var note in vm.Exercise.Tab.Notes)
    {
        input!.Hit(note.Midi - 1, GuitarCapture.Now);
        input.Hit(note.Midi, GuitarCapture.Now);
    }
    Until(() => session.ResultVisible, "Неудачный проход");
    Check(!session.Counting && session.Stars == "☆☆☆" && session.Unlock.Contains("Шаг 1"),
        "Много исправлений останавливают автопереход, дана подсказка к ошибке");
    session.RetryCommand.Execute().Subscribe();
    Until(() => session.Index == 1 && vm.Player.IsPlaying, "Повтор неудачного задания");
    session.NextCommand.Execute().Subscribe();
    Until(() => session.Index == 2 && vm.Player.IsPlaying && vm.Exercise is PositionWorkspaceViewModel,
        "Переход от техники к пентатонике");
    Check(session.Cue.Contains("A  C  D  E  G") && session.NextTitle.Contains("с лада 8"),
        "Ноты пентатоники и подготовка к следующему заданию");
    Render("program-scale");
    foreach (var note in vm.Exercise.Tab.Notes) input!.Hit(note.Midi, GuitarCapture.Now);
    Until(() => session.Counting, "Награда за пентатонику");
    session.WaitCommand.Execute().Subscribe();
    Check(!session.Counting && session.ResultVisible, "Остановка обратного отсчёта");
    vm.Navigate("profile");
    Until(() => profile.Progress.Xp == startXp + 90, "Обновление профиля");
    Check(vm.Workout == null && !vm.Player.Guided && !vm.Player.IsPlaying && !vm.Player.Checking &&
        vm.Player.Bpm == 87 && vm.Player.Loop && !vm.Player.Metronome && profile.NextIndex == 1 &&
        profile.Stages[2].Done, "Пропуск не засчитан, настройки тренажёра восстановлены");
    profile.ModeIndex = 0;
    Check(profile.NextIndex == 0 && !profile.Stages.Any(s => s.Done), "Режим без проверки имеет отдельные прохождения");
    profile.Stages[^1].Start.Execute().Subscribe();
    Until(() => vm.Player.IsPlaying && vm.Workout?.Index == 8, "Запуск финала без проверки");
    output.Tick(0, GuitarCapture.Now);
    output.Finish();
    Until(() => vm.Workout?.ResultVisible == true, "Завершение финала");
    Check(!vm.Workout!.Counting && !vm.Workout.HasNext && vm.Workout.Stars == "", "Финал не зацикливается");
    vm.Navigate("profile");
    Until(() => profile.Stages[^1].Done, "Пройдено без проверки");
    Check(profile.Progress.Xp == startXp + 90, "Самостоятельный режим не даёт опыта");
    profile.ModeIndex = 2;
    profile.Programs.Single(p => p.Program.Id == "modes").Select.Execute().Subscribe();
    profile.StartCommand.Execute().Subscribe();
    Until(() => vm.Player.IsPlaying && vm.Workout?.Program.Id == "modes", "Лады в темпе");
    void PerfectTake()
    {
        var steps = vm.Exercise!.Tab.Notes;
        var duration = 30 / vm.Player.Bpm;
        var time = GuitarCapture.Now - steps.Count * duration - 1;
        for (int i = 0; i < steps.Count; i++)
        {
            output.Tick(i, time + i * duration, vm.Player.Bpm);
            input!.Hit(steps[i].Midi, time + i * duration);
        }
        output.Finish();
    }
    PerfectTake();
    Until(() => vm.Workout?.Counting == true, "Проверка лада");
    Check(vm.Workout!.Stars == "★★★" && vm.Workout.NextTitle.Contains("54 BPM"),
        "Чистый лад в темпе даёт три звезды, виден следующий темп");
    Check(!vm.Workout.Unlock.Contains("Новый уровень") && Math.Abs(vm.Workout.LevelXp - .504) < .00001,
        "126 XP заполняют только 0,504% первого уровня");
    Render("program-level");
    vm.Workout.NextCommand.Execute().Subscribe();
    Until(() => vm.Player.IsPlaying && vm.Workout?.Index == 1, "Следующее задание в темпе");
    PerfectTake();
    Until(() => vm.Workout?.Counting == true, "Второй лад");
    Check(vm.Workout.Reward.Contains("+37 XP") && vm.Workout.Reward.Contains("2 за темп"), "Бонус за ускорение");
    vm.Navigate("profile");
    Until(() => profile.Progress.Xp == startXp + 163, "Запись трёх звёзд");
    Check(profile.Stages[1].Number == "★★★", "Рекорд в списке заданий");
    Render("program-progress");
    void PickTonic(IEnumerable<TonicChoice> choices, string label)
    {
        Dispatcher.UIThread.RunJobs();
        var choice = choices.Single(t => t.Label == label);
        var button = window.GetVisualDescendants().OfType<Button>()
            .Single(b => b.IsEffectivelyVisible && ReferenceEquals(b.DataContext, choice));
        button.Command!.Execute(null);
        Dispatcher.UIThread.RunJobs();
    }
    Check(profile.ProgramRoots.Count == 14 && profile.ProgramRoots.Single(t => t.Played).Label == "A",
        "Тоники программы и отметка прогресса");
    PickTonic(profile.ProgramRoots, "Db");
    Check(profile.NextIndex == 0 && profile.Stages.All(s => !s.Done && s.Title.StartsWith("Db ·")),
        "Смена тоники обновляет все лады и начало программы");
    profile.StartCommand.Execute().Subscribe();
    Until(() => vm.Player.IsPlaying && vm.Workout?.Program.Root == "Db", "Начало программы от Db");
    Check(vm.Workout!.Cue.Contains("Db  Eb  F  Gb  Ab  Bb  C") && vm.Exercise!.Tab.Notes.All(n => !n.Pitch.Contains('#')),
        "Бемоли в формуле и табулатуре Db");
    PerfectTake();
    Until(() => vm.Workout?.Counting == true, "Завершение ионийского Db");
    vm.Navigate("profile");
    Until(() => profile.Progress.Xp == startXp + 199, "Запись прохода в Db");
    Check(profile.NextIndex == 1 && profile.ProgramRoots.Count(t => t.Played) == 2, "Отдельный прогресс Db");
    PickTonic(profile.ProgramRoots, "A");
    Check(profile.NextIndex == 2 && profile.Stages[1].Number == "★★★", "Восстановлены звёзды и номер задания в A");
    profile.TabCommand.Execute("skills").Subscribe();
    profile.Category = 2;
    Check(profile.Skills[0].Stats.Checked == 3 && profile.SkillRoots.Count == 15, "Общая статистика всех тоник");
    PickTonic(profile.SkillRoots, "Db");
    Check(profile.Skills[0].Stats is { Checked: 1, BestBpm: 52 } && profile.Skills[0].Variants.Count == 1,
        "Рекорд и позиции только для Db");
    PickTonic(profile.SkillRoots, "A");
    Check(profile.Skills.Count == 7 && profile.Skills[0].Stats is { BestStars: 3, BestBpm: 54, Pitch: 100, Rhythm: 100 },
        "Точность и ритм для ионийского лада");
    Render("profile-modes");
    var toggle = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>()
        .Single(b => b.Name == "VariantsToggle" && ReferenceEquals(b.DataContext, profile.Skills[0]));
    toggle.IsChecked = true;
    Render("profile-variants");
    profile.Category = 1;
    Check(profile.Skills.Count == 5 && profile.Skills[0].Variants.Any(r => r.Title.StartsWith("A ·")),
        "Разбивка пентатоники по тонике и позиции");
    window.Width = 960;
    window.Height = 640;
    Render("profile-compact");
    profile.TabCommand.Execute("badges").Subscribe();
    Render("profile-badges");
    profile.TabCommand.Execute("programs").Subscribe();
    Render("programs-compact");
    profile.Programs.Single(p => p.Program.Id == "boxes").Select.Execute().Subscribe();
    PickTonic(profile.ProgramRoots, "E");
    var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PentatonicPicker");
    picker.SelectedIndex = 1;
    Until(() => profile.Selected.Pentatonic == "major-pentatonic", "Выбор мажорной пентатоники");
    Check(profile.Selected.Steps.Skip(1).Take(6).All(s => s.Root == "E" && s.Scale == "major-pentatonic"),
        "Пять боксов мажорной пентатоники от E");
    Render("boxes-compact");
    profile.Stages[2].Start.Execute().Subscribe();
    Until(() => vm.Player.IsPlaying && vm.Workout?.Index == 2, "Пентатоника от E");
    Check(vm.Workout!.Cue.Contains("E  F#  G#  B  C#"), "Ноты ми-мажорной пентатоники");
    PerfectTake();
    Until(() => vm.Workout?.Counting == true, "Оценка пентатоники E");
    vm.Navigate("profile");
    Until(() => profile.Progress.Xp == startXp + 236, "Запись прохода в E");
    Check(profile.Stages[2].Done, "Пройденная позиция в E");
    picker.SelectedIndex = 0;
    Check(!profile.Stages[2].Done, "Минорная пентатоника от E имеет свой прогресс");
    picker.SelectedIndex = 1;
    Check(profile.Stages[2].Done, "Возврат к мажорной пентатонике");
    var saved = gateway.ReadAsync(async (s, ct) =>
        (History: await s.Practice.ReadAsync(ct), Scales: await s.Repository.GetScalesAsync(ct),
         Rhythm: await s.Practice.ReadRhythmAsync(ct)), CancellationToken.None);
    Wait(saved);
    var reopened = new MusicianProfileViewModel((_, _, _) => Task.CompletedTask, _ => Task.CompletedTask);
    reopened.Load(saved.Result.History, saved.Result.Scales, vm.Catalog.RootNames, saved.Result.Rhythm);
    Check(reopened.Selected is { Id: "boxes", Root: "E", Pentatonic: "major-pentatonic" } && reopened.Stages[2].Done &&
        reopened.Programs.Single(p => p.Program.Id == "modes") is { Program.Root: "Db", Completed: 1 },
        "После повторного открытия профиль помнит последнюю сыгранную тонику каждой программы");
    profile.TabCommand.Execute("skills").Subscribe();
    PickTonic(profile.SkillRoots, "E");
    Check(profile.Skills[1].Stats is { Checked: 1, BestStars: 3 } && !profile.Skills[0].HasVariants,
        "Мажорная и минорная пентатоника от E разделены");
    profile.Category = 0;
    Check(!profile.CanFilterSkills && profile.SkillRoots.Count == 0 && profile.Skills[0].HasVariants,
        "Для техники остаётся разбивка по начальному ладу");
    profile.Category = 1;
    Check(profile.SkillRoots.Single(r => r.Selected).Label == "E", "Фильтр тоники сохранён при смене группы");
    PickTonic(profile.SkillRoots, "Все");
    profile.Skills[0].Variants[0].Play.Execute().Subscribe();
    Until(() => vm.IsPractice && vm.Workspace!.Request.ScaleId == "minor-pentatonic", "Свободная практика из профиля");
    Check(!vm.Player.IsPlaying && vm.Workout == null, "Выход отменил автопереход");
    vm.Player.ModeIndex = 2;
    vm.Player.Bpm = 120;
    vm.Player.Loop = false;
    Start();
    PerfectTake();
    Until(() => vm.Reward.Contains("+58 XP"), "Опыт в свободной практике");
    Check(vm.Reward.Contains("★★★"), "Награда за свободную игру видна в тренажёре");
    vm.Navigate("profile");
    Until(() => profile.Progress.Xp == startXp + 294, "Обновление после свободной практики");
    PickTonic(profile.SkillRoots, "Gb");
    profile.Category = 3;
    Check(profile.Skills.All(s => s.Title.StartsWith("Gb ·")), "Фильтр тоники в остальных гаммах");
    profile.Category = 1;
    Check(profile.Skills.All(s => s.Stats.Checked == 0 && !s.HasVariants), "Для новой тоники нет чужих рекордов");
    profile.Skills[0].Play.Execute().Subscribe();
    Until(() => vm.IsPractice && vm.Workspace!.Request.Root.Id == "Gb", "Открытие навыка без истории");
    Check(vm.RootId == "Gb" && vm.Workspace!.Request.ScaleId == "minor-pentatonic", "Игра от выбранной тоники без истории");
}

void CheckTriplets()
{
    int before = vm.Profile.Progress.Xp;
    vm.Navigate("rhythm");
    var rhythm = vm.Rhythm;
    rhythm.ModeIndex = 0;
    rhythm.SoundIndex = 1;
    rhythm.PatternIndex = (int)RhythmPattern.QuarterTriplets;
    rhythm.MeterIndex = 1;
    rhythm.Bpm = 120;
    vm.Input.Delay = 0;
    Render("triplet-quarters");
    rhythm.PatternIndex = (int)RhythmPattern.SixteenthTriplets;
    Render("triplet-sixteenths");
    rhythm.MeterIndex = 0;
    rhythm.PatternIndex = (int)RhythmPattern.EighthTriplets;
    window.Width = 1280;
    window.Height = 800;
    Wait(rhythm.ToggleAsync());
    double origin = GuitarCapture.Now;
    output.RhythmClock = new(0, origin);
    for (int i = 0; i < 48; i++) input!.Hit(40, origin + i / 6d);
    output.RhythmClock = new(8.01, origin + 8.01);
    Until(() => rhythm.Reward.Contains("+58 XP"), "Опыт за четыре такта триолей");
    rhythm.Pause();
    Check(rhythm.Counter.Contains("Такт 5") && rhythm.Summary.Contains("48/48") && rhythm.Accuracy == "100%" &&
        rhythm.Heard.Count == 48 && rhythm.Mark(94)?.Grade == RhythmGrade.OnTime, "48 восьмых триолей на 120 BPM");
    Render("rhythm-triplets");
    window.Width = 960;
    window.Height = 640;
    Render("triplet-result-compact");
    rhythm.Stop();
    vm.Navigate("profile");
    Until(() => vm.Profile.Progress.Xp == before + 58, "Опыт ритмики сохраняется в профиле");
    Check(vm.Profile.Progress.Clean > 0, "Чистая ритмика учитывается в профиле");
}

void CheckRhythmPrograms()
{
    window.Width = 1280;
    window.Height = 800;
    var profile = vm.Profile;
    var rhythm = vm.Rhythm;
    profile.ShowRhythmPrograms();
    Check(profile.Programs.Count == 3 && profile.Stages.Count == 8 && !profile.Selected.CanChangeRoot,
        "Три программы ритмики с отдельными заданиями");
    profile.Programs[2].Select.Execute().Subscribe();
    Render("rhythm-programs");
    profile.Programs[0].Select.Execute().Subscribe();
    profile.StartCommand.Execute().Subscribe();
    Until(() => vm.IsRhythm && rhythm.Running, "Начало программы ритмики");
    Check(rhythm.Plan is { Pattern: RhythmPattern.Quarters, Bpm: 60, EndTick: 64 } && !rhythm.CanEdit,
        "Программа устанавливает размер, рисунок и темп");
    int before = profile.Progress.Xp;
    double origin = GuitarCapture.Now;
    output.RhythmClock = new(0, origin);
    for (int i = 0; i < 16; i++) input!.Hit(40, origin + i);
    output.RhythmClock = new(8.3, origin + 8.3);
    Until(() => rhythm.Summary.Contains("9/9"), "Первая половина задания");
    Render("rhythm-stage");
    output.RhythmClock = new(16.2, origin + 16.2);
    Until(() => rhythm.StopText == "Отменить переход", "Автопереход после четырёх тактов");
    Check(rhythm.Reward.Contains("★★★") && rhythm.Summary.Contains("16/16"), "Нет оценки пятого такта");
    Check(rhythm.BarResults.Count == 4 && rhythm.BarResults.All(b => b.Percent == 100), "Точность каждого такта");
    Render("rhythm-pass");
    Until(() => rhythm.Running && rhythm.Plan.Pattern == RhythmPattern.Eighths, "Автосмена рисунка");
    Check(rhythm.Bpm == 64 && rhythm.Counter.StartsWith("Отсчёт"), "Новый темп и такт отсчёта");
    output.RhythmClock = new(16, GuitarCapture.Now);
    Until(() => rhythm.Feedback.Contains("Попробуйте"), "Порог ритмики");
    Check(!rhythm.Running && !rhythm.CanStop && rhythm.Accuracy == "0%", "Ошибка оставляет задание для повтора");
    window.Width = 960;
    window.Height = 640;
    Render("rhythm-failure-compact");
    window.Width = 1280;
    window.Height = 800;
    rhythm.ProgramsCommand.Execute().Subscribe();
    Until(() => vm.IsProfile && profile.Progress.Xp > before, "Возврат к программе ритмики");
    Check(profile.NextIndex == 1 && profile.Stages[0].Number == "★★★" && rhythm.Bpm == 120 &&
        rhythm.Plan.Pattern == RhythmPattern.EighthTriplets, "Продолжение с первого непройденного задания и возврат настроек");
    profile.RhythmModeIndex = 1;
    profile.StartCommand.Execute().Subscribe();
    Until(() => vm.IsRhythm && rhythm.Running && output.RhythmExample, "Образец программы без оценки");
    output.RhythmClock = new(16.3, GuitarCapture.Now);
    Until(() => rhythm.StopText == "Отменить переход", "Зачёт образца");
    rhythm.Stop();
    Check(!rhythm.CanStop && !rhythm.Running, "Отмена автоперехода");
    rhythm.ProgramsCommand.Execute().Subscribe();
    Until(() => vm.IsProfile && profile.Stages[0].Done, "Пройдено с образцом");
    Check(profile.Stages[0].Number == "✓" && profile.Progress.Xp == before + 39, "Прогресс режима с образцом без XP");
    profile.TabCommand.Execute("skills").Subscribe();
    profile.Category = 4;
    Check(!profile.CanFilterSkills && profile.Skills.Count == 12 && profile.Skills[0].Stats is { Checked: 1, Rounds: 2 } &&
        profile.Skills[(int)RhythmPattern.EighthTriplets].Stats is { BestBpm: 120, BestStars: 3, Rhythm: 100 },
        "В навыках есть все рисунки и история свободной ритмики");
    Render("rhythm-skills");
    profile.Skills[0].Variants.Single().Play.Execute().Subscribe();
    Until(() => vm.IsRhythm && rhythm.CanEdit && rhythm.Bpm == 60, "Ритмика из навыков");
    Check(!rhythm.InProgram && rhythm.Plan.Pattern == RhythmPattern.Quarters, "Открытие рисунка по размеру");
}

void CheckTempoRamp()
{
    var player = vm.Player;
    vm.Navigate("practice");
    player.ModeIndex = 2;
    player.Bpm = 80;
    player.Loop = false;
    player.AutoTempo = true;
    player.RampEnabled = true;
    player.RampBars = 1;
    player.RampIncrement = 10;
    player.TargetBpm = 95;
    Dispatcher.UIThread.RunJobs();
    var button = window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Автотемп" && b.IsEffectivelyVisible);
    button.Flyout!.ShowAt(button);
    Render("tempo-ramp");
    button.Flyout.Hide();
    Start();
    var notes = vm.Exercise!.Tab.ActiveNotes;
    var ramp = output.Options.Ramp!;
    Check(!player.AutoTempo && !player.CanChangeBpm && notes.Count > 8 && ramp == new TempoRamp(80, 1, 10, 95) &&
        output.Options.CountInBeats == 4, "Ускорение по тактам независимо от чистых повторов");
    double origin = GuitarCapture.Now - 50, seconds = 0;
    for (int i = 0; i < notes.Count; i++)
    {
        int bpm = ramp.BpmAt(i / 8);
        output.Tick(i, origin + seconds, bpm);
        input!.Hit(notes[i].Midi, origin + seconds);
        seconds += 30d / bpm;
    }
    Check(player.LiveBpm == ramp.BpmAt((notes.Count - 1) / 8) && player.Bpm == 80, "Ползунок следует за темпом без изменения начального BPM");
    output.Finish();
    Until(() => !player.IsPlaying, "Проверка с изменением темпа");
    var saved = gateway.ReadAsync((s, ct) => s.Practice.ReadAsync(ct), CancellationToken.None);
    Wait(saved);
    var result = saved.Result[0].Result;
    Check(result.Clean && Math.Abs(result.Seconds - seconds) < 1e-6 && result.Bpm == Math.Round(notes.Count * 30d / seconds) &&
        player.LiveBpm == 80, "Чистый проход засчитан по фактической длительности и среднему темпу");
    vm.Navigate("drills");
    player.ModeIndex = 0;
    player.Loop = true;
    Start();
    output.Tick(8, GuitarCapture.Now, 90);
    player.Pause();
    Check(player.LiveBpm == 90 && output.Options.Ramp == ramp, "Ускорение упражнений сохраняется при паузе");
    Start();
    Check(output.Options.Ramp == ramp && player.LiveBpm == 90, "Продолжение без повторной прибавки");
    player.StopCommand.Execute().Subscribe();
    Until(() => !player.IsPlaying && player.LiveBpm == 80, "Стоп возвращает начальный темп");
    int before = vm.Profile.Progress.Xp;
    vm.Navigate("profile");
    Until(() => vm.Profile.Progress.Xp > before, "Опыт за игру с ускорением");
    vm.Profile.TabCommand.Execute("programs").Subscribe();
    vm.Profile.GroupCommand.Execute("guitar").Subscribe();
    vm.Profile.Programs[0].Select.Execute().Subscribe();
    vm.Profile.ModeIndex = 2;
    vm.Profile.Stages[0].Start.Execute().Subscribe();
    Until(() => vm.IsWorkout && player.IsPlaying, "Ускорение внутри программы");
    Check(output.Options.Ramp == new TempoRamp(48, 1, 10, 95) && !player.Loop && player.Guided,
        "Задание программы начинает ускорение со своего BPM");
    vm.Workout!.NextCommand.Execute().Subscribe();
    Until(() => vm.Workout?.Index == 1 && player.IsPlaying, "Следующее задание с ускорением");
    Check(output.Options.Ramp == new TempoRamp(50, 1, 10, 95), "При смене упражнения отсчёт тактов начинается заново");
    vm.Navigate("practice");
    player.RampEnabled = false;
}

void CheckExperience()
{
    vm.Navigate("profile");
    var profile = vm.Profile;
    var catalog = gateway.ReadAsync((s, ct) => s.Repository.GetScalesAsync(ct), CancellationToken.None);
    Wait(catalog);
    var date = DateTimeOffset.UtcNow.AddDays(-4.5);
    var rounds = Enumerable.Repeat(new RhythmRound(RhythmPattern.EighthTriplets, 4, 120, 48, 48, 0, Date: date), 500).ToArray();
    profile.Load([], catalog.Result, vm.Catalog.RootNames, rounds, date);
    profile.ShowRhythmPrograms();
    Check(profile.Progress is { Xp: 28422, Level: 2, Stars: 1500 } && profile.HasLoss && profile.LossNotice.Contains("578") &&
        profile.Progress.Experience.Level.Remaining == 26578, "Списание за перерыв и новая шкала опыта в профиле");
    Render("experience-break");
    var button = window.GetVisualDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Опыт и звания");
    button.Flyout!.ShowAt(button);
    Render("experience-rules");
    button.Flyout.Hide();
    profile.Load([], catalog.Result, vm.Catalog.RootNames, rounds, date);
    Check(profile.Progress.Xp == 28422, "Повторный просмотр профиля не списывает опыт повторно");
}

void CheckDrills()
{
    var scale = vm.Workspace!;
    var bpm = vm.Player.Bpm;
    Start();
    for (int i = 0; i < scale.Tab.ActiveNotes.Count; i++)
        output.Tick(i, GuitarCapture.Now);
    output.Finish();
    vm.Navigate("drills");
    var exercise = vm.Exercise!;
    Check(vm.IsDrills && vm.SelectedDrill.Id == "fan" && vm.DrillStart == 9 && vm.DrillFingers &&
        exercise.Tab.Notes.Count == 32 && !exercise.Tab.HasRanges && exercise.Tab.Warning == "" &&
        exercise.Tab.Columns.Count(c => c.BarStart) == 3 && exercise.Tab.Columns[8].BarStart,
        "Веер с девятого лада и подсказками пальцев");
    Render("fan");
    var picker = window.GetVisualDescendants().OfType<ComboBox>().Single(c => AutomationProperties.GetName(c) == "Упражнение");
    var fret = window.GetVisualDescendants().OfType<NumericUpDown>().Single(c => AutomationProperties.GetName(c) == "Начальный лад");
    Check(picker.SelectedItem == vm.SelectedDrill && fret.Value == 9, "Выбор упражнения и лада в интерфейсе");
    foreach (var drill in vm.Drills)
    {
        picker.SetCurrentValue(ComboBox.SelectedItemProperty, drill);
        var current = vm.Exercise!;
        var cells = current.Fretboard.Rows.SelectMany(row => row.Cells).ToArray();
        if (vm.SelectedDrill != drill || cells.Any(c => c.IsRoot || c.IsGhost) ||
            current.Tab.Notes.Any(n => !cells.Any(c => c.IsInScale && c.StringIndex == n.StringIndex &&
                c.Fret == n.Fret && c.Midi == n.Midi && c.NoteLabel == n.Name)))
            throw new InvalidOperationException(drill.Name);
    }
    Check(vm.Player.Bpm == bpm, "Выбор рисунка сохраняет темп и согласует гриф с табулатурой");
    vm.SelectedDrill = vm.Drills.Single(d => d.Id == "whole-tones");
    fret.SetCurrentValue(NumericUpDown.ValueProperty, 10m);
    vm.DrillTempoCommand.Execute().Subscribe();
    exercise = vm.Exercise!;
    Check(vm.Player.Bpm == 48 && vm.DrillStart == 10 && exercise.Tab.Notes[2] is { Fret: 14, Finger: 4, Midi: 64 },
        "Растяжка на два тона и установка рекомендованного темпа");
    Start();
    output.Tick(2, GuitarCapture.Now);
    Check(output.Sequence.SequenceEqual(exercise.Tab.Notes.Select(n => n.Midi)) &&
        exercise.Tab.Columns[2] is { IsCurrent: true, Annotation: "4↓" } &&
        exercise.Fretboard.Rows[3].Cells.Single(c => c.IsActive) is { Fret: 14, Label: "4" },
        "Аппликатура, штрих и образец совпадают");
    Render("drills");
    vm.DrillLabelCommand.Execute("notes").Subscribe();
    Check(exercise.Fretboard.Rows[3].Cells.Single(c => c.IsActive).Label == "E", "Названия нот без привязки к гамме");
    vm.DrillLabelCommand.Execute("fingers").Subscribe();
    exercise.Tab.SelectFragment(3, 12);
    Check(exercise.Tab.Columns[11].BarStart && !exercise.Tab.Columns[8].BarStart,
        "Границы тактов отсчитываются от первой выбранной восьмой");
    Start();
    output.Tick(3, GuitarCapture.Now);
    vm.DrillStart = vm.LastDrillStart;
    Check(!vm.Player.IsPlaying && exercise.Current == null && vm.Exercise!.Current == null &&
        vm.Exercise.Tab.Notes.Max(n => n.Fret) == 24, "Перенос останавливает воспроизведение и убирает подсветку");
    vm.SelectedDrill = vm.Drills.Single(d => d.Id == "shift");
    Check(vm.DrillStart == 19 && fret.Maximum == 19 && fret.Value == 19, "Более широкое упражнение помещается на гриф");
    vm.DrillStart = 7;
    exercise = vm.Exercise!;
    var shared = exercise.Fretboard.Rows[2].Cells.Single(c => c.Fret == 9);
    Check(shared.Label == "…", "Один лад для нескольких пальцев");
    exercise.Tab.SelectFragment(2, 5);
    Start();
    output.Tick(0, GuitarCapture.Now);
    Check(shared.Label == "3" && exercise.Tab.CurrentIndex == 2, "Первое появление лада во фрагменте");
    output.Tick(3, GuitarCapture.Now);
    Check(shared.Label == "2" && exercise.Tab.CurrentIndex == 5 && output.Sequence.Count == 4,
        "При повторе лада меняется палец");
    output.Finish();
    vm.Navigate("practice");
    Check(vm.Exercise == scale && scale.Tab is { Start: 6, ActiveNotes.Count: 5 } && exercise.Current == null,
        "Возврат к собственному фрагменту гаммы");
    vm.ProgressCommand.Execute().Subscribe();
    Until(() => vm.Progress.Visible, "История гамм и техники");
    vm.Progress.Rows.First(r => r.Entry.Exercise.Drill?.Id == "shift").OpenCommand.Execute().Subscribe();
    Until(() => vm.IsDrills && !vm.Progress.Visible, "Возврат к технике из истории");
    Check(vm.DrillStart == 7 && vm.Exercise!.Tab is { Start: 2, ActiveNotes.Count: 4 },
        "История восстанавливает лад и границы фрагмента");
    vm.Player.ModeIndex = 1;
    Start();
    var notes = vm.Exercise!.Tab.ActiveNotes;
    var study = window.OwnedWindows.OfType<StudyWindow>().Single();
    var stroke = study.FindControl<TextBlock>("Stroke")!;
    Check(stroke.Text == "Удар вниз", "Начальный штрих в окне разбора");
    input!.Hit(notes[0].Midi, GuitarCapture.Now);
    Check(vm.Exercise.Current == notes[1] && vm.Exercise.Tab.Columns[2].Result == "✓" &&
        study.FindControl<TextBlock>("Pitch")!.Text == notes[1].Pitch && stroke.Text == "Удар вверх",
        "Разбор техники проверяет высоту и обновляет окно");
    Render("drills-study", study);
    vm.SelectedDrill = vm.Drills.Single(d => d.Id == "spider");
    Check(!vm.Player.IsPlaying && input.Released, "Смена упражнения закрывает вход");
    window.Width = 960;
    window.Height = 640;
    vm.Player.ModeIndex = 2;
    vm.Player.Bpm = 120;
    var spider = vm.Exercise!.Tab;
    spider.SelectFragment(0, 7);
    Start();
    double begin = GuitarCapture.Now - 2.5;
    for (int i = 0; i < 8; i++)
    {
        output.Tick(i, begin + i * .25);
        input!.Hit(spider.Notes[i].Midi, begin + i * .25);
    }
    output.Finish();
    Until(() => !vm.Player.IsPlaying, "Проверка Паука");
    Check(spider.Columns.Take(8).All(c => c.Result == "✓") && vm.Player.Feedback.Contains("8/8"),
        "Все восемь нот Паука проверены в темпе");
    Render("drills-timed");
    vm.Player.ModeIndex = 0;
    vm.Player.Bpm = bpm;
    spider.ToggleFragment();
    Start();
    output.Tick(6, GuitarCapture.Now);
    Render("drills-compact");
    vm.ProgressCommand.Execute().Subscribe();
    Until(() => vm.Progress.Visible, "История техники");
    vm.Progress.Rows.First(r => r.Entry.Exercise is { Drill: null, Fragment: true, Start: 6, Length: 5 })
        .OpenCommand.Execute().Subscribe();
    Until(() => vm.IsPractice && !vm.Progress.Visible, "Открытие гаммы из истории техники");
    Check(vm.Exercise == vm.Workspace && vm.Workspace!.Request == scale.Request &&
        vm.Workspace.Tab.ActiveNotes.SequenceEqual(scale.Tab.ActiveNotes),
        "Из истории техники можно продолжить гамму");
    vm.Player.Bpm = bpm;
    vm.Navigate("drills");
    vm.Navigate("editor");
    Check(vm.Editor?.Caption.Contains(scale.Name) == true && !vm.Player.IsPlaying, "Редактор работает с гаммой");
    vm.Navigate("practice");
    window.Width = 1280;
    window.Height = 800;
}

void CheckThemes()
{
    var app = Application.Current!;
    var palettes = app.Styles.OfType<FluentTheme>().Single().Palettes;
    var marker = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("active") && b.Classes.Contains("fret"))
        .GetVisualDescendants().OfType<Border>().Single(b => b.Classes.Contains("marker"));
    var tab = window.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains("tabNote") && b.Classes.Contains("now"));
    var accents = new HashSet<Color>();
    foreach (var theme in ThemeCatalog.All)
    {
        var item = vm.Themes.Single(t => t.Id == theme.Id);
        item.SelectCommand.Execute().Subscribe();
        Render("theme-" + theme.Id);
        var variant = theme.Scheme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
        var accent = item.Swatch!.Tonic.Color;
        var play = item.Swatch.Play.Color;
        var saved = gateway.ReadAsync((s, ct) => s.Repository.GetUserSettingsAsync(ct), CancellationToken.None);
        Wait(saved);
        Check(vm.Themes.Single(t => t.IsSelected) == item && saved.Result.ThemeId == theme.Id &&
            app.ActualThemeVariant == variant && palettes[variant].Accent == accent && accents.Add(accent) &&
            accent != play && ((ISolidColorBrush)marker.Background!).Color == play &&
            marker.BoxShadow[0].Color == play && ((ISolidColorBrush)tab.Background!).Color == play,
            $"Схема «{item.Label}» · выбор, сохранение, акцент и подсветка грифа и табулатуры");
    }
    vm.Themes.Single(t => t.Id == ThemeCatalog.DefaultId).SelectCommand.Execute().Subscribe();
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
    var chordChecks = gateway.ReadAsync((s, ct) => s.Practice.ReadChordChecksAsync(ct), CancellationToken.None);
    Wait(chordChecks);
    Check(chordChecks.Result.Count > 0, "Проверка аккорда прерывает отсчёт перерыва");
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
    Wait(gateway.WriteAsync((s, ct) => s.Repository.UpdateUserSettingAsync(UserSettingKeys.ClickVolume, "0.65", ct), CancellationToken.None));
    Wait(vm.InitializeAsync(Application.Current!));
    Check(window.Title == "Грифон" && window.Icon != null, "Главное окно с названием и значком");
    Check(output.ClickVolume == .65 && output.MusicVolume == .8, "Восстановление громкости метронома и гитары");
    Check(vm.Workspace?.Tab.Notes.Count == 24 && vm.Workspace.Fretboard.Rows.All(r => r.Cells.Count == 25),
        "Ля-минорная пентатоника · 24 шага, гриф 0–24");
    vm.Player.Metronome = true;
    Start();
    Check(output.Metronome == (true, false), "Метроном по умолчанию играет четверти");
    var playerBar = window.GetVisualDescendants().OfType<PlayerBarView>().Single();
    var volume = playerBar.GetVisualDescendants().OfType<Slider>().Single(s => AutomationProperties.GetName(s) == "Громкость метронома");
    Check(volume.Value == 65, "Громкость метронома в плеере");
    volume.SetCurrentValue(Slider.ValueProperty, 95d);
    Check(vm.Player.IsPlaying && output.ClickVolume == .95 && output.MusicVolume == .8,
        "Громкость метронома меняется во время игры независимо от гитары");
    vm.Player.MetronomeDivisionIndex = 1;
    Check(output.Metronome == (true, true), "Переход на восьмые во время игры");
    vm.Player.PauseBars = 2;
    Check(output.PauseBars == 2, "Пауза на два такта");
    output.Tick(11, GuitarCapture.Now);
    Check(vm.Workspace!.Current is { StringIndex: 0, Fret: 8, Midi: 72 } && vm.Workspace.Tab.Columns[11].IsCurrent,
        "Восьмой лад первой струны завершает подъём");
    output.Tick(12, GuitarCapture.Now);
    Check(vm.Workspace.Current is { StringIndex: 0, Fret: 8, Midi: 72 } && vm.Workspace.Fretboard.Rows[0].Cells[8].IsActive &&
        !vm.Workspace.Tab.Columns[11].IsCurrent && vm.Workspace.Tab.Columns[12].IsCurrent,
        "Повтор вершины начинает спуск в следующей колонке на том же ладу");
    Render("turnaround");
    output.Tick(23, GuitarCapture.Now);
    Check(vm.Workspace.Tab.Columns[23].IsCurrent, "Подсветка последней ноты");
    output.Rest();
    Check(vm.Player.IsPlaying && vm.Workspace.Current == null, "Пауза без подсветки и остановки плеера");
    output.Tick(0, GuitarCapture.Now);
    Check(vm.Workspace.Tab.Columns[0].IsCurrent && !vm.Workspace.Tab.Columns[23].IsCurrent, "Возврат к первой ноте");
    Check(vm.Workspace!.Current is { Midi: 45, StringIndex: 5, Fret: 5 }, "A2 · шестая струна");
    output.Tick(5, GuitarCapture.Now);
    Check(vm.Workspace.Current is { Midi: 57, StringIndex: 3, Fret: 7 } &&
        vm.Workspace.Fretboard.Rows[3].Cells[7].IsActive && vm.Workspace.Tab.Columns[5].IsCurrent, "A3 · шаг 6");
    Render("studio");
    CheckExportLocations();
    CheckThemes();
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
    CheckDrills();

    vm.Navigate("library");
    vm.Catalog.Scales.First(s => s.Id == "ionian").SelectCommand.Execute().Subscribe();
    vm.TrainCommand.Execute().Subscribe();
    Until(() => vm.IsPractice && vm.Workspace.Request.PositionId == "caged-e", "CAGED");
    vm.SystemIndex = 1;
    Until(() => vm.Workspace.Tab.Notes.Count == 18, "3NPS");
    vm.RootId = "Eb";
    Until(() => vm.Workspace.Tonic == "Eb", "Ми-бемоль мажор");
    vm.PositionIndex = 7;
    Until(() => vm.Workspace.Request.PositionId == "3nps-7", "Седьмая позиция");
    vm.DirectionIndex = 0;
    Until(() => vm.Workspace.Tab.Notes.Count == 36, "3NPS в обе стороны");
    Check(vm.Workspace.Tab.Notes.Skip(15).Take(6).Select(n => n.Fret).SequenceEqual([11, 13, 15, 15, 13, 11]),
        "Разворот на тонкой струне 11–13–15–15–13–11");
    vm.Workspace.Tab.SelectFragment(17, 18);
    vm.Player.Loop = false;
    vm.Player.ModeIndex = 1;
    Start();
    input!.Hit(79, GuitarCapture.Now);
    Check(vm.Player.IsPlaying && vm.Workspace.Tab.CurrentIndex == 18 && vm.Workspace.Current?.Fret == 15,
        "Разбор ждёт повторной атаки на пятнадцатом ладу");
    input.Hit(79, GuitarCapture.Now + .25);
    Check(!vm.Player.IsPlaying && vm.Workspace.Tab.Columns[17].Result == "✓" && vm.Workspace.Tab.Columns[18].Result == "✓",
        "Обе атаки на вершине засчитаны");
    vm.Player.ModeIndex = 0;
    vm.Player.Loop = true;
    vm.DirectionIndex = 1;
    Until(() => vm.Workspace.Tab.Notes.Count == 18, "Возврат к подъёму");
    vm.PositionIndex = 1;
    Until(() => vm.Workspace.Request.PositionId == "3nps-1", "Первая позиция");
    vm.RootId = "A";
    Until(() => vm.Workspace.Tonic == "A", "Ля мажор");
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
    var guitarVolume = playerBar.GetVisualDescendants().OfType<Slider>().Single(s => AutomationProperties.GetName(s) == "Громкость гитары");
    var guitarStart = guitarVolume.TranslatePoint(default, playerBar)!.Value;
    var clickStart = volume.TranslatePoint(default, playerBar)!.Value;
    Check(clickStart.Y == guitarStart.Y && clickStart.X >= guitarStart.X + guitarVolume.Bounds.Width && volume.Bounds.Width > 0,
        "В компактном плеере громкость метронома справа от громкости гитары");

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
    var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
    if (vm.Output.SupportsAsio)
    {
        var devices = settings.GetVisualDescendants().OfType<ComboBox>();
        var outputs = devices.Single(c => AutomationProperties.GetName(c) == "Аудиовыход");
        var pairs = devices.Single(c => AutomationProperties.GetName(c) == "Каналы выхода ASIO");
        Check(outputs.SelectedIndex == 0 && !pairs.IsVisible && output.Selected == null, "Системный выход по умолчанию");
        vm.Input.Delay = 41;
        outputs.SelectedIndex = 1;
        Until(() => !vm.Output.Busy && pairs.IsVisible && pairs.SelectedIndex == 0, "Открытие выходов ASIO");
        pairs.SelectedIndex = 1;
        Check(output.Selected == new AsioOutput("Test ASIO", 1) && vm.Input.Delay == 0 && !vm.Input.UseAsio,
            "Выходы 3–4 без переключения входа, сброс компенсации");
        Render("asio-output");
        var testSound = settings.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Проверить выход");
        output.Plucked.Clear();
        testSound.Command!.Execute(null);
        Until(() => output.Plucked.SequenceEqual([69]) && !vm.Output.Busy, "Пробная нота на выходе ASIO");
        var savedRoute = gateway.ReadAsync((s, ct) => s.Repository.GetUserSettingsAsync(ct), CancellationToken.None);
        Wait(savedRoute);
        var restoredOutput = new TestOutput();
        using var restored = new AudioOutputViewModel(restoredOutput, vm.Input);
        Wait(restored.RestoreAsync(savedRoute.Result.Output));
        Wait(restored.RefreshAsync());
        Check(restoredOutput.Selected == output.Selected && restored.Pair == 1, "Восстановление драйвера и пары ASIO");
        outputs.SelectedIndex = 2;
        Until(() => !vm.Output.Busy && vm.Output.Message.Contains("занят"), "Ошибка драйвера");
        Check(outputs.SelectedIndex == 1 && pairs.SelectedIndex == 1, "Сохранён прежний выход при ошибке драйвера");
        output.DisconnectOutput();
        Check(vm.Output.Message.Contains("отключён"), "Сообщение об отключении выхода");
        outputs.SelectedIndex = 0;
        Check(!pairs.IsVisible && output.Selected == null, "Возврат к системному выходу");
    }
    Check(!settings.GetVisualDescendants().OfType<Slider>().Any(s => AutomationProperties.GetName(s) == "Громкость метронома"),
        "В настройках нет второго регулятора громкости метронома");
    var preview = settings.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Прослушать");
    preview.Command!.Execute(null);
    Until(() => output.PreviewVolume == .95, "Прослушивание метронома с выбранной громкостью");
    Check(output.MusicVolume == .8 && !vm.Player.IsPlaying, "Прослушивание не меняет громкость гитары и не запускает табулатуру");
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
    var savedVolume = gateway.ReadAsync((s, ct) => s.Repository.GetUserSettingsAsync(ct), CancellationToken.None);
    Wait(savedVolume);
    Check(savedVolume.Result.ClickVolume == .95, "Сохранение громкости метронома");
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
    vm.Themes.Single(t => t.Id == "paper").SelectCommand.Execute().Subscribe();
    Render("themes-light");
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
    Check(study.Title == "Грифон · Разбор" && study.Icon != null, "Окно разбора с названием и значком");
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
    output.OutputAvailable = false;
    vm.Player.TogglePlayPause();
    Until(() => vm.Player.Feedback.Contains("Нет звука"), "Недоступный выход в режиме игры в темпе");
    Check(!vm.Input.IsOpen && !vm.Player.IsPlaying, "Без звука не начинается оценка в темпе");
    output.OutputAvailable = true;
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
    output.DisconnectOutput();
    Check(!vm.Player.IsPlaying && vm.BannerText.Contains("Выход отключён"), "Пауза при потере выхода");
    CheckPrograms();
    CheckTriplets();
    CheckRhythmPrograms();
    CheckTempoRamp();
    CheckExperience();
}
finally
{
    window.Close();
    Wait(vm.DisposeAsync().AsTask());
}
