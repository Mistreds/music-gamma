# Gamma

Gamma — настольный помощник по музыкальной теории и тренажёр гамм для гитариста.
Музыкант выбирает тонику, гамму и позицию, изучает ноты и ступени на грифе,
затем играет по табулатуре в своём темпе с метрономом и повтором.
При изменении упражнения сверяй объяснение, гриф, табулатуру, подсветку и звучание.

Общайся с владельцем проекта по-русски. В интерфейсе сохраняй русские подписи
и принятые обозначения нот и ступеней. Имена в коде пиши по-английски.

## Сборка и безопасная проверка

**Не запускай весь набор тестов в рабочем каталоге без изоляции.**
В [FileDatabaseTests.cs](Gamma.Tests/Theory/FileDatabaseTests.cs) тест
`ProjectDatabase_SeedsAndExportsSql` удаляет `Data/gamma.db` вместе с файлами
`-wal` и `-shm`, затем перезаписывает `Data/seed.sql`. Путь определяется по
ближайшему `Gamma.sln` выше тестовой сборки. Одна лишь смена текущей папки не поможет.

Используй .NET 10 SDK. Из корня проекта собери решение и запусти обычные проверки.

```powershell
dotnet build Gamma.sln -c Release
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
  Сначала применяются общие правки грифа, затем правки для тоники. Автоматический проход убирает
  дубли MIDI и в режиме `Both` играет вершину один раз. В пользовательской табулатуре сохраняй
  порядок и повторы нот при пересчёте грифа.
- При изменении **ритма** учти, что плеер передаёт последовательность MIDI без длительностей
  отдельных шагов. В `TabScheduler` один шаг равен восьмой. При 120 BPM это 250 мс.
  Проверь метроном, паузу, продолжение, повтор и подсветку активной ноты.

Для быстрой проверки на исходных данных выбери ля-минорную пентатонику, позицию 1.
Ожидаемые ноты — A, C, D, E, G. На басовой E должны быть лады 5 и 8.
Включи проход вверх и вниз, затем смени тонику и проверь, что старая подсветка исчезла.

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
