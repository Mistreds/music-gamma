# Грифон · руководство по проекту

«Грифон» — настольный тренажёр гамм, техники, ритма и аккордов. Имена решения,
проектов и пространств имён сохраняют префикс `Gamma`. Начни с [README](README.md)
и [руководства музыканта](docs/trainer.md), чтобы понять сценарий пользователя.
При изменении упражнения сверяй объяснение, гриф, табулатуру, подсветку и звучание.

Общайся с владельцем проекта по-русски. В интерфейсе сохраняй русские подписи
и принятые обозначения нот и ступеней. Имена в коде пиши по-английски.
Перед правками посмотри `git status --short --branch` и изменения нужных файлов.
Сохраняй незавершённую работу пользователя, включая неотслеживаемые файлы.

## Сборка и безопасная проверка

**Не запускай весь набор тестов в рабочем каталоге без изоляции.**
В [FileDatabaseTests.cs](Gamma.Tests/Theory/FileDatabaseTests.cs) тест
`ProjectDatabase_SeedsAndExportsSql` удаляет `Data/gamma.db` вместе с файлами
`-wal` и `-shm`, затем перезаписывает `Data/seed.sql`. Путь определяется по
ближайшему `Gamma.sln` выше тестовой сборки. Одна лишь смена текущей папки не поможет.

Используй .NET 10 SDK. Из корня проекта собери решение и запусти обычные проверки.

```powershell
dotnet build Gamma.sln -c Release
if ($LASTEXITCODE -ne 0) { throw 'Сборка не удалась' }
dotnet test Gamma.Tests/Gamma.Tests.csproj -c Release --no-build --filter "FullyQualifiedName!=Gamma.Tests.Theory.FileDatabaseTests.ProjectDatabase_SeedsAndExportsSql"
```

Для полного прогона после успешной сборки скопируй тестовые файлы и маркер
`Gamma.sln` в новую временную папку без рабочих данных (PowerShell 7.3+).

```powershell
$runDir = [System.IO.Directory]::CreateTempSubdirectory('gamma-tests-')
Copy-Item -LiteralPath 'Gamma.sln' -Destination $runDir -ErrorAction Stop
Copy-Item -LiteralPath 'Gamma.Tests/bin/Release/net10.0' -Destination $runDir -Recurse -ErrorAction Stop
dotnet test (Join-Path $runDir 'net10.0/Gamma.Tests.dll')
```

Приложение запускается через `dotnet run --project Gamma.Desktop/Gamma.Desktop.csproj`.
В дереве решения оно открывает рабочую базу. Для проверки редактирования и экспорта
используй отдельную копию решения. Для новых тестов данных предпочитай `TheorySession.OpenMemoryAsync()`.

### Проверка интерфейса

[Gamma.UiSmoke](tools/Gamma.UiSmoke/Program.cs) запускает Avalonia без видимого окна,
подменяет аудиоустройства и использует базу в памяти. Проект собирается отдельно.

```powershell
dotnet run --project tools/Gamma.UiSmoke/Gamma.UiSmoke.csproj -c Release -- --screenshots
```

Файлы PNG появятся в `tools/Gamma.UiSmoke/bin/Release/net10.0/`. Посмотри нужные
кадры в обычном и компактном окне. Обновляй только соответствующие иллюстрации
в `docs/media/`. Не подменяй анимированные примеры статическими снимками.
Проверки физического входа и выхода ASIO запускаются отдельно. Отмечай в отчёте,
где использованы имитация, синтетическая запись или реальный инструмент.
Подробности есть в [описании проверок](docs/verification.md).

### Локальные данные

[DatabaseLocator](Gamma.Desktop/Services/DatabaseLocator.cs) ищет `Gamma.sln` от каталога
приложения вверх. В дереве решения база и экспорт лежат в `Data/`, даже если EXE
запущен из `artifacts/`. В переносимой версии оба файла лежат рядом с EXE.
Для проверки переносимой версии копируй только EXE в новый временный каталог за пределами проекта.

Сохраняй совместимость JSON в `PracticeRounds` и `RhythmRounds` со старыми записями.
Не включай эти таблицы, `ChordPractice`, параметры `local.*` и личные данные в экспорт.
Для проверки обновления используй искусственную историю и повторное открытие временной базы.
Не добавляй в Git или релиз базу, журналы SQLite, резервные копии и настройки устройств.

