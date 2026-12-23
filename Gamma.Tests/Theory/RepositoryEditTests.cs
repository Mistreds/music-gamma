using Gamma.Core.Theory;
using Gamma.Data;

namespace Gamma.Tests.Theory;

public sealed class RepositoryEditTests
{
    [Fact]
    public async Task FretOverride_RoundTrips()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var created = await session.Repository.UpsertFretOverrideAsync(new FretOverrideWrite(
            null,
            "minor-pentatonic",
            "1",
            "A",
            5,
            7,
            null,
            false,
            1,
            false));

        Assert.Equal(7, created.Fret);
        Assert.False(created.IsEnabled);
        Assert.Equal(1, created.Finger);
        Assert.Equal("A", created.RootId);
        Assert.Equal(5, created.StringIndex);

        var updated = await session.Repository.UpsertFretOverrideAsync(new FretOverrideWrite(
            created.Id,
            "minor-pentatonic",
            "1",
            "A",
            5,
            6,
            null,
            true,
            2,
            true));

        var read = await session.Repository.GetFretOverridesAsync("minor-pentatonic", "1", "A");
        var stored = Assert.Single(read);
        Assert.Equal(updated.Id, stored.Id);
        Assert.Equal(6, stored.Fret);
        Assert.True(stored.IsEnabled);
        Assert.Equal(2, stored.Finger);
        Assert.True(stored.Accent);
    }

    [Fact]
    public async Task CustomTabStep_RoundTrips()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var saved = await session.Repository.SaveCustomTabAsync(new CustomTabWrite(
            "minor-pentatonic",
            "2",
            "A",
            [
                new CustomTabStepWrite(0, 5, 5, "8"),
                new CustomTabStepWrite(1, 5, 8, "8"),
            ]));

        var edited = await session.Repository.UpdateCustomTabStepAsync(saved.Steps[0].Id, 4, 7, "4");
        Assert.Equal(4, edited.StringIndex);
        Assert.Equal(7, edited.Fret);
        Assert.Equal("4", edited.Duration);

        var read = await session.Repository.GetCustomTabAsync("minor-pentatonic", "2", "A");
        Assert.NotNull(read);
        Assert.Equal(2, read.Steps.Count);
        Assert.Equal(7, read.Steps[0].Fret);
        Assert.Equal(4, read.Steps[0].StringIndex);
        Assert.Equal(8, read.Steps[1].Fret);
        Assert.Equal("8", read.Steps[1].Duration);
    }

    [Fact]
    public async Task ScaleDegreeAndText_RoundTrip()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var scale = await session.Repository.GetScaleAsync("dorian");
        await session.Repository.UpdateScaleTextAsync(
            "dorian",
            new ScaleTextUpdate(
                "Дорийский (правка)",
                scale.NameEn,
                "Минор со светлой 6, правка в БД.",
                scale.GuitarUse,
                scale.Source,
                scale.RelativeHintTemplate));
        await session.Repository.UpdateScaleStepAsync("dorian", 2, 3, "m3");

        var updated = await session.Repository.GetScaleAsync("dorian");
        Assert.Equal("Дорийский (правка)", updated.NameRu);
        Assert.Equal("Минор со светлой 6, правка в БД.", updated.Character);
        Assert.Equal("m3", updated.Steps[2].DegreeLabel);
        Assert.Equal(3, updated.Steps[2].SemitoneOffset);

        var formula = updated.Steps.Select(step => new ScaleStepWrite(step.SemitoneOffset, step.DegreeLabel)).ToArray();
        formula[2] = new ScaleStepWrite(4, "3");
        await session.Repository.ReplaceScaleStepsAsync("dorian", formula);

        var replaced = await session.Repository.GetScaleAsync("dorian");
        Assert.Equal(4, replaced.Steps[2].SemitoneOffset);
        Assert.Equal("3", replaced.Steps[2].DegreeLabel);
        Assert.Equal(7, replaced.Steps.Count);
    }

    [Fact]
    public async Task LessonAndUserSettings_RoundTrip()
    {
        await using var session = await TheorySession.OpenMemoryAsync();
        var settings = await session.Repository.GetUserSettingsAsync();
        Assert.Equal("studio", settings.ThemeId);
        Assert.Equal(80, settings.Bpm);
        Assert.True(settings.Loop);
        Assert.False(settings.Metronome);
        Assert.False(settings.MetronomeEighths);
        Assert.Equal(0, settings.PauseBars);
        Assert.Empty(settings.Chords);
        Assert.Equal(0.8, settings.MusicVolume);
        Assert.Equal(0.75, settings.ClickVolume);
        Assert.Equal(["click"], settings.ClickSounds);

        await session.Repository.UpdateLessonAsync("intervals", "Интервалы (правка)", "Полутон — один лад. Правка.");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Theme, "ocean");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Bpm, "96");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.MetronomeEighths, "true");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.ClickVolume, "0.92");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.PauseBars, "2");
        await session.Repository.UpdateUserSettingAsync(UserSettingKeys.Chords, """{"Symbols":["Am","F"]}""");

        var lesson = await session.Repository.GetLessonAsync("intervals");
        var updated = await session.Repository.GetUserSettingsAsync();
        Assert.Equal("Интервалы (правка)", lesson.Title);
        Assert.Equal("Полутон — один лад. Правка.", lesson.Body);
        Assert.Equal("ocean", updated.ThemeId);
        Assert.Equal(96, updated.Bpm);
        Assert.True(updated.MetronomeEighths);
        Assert.Equal(0.92, updated.ClickVolume);
        Assert.Equal(0.8, updated.MusicVolume);
        Assert.Equal(2, updated.PauseBars);
        Assert.Equal("""{"Symbols":["Am","F"]}""", updated.Chords);
    }
}