## Где вносить изменения

В [Directory.Build.props](Directory.Build.props) заданы C# 14 и проверка nullable-ссылок.
Сохраняй границы проектов и стиль соседних файлов.

| Проект | Ответственность |
| --- | --- |
| `Gamma.Core` | `NoteSpelling`, `Harmony` и `TheoryCalculator` вычисляют ноты, интервалы, позиции и последовательности. Оставляй этот слой независимым от UI, SQLite и аудиоустройств. |
| `Gamma.Data` | EF Core и SQLite. `TheorySession` связывает репозиторий с калькулятором. В приложении обращайся к общей сессии через `TheoryGateway`, который выполняет операции по очереди. |
| `Gamma.Desktop` | Avalonia 12 и ReactiveUI. В `Views` используй типизированные привязки с `x:DataType`, в `ViewModels` держи состояние и команды. `WorkspaceFactory` собирает гриф, табулатуру и теорию. Обновляй интерфейс в UI-потоке. |
| `Gamma.Audio` | `TabScheduler` задаёт ритм, `LiveMixer` смешивает звук, `MiniAudioOutput` выводит его через SoundFlow/miniaudio. Избегай блокировок, ввода-вывода и лишних выделений памяти в `Render`. |
| `Gamma.Tests` | xUnit. Проверяй расчёты и данные в `Theory`, планирование и звук в `Audio`. Сборка тестов не охватывает `Gamma.Desktop`, поэтому при изменениях UI собирай решение целиком. |

## Гаммы и тренировки

- Добавляй **гаммы и уроки** в [TheorySeed.cs](Gamma.Data/Seeding/TheorySeed.cs).
  `Data/seed.sql` — экспорт. Если в базе уже есть гаммы, `DatabaseSeeder` пропускает заполнение.
  Предусмотри обновление существующей базы с сохранением пользовательских правок.
  Проверь ожидаемое число записей в `FileDatabaseTests`.
- Для **нот и ступеней** различай три величины. `SemitoneOffset` задаёт расстояние от тоники
  в полутонах, `PitchClass` цикличен по модулю 12, MIDI учитывает октаву.
  При выборе названия ноты учитывай `RootEntity.UseFlats`. Бери `DegreeLabel` из формулы
  гаммы. Шесть полутонов от тоники дают `#4` в лидийском ладу и `b5` в минорной блюзовой гамме.
- При расчёте **позиций на грифе** учитывай порядок струн. В стандартном строе индекс
  `StringIndex = 0` обозначает тонкую e, а `5` — басовую E. В `PentBoxes` строка 0
  соответствует басовой E. Используй `Fretboard.LowStringToTabIndex`. Лад 0 — открытая струна.
- Для **автоматической табулатуры** передавай `rootId` в `VisibleCellsAsync` и `BuildRunAsync`.
  Сначала применяются общие правки грифа, затем правки для тоники. В каждом направлении
  автоматический проход убирает дубли MIDI. В `Both` последняя нота подъёма повторяется
  первым ударом спуска. Используй `ExercisePlan.InDirection` и для диапазонов между тониками.
  В пользовательской табулатуре сохраняй
  порядок и повторы нот при пересчёте грифа.
- При изменении **ритма** учти, что плеер передаёт последовательность MIDI без длительностей
  отдельных шагов. В `TabScheduler` один шаг равен восьмой. При 120 BPM это 250 мс.
  Проверь метроном, паузу, продолжение, повтор и подсветку активной ноты.

Для быстрой проверки на исходных данных выбери ля-минорную пентатонику, позицию 1.
Ожидаемые ноты — A, C, D, E, G. На басовой E должны быть лады 5 и 8.
В обе стороны получится 24 восьмых. На шагах 12 и 13 проверь 8-й лад первой струны.
Затем смени тонику и проверь, что старая подсветка исчезла.

## Программы, звук и профиль

- **Содержание.** Упражнения определены в [TechniqueDrill](Gamma.Core/Training/TechniqueDrill.cs),
  программы — в [TrainingProgram](Gamma.Core/Training/TrainingProgram.cs). Сохранённые результаты
  ссылаются на идентификатор программы, индекс задания, тонику и вид пентатоники.
  Изменяя порядок, продумай перенос истории. Разделяй прогресс режимов и тоник.
- **Автопереход.** За гаммы и технику отвечает `WorkoutViewModel`, за ритмику —
  `RhythmViewModel.Programs`. Проверь успешное задание, повтор после ошибки, пропуск,
  отмену отсчёта и выход из раздела. Отложенная задача не должна запускать звук после выхода.
- **Ритм.** `RhythmPlan` задаёт четыре или шесть делений доли. Проверяй рисунок,
  соответствие стрелок и длительностей, пример в `RhythmScheduler` и оценку в `RhythmJudge`.
  В программе один такт отсчёта и четыре такта игры. Пятый такт не должен звучать или оцениваться.
  Для четвертных триолей в 3/4 проверь переход тройки через тактовую черту.
- **Ускорение.** В `TabScheduler` такт 4/4 содержит восемь шагов. Отсчёт и паузы
  не приближают прибавку. Повтор начинается с нового такта. Сверяй реальный BPM каждого
  `PlaybackPulse`, подсветку, длительность и оценку на границе темпов.
- **Аудио.** Системные устройства используют SoundFlow, ASIO в Windows — NAudio.
  При совпадении драйверов входа и выхода используется общий `AsioStream`.
  Проверяй выбор канала, сброс компенсации задержки, разрыв потока и освобождение устройства.
- **Опыт.** За оценку попытки отвечает `PracticeRating`. В [MusicianExperience](Gamma.Core/Training/MusicianExperience.cs)
  хранится логика уровней, званий и списаний. Проверяй границы времени через фиксированные
  `DateTimeOffset` без изменения системных часов. Первое списание происходит через 72 часа.
  Просмотр профиля не считается игрой. Не списывай опыт за время до `local.xpTrackingSince`.
  При снижении уровня сохраняй звёзды, рекорды, пройденные этапы и награды.

## Сборка переносимой версии Windows x64

Из корня проверенного коммита собери приложение в отдельный каталог. Значение
`$version` должно соответствовать выпускаемому тегу без начальной буквы `v`.

```powershell
$version = '1.0.0'
$out = "artifacts/v$version-win-x64"
dotnet publish Gamma.Desktop/Gamma.Desktop.csproj -c Release -r win-x64 --self-contained true `
  -p:Version=$version -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=None -o $out
if ($LASTEXITCODE -ne 0) { throw 'Публикация не удалась' }
Get-FileHash -LiteralPath (Join-Path $out 'Gamma.Desktop.exe') -Algorithm SHA256
```

Для запроса на выпуск проверь запуск одного EXE в пустой папке и создание локальной базы.
Выпускай из того же коммита, который прошёл проверки. Убедись, что тег указывает
на него, а SHA-256 опубликованного EXE совпадает с локальным. В README используется
постоянная ссылка на файл с именем `Gamma.Desktop.exe` в последнем стабильном релизе.

## Подходящие навыки

Это внешние справочные материалы. Используй их по задаче, если они доступны.
Для сверки музыкальных примеров PyTheory можно запускать отдельно от приложения.

| Задача | Навык |
| --- | --- |
| Сверить формулу гаммы, лад и интервалы | [scales-modes-and-tunings-with-pytheory](https://github.com/kennethreitz/pytheory-skill/blob/main/plugins/composing-with-pytheory/skills/scales-modes-and-tunings-with-pytheory/SKILL.md) |
| Проверить аппликатуру, строй и схему грифа | [playing-guitar-with-pytheory](https://github.com/kennethreitz/pytheory-skill/blob/main/plugins/composing-with-pytheory/skills/playing-guitar-with-pytheory/SKILL.md) |
| Изменить привязки и команды ReactiveUI | [avalonia-mvvm](https://github.com/linuxdevel/Avalonia-skills/blob/main/skills/avalonia/avalonia-mvvm/SKILL.md) |
| Проверить запросы репозитория и работу с DbContext | [optimizing-ef-core-queries](https://github.com/dotnet/skills/blob/main/plugins/dotnet-data/skills/optimizing-ef-core-queries/SKILL.md) |
| Добавить параметризованные тесты для разных тоник и позиций | [csharp-xunit](https://github.com/github/awesome-copilot/blob/main/skills/csharp-xunit/SKILL.md) |
| Найти лишние выделения памяти при обработке аудио | [analyzing-dotnet-performance](https://github.com/dotnet/skills/blob/main/plugins/dotnet-diag/skills/analyzing-dotnet-performance/SKILL.md) |
