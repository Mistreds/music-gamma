-- GAMMA theory seed. Generated from the live SQLite database.
PRAGMA foreign_keys = OFF;
BEGIN;
DROP TABLE IF EXISTS "UserSettings";
DROP TABLE IF EXISTS "IntervalNames";
DROP TABLE IF EXISTS "TheoryLessons";
DROP TABLE IF EXISTS "CustomTabSteps";
DROP TABLE IF EXISTS "CustomTabSequences";
DROP TABLE IF EXISTS "CustomPositionOverrides";
DROP TABLE IF EXISTS "PositionBoxCells";
DROP TABLE IF EXISTS "Positions";
DROP TABLE IF EXISTS "ScaleAliases";
DROP TABLE IF EXISTS "ScaleSteps";
DROP TABLE IF EXISTS "Scales";
DROP TABLE IF EXISTS "ScaleCategories";
DROP TABLE IF EXISTS "Roots";
DROP TABLE IF EXISTS "GuitarStrings";
DROP TABLE IF EXISTS "Tunings";
CREATE TABLE "IntervalNames" (
    "SemitoneOffset" INTEGER NOT NULL CONSTRAINT "PK_IntervalNames" PRIMARY KEY,
    "Name" TEXT NOT NULL
);


CREATE TABLE "Positions" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Positions" PRIMARY KEY,
    "NameRu" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    "BoxIndex" INTEGER NULL
);


CREATE TABLE "Roots" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Roots" PRIMARY KEY,
    "PitchClass" INTEGER NOT NULL,
    "UseFlats" INTEGER NOT NULL,
    "SortOrder" INTEGER NOT NULL
);


CREATE TABLE "ScaleCategories" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_ScaleCategories" PRIMARY KEY,
    "NameRu" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);


CREATE TABLE "TheoryLessons" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_TheoryLessons" PRIMARY KEY,
    "Title" TEXT NOT NULL,
    "Body" TEXT NOT NULL,
    "SortOrder" INTEGER NOT NULL
);


CREATE TABLE "Tunings" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Tunings" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "FretCount" INTEGER NOT NULL,
    "InlayFrets" TEXT NOT NULL,
    "IsDefault" INTEGER NOT NULL
);


CREATE TABLE "UserSettings" (
    "Key" TEXT NOT NULL CONSTRAINT "PK_UserSettings" PRIMARY KEY,
    "Value" TEXT NOT NULL
);


CREATE TABLE "PositionBoxCells" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_PositionBoxCells" PRIMARY KEY AUTOINCREMENT,
    "PositionId" TEXT NOT NULL,
    "LowStringIndex" INTEGER NOT NULL,
    "StringIndex" INTEGER NOT NULL,
    "FretOffset" INTEGER NOT NULL,
    "SortOrder" INTEGER NOT NULL,
    CONSTRAINT "FK_PositionBoxCells_Positions_PositionId" FOREIGN KEY ("PositionId") REFERENCES "Positions" ("Id") ON DELETE CASCADE
);


CREATE TABLE "Scales" (
    "Id" TEXT NOT NULL CONSTRAINT "PK_Scales" PRIMARY KEY,
    "CategoryId" TEXT NOT NULL,
    "NameRu" TEXT NOT NULL,
    "NameEn" TEXT NOT NULL,
    "Character" TEXT NOT NULL,
    "GuitarUse" TEXT NOT NULL,
    "Source" TEXT NOT NULL,
    "RelativeHintTemplate" TEXT NULL,
    "RelativePcOffset" INTEGER NULL,
    "SortOrder" INTEGER NOT NULL,
    CONSTRAINT "FK_Scales_ScaleCategories_CategoryId" FOREIGN KEY ("CategoryId") REFERENCES "ScaleCategories" ("Id") ON DELETE RESTRICT
);


CREATE TABLE "GuitarStrings" (
    "TuningId" TEXT NOT NULL,
    "StringIndex" INTEGER NOT NULL,
    "StringId" TEXT NOT NULL,
    "Name" TEXT NOT NULL,
    "Midi" INTEGER NOT NULL,
    CONSTRAINT "PK_GuitarStrings" PRIMARY KEY ("TuningId", "StringIndex"),
    CONSTRAINT "FK_GuitarStrings_Tunings_TuningId" FOREIGN KEY ("TuningId") REFERENCES "Tunings" ("Id") ON DELETE CASCADE
);


CREATE TABLE "CustomPositionOverrides" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomPositionOverrides" PRIMARY KEY AUTOINCREMENT,
    "ScaleId" TEXT NOT NULL,
    "PositionId" TEXT NOT NULL,
    "RootId" TEXT NULL,
    "StringIndex" INTEGER NOT NULL,
    "Fret" INTEGER NULL,
    "FretOffset" INTEGER NULL,
    "IsEnabled" INTEGER NOT NULL,
    "Finger" INTEGER NULL,
    "LegacyLimit" INTEGER NULL,
    "Accent" INTEGER NOT NULL DEFAULT 0,
    CONSTRAINT "FK_CustomPositionOverrides_Positions_PositionId" FOREIGN KEY ("PositionId") REFERENCES "Positions" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_CustomPositionOverrides_Roots_RootId" FOREIGN KEY ("RootId") REFERENCES "Roots" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_CustomPositionOverrides_Scales_ScaleId" FOREIGN KEY ("ScaleId") REFERENCES "Scales" ("Id") ON DELETE RESTRICT
);


CREATE TABLE "CustomTabSequences" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomTabSequences" PRIMARY KEY AUTOINCREMENT,
    "ScaleId" TEXT NOT NULL,
    "PositionId" TEXT NOT NULL,
    "RootId" TEXT NULL,
    CONSTRAINT "FK_CustomTabSequences_Positions_PositionId" FOREIGN KEY ("PositionId") REFERENCES "Positions" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_CustomTabSequences_Roots_RootId" FOREIGN KEY ("RootId") REFERENCES "Roots" ("Id") ON DELETE RESTRICT,
    CONSTRAINT "FK_CustomTabSequences_Scales_ScaleId" FOREIGN KEY ("ScaleId") REFERENCES "Scales" ("Id") ON DELETE RESTRICT
);


CREATE TABLE "ScaleAliases" (
    "Alias" TEXT NOT NULL CONSTRAINT "PK_ScaleAliases" PRIMARY KEY,
    "ScaleId" TEXT NOT NULL,
    CONSTRAINT "FK_ScaleAliases_Scales_ScaleId" FOREIGN KEY ("ScaleId") REFERENCES "Scales" ("Id") ON DELETE CASCADE
);


CREATE TABLE "ScaleSteps" (
    "ScaleId" TEXT NOT NULL,
    "StepOrder" INTEGER NOT NULL,
    "SemitoneOffset" INTEGER NOT NULL,
    "DegreeLabel" TEXT NOT NULL,
    CONSTRAINT "PK_ScaleSteps" PRIMARY KEY ("ScaleId", "StepOrder"),
    CONSTRAINT "FK_ScaleSteps_Scales_ScaleId" FOREIGN KEY ("ScaleId") REFERENCES "Scales" ("Id") ON DELETE CASCADE
);


CREATE TABLE "CustomTabSteps" (
    "Id" INTEGER NOT NULL CONSTRAINT "PK_CustomTabSteps" PRIMARY KEY AUTOINCREMENT,
    "SequenceId" INTEGER NOT NULL,
    "StepOrder" INTEGER NOT NULL,
    "StringIndex" INTEGER NOT NULL,
    "Fret" INTEGER NOT NULL,
    "Finger" INTEGER NULL,
    "Duration" TEXT NULL,
    CONSTRAINT "FK_CustomTabSteps_CustomTabSequences_SequenceId" FOREIGN KEY ("SequenceId") REFERENCES "CustomTabSequences" ("Id") ON DELETE CASCADE
);


CREATE INDEX "IX_CustomPositionOverrides_PositionId" ON "CustomPositionOverrides" ("PositionId");


CREATE INDEX "IX_CustomPositionOverrides_RootId" ON "CustomPositionOverrides" ("RootId");


CREATE INDEX "IX_CustomPositionOverrides_ScaleId" ON "CustomPositionOverrides" ("ScaleId");


CREATE INDEX "IX_CustomTabSequences_PositionId" ON "CustomTabSequences" ("PositionId");


CREATE INDEX "IX_CustomTabSequences_RootId" ON "CustomTabSequences" ("RootId");


CREATE INDEX "IX_CustomTabSequences_ScaleId" ON "CustomTabSequences" ("ScaleId");


CREATE INDEX "IX_CustomTabSteps_SequenceId" ON "CustomTabSteps" ("SequenceId");


CREATE INDEX "IX_PositionBoxCells_PositionId" ON "PositionBoxCells" ("PositionId");


CREATE INDEX "IX_ScaleAliases_ScaleId" ON "ScaleAliases" ("ScaleId");


CREATE INDEX "IX_Scales_CategoryId" ON "Scales" ("CategoryId");
CREATE UNIQUE INDEX IF NOT EXISTS "UX_CustomTabSequences_Key" ON "CustomTabSequences" ("ScaleId", "PositionId", IFNULL("RootId", ''));
INSERT INTO "Tunings" ("Id", "Name", "FretCount", "InlayFrets", "IsDefault") VALUES ('standard', 'Standard', 24, '3,5,7,9,12,15,17,19,21,24', 1);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 0, 'e', '1 (e)', 64);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 1, 'B', '2 (B)', 59);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 2, 'G', '3 (G)', 55);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 3, 'D', '4 (D)', 50);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 4, 'A', '5 (A)', 45);
INSERT INTO "GuitarStrings" ("TuningId", "StringIndex", "StringId", "Name", "Midi") VALUES ('standard', 5, 'E', '6 (E)', 40);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('C', 0, 0, 0);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('C#', 1, 0, 1);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('Db', 1, 1, 2);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('D', 2, 0, 3);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('Eb', 3, 1, 4);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('E', 4, 0, 5);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('F', 5, 1, 6);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('F#', 6, 0, 7);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('Gb', 6, 1, 8);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('G', 7, 0, 9);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('Ab', 8, 1, 10);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('A', 9, 0, 11);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('Bb', 10, 1, 12);
INSERT INTO "Roots" ("Id", "PitchClass", "UseFlats", "SortOrder") VALUES ('B', 11, 0, 13);
INSERT INTO "ScaleCategories" ("Id", "NameRu", "SortOrder") VALUES ('pentatonic', 'Пентатоника', 0);
INSERT INTO "ScaleCategories" ("Id", "NameRu", "SortOrder") VALUES ('mode', 'Лады', 1);
INSERT INTO "ScaleCategories" ("Id", "NameRu", "SortOrder") VALUES ('scale', 'Гаммы', 2);
INSERT INTO "ScaleCategories" ("Id", "NameRu", "SortOrder") VALUES ('symmetric', 'Симметричные', 3);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('minor-pentatonic', 'pentatonic', 'Минорная пентатоника', 'Minor pentatonic', 'Пять нот без полутонов: 1 b3 4 5 b7. Домашняя гамма рока и блюза.', 'Риффы и соло поверх минора и доминанты с той же тоникой (Am, A7). Пять боксов CAGED.', 'Wikipedia · Pentatonic scale; jazzguitar.be', 'Относительная мажорная пентатоника — {note} (те же ноты, тоника на b3).', 3, 0);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('major-pentatonic', 'pentatonic', 'Мажорная пентатоника', 'Major pentatonic', 'Мажор без 4 и 7: 1 2 3 5 6. Те же ноты, что у относительной минорной пентатоники.', 'Кантри, классический рок, мажорные темы. C major pent = A minor pent.', 'Wikipedia · Pentatonic scale', 'Относительная минорная пентатоника — {note} (те же ноты, тоника на 6).', -3, 1);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('egyptian', 'pentatonic', 'Египетская / suspended', 'Suspended pentatonic', 'Второй лад мажорной пентатоники: 1 2 4 5 b7. Нет терции — звук «подвешенный».', 'Открытые риффы, саспенд-гармония, фолк и модальный рок.', 'Wikipedia · Pentatonic scale (modes)', NULL, NULL, 2);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('man-gong', 'pentatonic', 'Man Gong / blues minor pent', 'Blues minor pentatonic', 'Третий лад мажорной пентатоники: 1 b3 4 b6 b7.', 'Тёмный пентатонический цвет, японские/блюзовые окраски без классической квинты как опоры.', 'Wikipedia · Pentatonic scale (modes)', NULL, NULL, 3);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('ritusen', 'pentatonic', 'Ritsusen / yo', 'Ritsusen (yo) pentatonic', 'Четвёртый лад мажорной пентатоники: 1 2 4 5 6. Японский yo / «blues major».', 'Модальные темы, фолк, отсутствие терции даёт нейтральный лад.', 'Wikipedia · Pentatonic scale (modes)', NULL, NULL, 4);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('blues-minor', 'scale', 'Блюзовая (минорная)', 'Minor blues (hexatonic)', 'Минорная пентатоника плюс blue note b5/#4. Шесть звуков, не пять.', 'Блюз, рок, джаз поверх I7–IV7–V7. b5 — проходящая, не точка опоры.', 'Wikipedia · Blues scale; Open Music Theory', 'Родственная мажорная блюзовая гамма — {note}.', 3, 5);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('blues-major', 'scale', 'Блюзовая мажорная', 'Major blues', 'Мажорная пентатоника плюс b3 между 2 и 3.', 'Мажорный блюз и кантри-рок: «синяя» терция гнётся к большой.', 'Wikipedia · Blues scale (Greenblatt)', 'Родственная минорная блюзовая гамма — {note}.', -3, 6);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('ionian', 'mode', 'Ионийский (мажор)', 'Ionian (major)', 'Натуральный мажор: 1 2 3 4 5 6 7. Устойчивая тоника с большим 3 и 7.', 'Поп, классика, светлые темы. На гитаре — пять CAGED-форм и 3NPS.', 'Wikipedia · Mode (music)', 'Относительный минор (эолийский) — {note}.', 9, 7);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('dorian', 'mode', 'Дорийский', 'Dorian', 'Минор со светлой 6: 1 2 b3 4 5 6 b7.', 'Santana, фанк, модальный рок. Работает, когда в риффе есть натуральная 6.', 'Wikipedia · Mode (music)', 'Как натуральный минор, но с натуральной 6. Родственен миксолидийскому на IV.', NULL, 8);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('phrygian', 'mode', 'Фригийский', 'Phrygian', 'Минор с b2: 1 b2 b3 4 5 b6 b7. Испанский / тёмный.', 'Метал, фламенко-окраски, риффы с полутоном к тонике.', 'Wikipedia · Mode (music)', NULL, NULL, 9);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('lydian', 'mode', 'Лидийский', 'Lydian', 'Мажор с #4: 1 2 3 #4 5 6 7. Парящий, «киношный».', 'Саундтреки, прог, светлый цвет без доминантового тяготения 4→3.', 'Wikipedia · Mode (music)', NULL, NULL, 10);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('mixolydian', 'mode', 'Миксолидийский', 'Mixolydian', 'Мажор с b7: 1 2 3 4 5 6 b7. Главный «роковый мажор».', 'I–bVII–IV, блюз-рок, AC/DC-тип риффов. Не путать с минорной пентатоникой.', 'Wikipedia · Mode (music)', 'Мажор с b7. Это V лад мажора: {note} Ionian.', -7, 11);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('aeolian', 'mode', 'Эолийский (натуральный минор)', 'Aeolian (natural minor)', 'Натуральный минор: 1 2 b3 4 5 b6 b7.', 'Хард-рок и метал (i–bVI–bVII). Относительный минор мажора на VI ступени.', 'Wikipedia · Mode (music)', 'Относительный мажор (ионийский) — {note}.', 3, 12);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('locrian', 'mode', 'Локрийский', 'Locrian', '1 b2 b3 4 b5 b6 b7. Уменьшённая тоника — почти не используется как «дом».', 'Редко как тональный центр; иногда поверх m7b5. Не стартовая гамма для рока.', 'Wikipedia · Mode (music)', NULL, NULL, 13);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('natural-minor', 'scale', 'Натуральный минор', 'Natural minor', 'Те же ступени, что у эолийского лада: 1 2 b3 4 5 b6 b7. Отдельное имя для урока гамм.', 'Минорные тональности без вводного тона. На грифе совпадает с Aeolian.', 'Wikipedia · Minor scale; musictheory.net lesson 22', 'Относительный мажор (ионийский) — {note}.', 3, 14);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('harmonic-minor', 'scale', 'Гармонический минор', 'Harmonic minor', 'Минор с вводным 7: 1 2 b3 4 5 b6 7. Увеличенная секунда b6–7.', 'Метал, неоклассика, каденции V–i в миноре.', 'Standard pitch-class formula (harmonic minor)', NULL, NULL, 15);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('melodic-minor', 'scale', 'Мелодический минор (восх.)', 'Melodic minor (ascending)', 'Минор с 6 и 7: 1 2 b3 4 5 6 7. Джазовая «мелодика».', 'Джаз и фьюжн; в классике вниз часто играют натуральный минор.', 'Standard pitch-class formula (jazz melodic minor)', NULL, NULL, 16);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('whole-tone', 'symmetric', 'Целотонная', 'Whole tone', 'Только целые тоны. Две транспозиции на весь гриф.', 'Доминанты с #5/b5, импрессионизм, «плавающий» переход.', 'Standard hexatonic whole-tone set', NULL, NULL, 17);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('diminished-wh', 'symmetric', 'Уменьшённая WH', 'Octatonic WH', 'Чередование тон–полутон. Восемь звуков.', 'Джаз, металл, уменьшённые проходы к доминанте.', 'Octatonic collection (WH)', NULL, NULL, 18);
INSERT INTO "Scales" ("Id", "CategoryId", "NameRu", "NameEn", "Character", "GuitarUse", "Source", "RelativeHintTemplate", "RelativePcOffset", "SortOrder") VALUES ('diminished-hw', 'symmetric', 'Уменьшённая HW', 'Octatonic HW', 'Чередование полутон–тон. Не то же самое, что WH: это лад для доминанты 7b9.', 'Джаз/фьюжн поверх 7b9. WH — на dim7, HW — на доминанте.', 'Octatonic collection (HW); Open Music Theory', NULL, NULL, 19);
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('aeolian', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 3, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-major', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 1, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 2, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 3, 6, 'b5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('blues-minor', 5, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 1, 1, 'b2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 3, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 4, 6, '#4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 5, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 6, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-hw', 7, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 4, 6, 'b5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 6, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('diminished-wh', 7, 11, '7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('dorian', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('egyptian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('egyptian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('egyptian', 2, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('egyptian', 3, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('egyptian', 4, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('harmonic-minor', 6, 11, '7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 2, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ionian', 6, 11, '7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 1, 1, 'b2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 4, 6, 'b5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('locrian', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 2, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 3, 6, '#4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('lydian', 6, 11, '7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('major-pentatonic', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('major-pentatonic', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('major-pentatonic', 2, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('major-pentatonic', 3, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('major-pentatonic', 4, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('man-gong', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('man-gong', 1, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('man-gong', 2, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('man-gong', 3, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('man-gong', 4, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('melodic-minor', 6, 11, '7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('minor-pentatonic', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('minor-pentatonic', 1, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('minor-pentatonic', 2, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('minor-pentatonic', 3, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('minor-pentatonic', 4, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 2, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 5, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('mixolydian', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('natural-minor', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 1, 1, 'b2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 2, 3, 'b3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 3, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 4, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 5, 8, 'b6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('phrygian', 6, 10, 'b7');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ritusen', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ritusen', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ritusen', 2, 5, '4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ritusen', 3, 7, '5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('ritusen', 4, 9, '6');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 0, 0, '1');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 1, 2, '2');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 2, 4, '3');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 3, 6, '#4');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 4, 8, '#5');
INSERT INTO "ScaleSteps" ("ScaleId", "StepOrder", "SemitoneOffset", "DegreeLabel") VALUES ('whole-tone', 5, 10, 'b7');
INSERT INTO "ScaleAliases" ("Alias", "ScaleId") VALUES ('blues', 'blues-minor');
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('neck', 'Весь гриф', 0, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('1', 'Позиция 1', 1, 0);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('2', 'Позиция 2', 2, 1);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3', 'Позиция 3', 3, 2);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('4', 'Позиция 4', 4, 3);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('5', 'Позиция 5', 5, 4);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-e', 'CAGED · E', 6, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-d', 'CAGED · D', 7, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-c', 'CAGED · C', 8, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-a', 'CAGED · A', 9, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-g', 'CAGED · G', 10, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-1', '3NPS · 1', 11, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-2', '3NPS · 2', 12, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-3', '3NPS · 3', 13, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-4', '3NPS · 4', 14, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-5', '3NPS · 5', 15, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-6', '3NPS · 6', 16, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-7', '3NPS · 7', 17, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('1@12', 'Позиция 1 · +12', 18, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('2@12', 'Позиция 2 · +12', 19, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3@12', 'Позиция 3 · +12', 20, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('4@12', 'Позиция 4 · +12', 21, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('5@12', 'Позиция 5 · +12', 22, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-e@12', 'CAGED · E · +12', 23, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-d@12', 'CAGED · D · +12', 24, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-c@12', 'CAGED · C · +12', 25, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-a@12', 'CAGED · A · +12', 26, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('caged-g@12', 'CAGED · G · +12', 27, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-1@12', '3NPS · 1 · +12', 28, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-2@12', '3NPS · 2 · +12', 29, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-3@12', '3NPS · 3 · +12', 30, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-4@12', '3NPS · 4 · +12', 31, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-5@12', '3NPS · 5 · +12', 32, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-6@12', '3NPS · 6 · +12', 33, NULL);
INSERT INTO "Positions" ("Id", "NameRu", "SortOrder", "BoxIndex") VALUES ('3nps-7@12', '3NPS · 7 · +12', 34, NULL);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (1, '1', 0, 5, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (2, '1', 0, 5, 3, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (3, '1', 1, 4, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (4, '1', 1, 4, 2, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (5, '1', 2, 3, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (6, '1', 2, 3, 2, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (7, '1', 3, 2, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (8, '1', 3, 2, 2, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (9, '1', 4, 1, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (10, '1', 4, 1, 3, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (11, '1', 5, 0, 0, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (12, '1', 5, 0, 3, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (13, '2', 0, 5, 3, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (14, '2', 0, 5, 5, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (15, '2', 1, 4, 2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (16, '2', 1, 4, 5, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (17, '2', 2, 3, 2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (18, '2', 2, 3, 5, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (19, '2', 3, 2, 2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (20, '2', 3, 2, 4, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (21, '2', 4, 1, 3, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (22, '2', 4, 1, 5, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (23, '2', 5, 0, 3, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (24, '2', 5, 0, 5, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (25, '3', 0, 5, 5, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (26, '3', 0, 5, 7, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (27, '3', 1, 4, 5, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (28, '3', 1, 4, 7, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (29, '3', 2, 3, 5, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (30, '3', 2, 3, 7, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (31, '3', 3, 2, 4, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (32, '3', 3, 2, 7, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (33, '3', 4, 1, 5, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (34, '3', 4, 1, 8, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (35, '3', 5, 0, 5, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (36, '3', 5, 0, 7, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (37, '4', 0, 5, 7, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (38, '4', 0, 5, 10, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (39, '4', 1, 4, 7, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (40, '4', 1, 4, 10, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (41, '4', 2, 3, 7, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (42, '4', 2, 3, 9, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (43, '4', 3, 2, 7, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (44, '4', 3, 2, 9, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (45, '4', 4, 1, 8, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (46, '4', 4, 1, 10, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (47, '4', 5, 0, 7, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (48, '4', 5, 0, 10, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (49, '5', 0, 5, -2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (50, '5', 0, 5, 0, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (51, '5', 1, 4, -2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (52, '5', 1, 4, 0, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (53, '5', 2, 3, -3, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (54, '5', 2, 3, 0, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (55, '5', 3, 2, -3, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (56, '5', 3, 2, 0, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (57, '5', 4, 1, -2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (58, '5', 4, 1, 0, 1);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (59, '5', 5, 0, -2, 0);
INSERT INTO "PositionBoxCells" ("Id", "PositionId", "LowStringIndex", "StringIndex", "FretOffset", "SortOrder") VALUES (60, '5', 5, 0, 0, 1);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('intervals', 'Интервалы', 'Полутон — один лад. Тон — два лада. Ступени от тоники: 1 (унисон), b3 (малая терция, 3 полутона), 3 (большая, 4), 4 (5), 5 (7), b7 (10). На гитаре удобно считать по одной струне: 1 лад = m2, 2 лада = M2, 3 = m3, 4 = M3, 5 = P4, 7 = P5.', 0);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('degrees', 'Зачем ступени, а не только ноты', 'A C D E G в A minor pent — это 1 b3 4 5 b7. Та же форма на 3-м ладу — G Bb C D F. Выучив ступени, ты переносишь бокс, а не заново учишь ноты. В импровизации сильные доли сажай на 1, 3/b3, 5, b7.', 1);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('pent-vs-modes', 'Пентатоника и лады', 'Минорная пентатоника — это эолийский / дорийский / фригийский без 2 и 6. Поэтому она «безопасна»: нет нот, которые сильно спорят с аккордом. Mixolydian добавляет большую 3 и 6 к мажорному звучанию при том же b7. Dorian — минор с яркой 6. Не начинай рок-рифф с локрийского.', 2);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('caged', 'Пять позиций', 'Пять боксов минорной пентатоники — это один гриф, разрезанный на удобный захват. Позиция 1: тоника указательным на 6-й струне (A — 5-й лад). Сдвиг на N ладов = новая тональность. Цель не вызубрить пять клеток, а связать соседние: слайд из конца бокса 1 в бокс 2.', 3);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('relative', 'Относительные гаммы', 'C major pentatonic = A minor pentatonic. Разница только в том, какую ноту ты считаешь домом. В мажоре дом — C (1), в миноре — A (1). На грифе это одни и те же точки. Тонику подсвечивай и пой её вслух.', 4);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('practice', 'Как заниматься', '8 мин — выбранный бокс вверх/вниз под клик. 5 мин — соедини две соседние позиции. 5 мин — один аккорд (для A pent: Am или A7) и попадания в 1 и 5 на «раз». Темп сначала 60–80, восьмые ровные. Громкость и атака важнее лишних нот.', 5);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-triad', 'От гаммы к трезвучию', 'Аккорд — несколько нот, которые звучат вместе. Возьми гамму до мажор. Каждую её ноту называют ступенью. Начни с C (до) и бери ноты через одну. Ступени 1, 3 и 5 дадут C, E, G (до, ми, соль).

Получилось мажорное трезвучие C. Первая нота C — основной тон. От него считаем расстояния до остальных нот. Цифры под нотами показывают ступени, а цифры на грифе подсказывают, каким пальцем зажать струну.

Сыграй открытый C с пятой струны. Ты услышишь C, E, G, C, E. Струн пять, а разных нот три, потому что C и E повторяются октавой выше.', 6);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-third', 'Мажор, минор и пауэр-аккорд', 'Расстояние между нотами называют интервалом. На одной струне шаг на соседний лад равен полутону. От C до E четыре полутона. Это большая терция, она даёт мажорное звучание.

Опусти E на полутон до Eb. Получится малая терция и аккорд Cm. Знак b понижает ступень на полутон, а # повышает. В C5 терции нет, остаются основной тон и квинта.

Попробуй E и Em. Зажми E, затем убери указательный палец с третьей струны. Слышишь, как G# сменяется на G?', 7);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-seventh', 'Что такое септаккорд', 'Септаккорд — трезвучие с добавленной септимой. В гамме C D E F G A B нота B стоит на седьмом месте. Расстояние от C до B называют септимой. Возьми ступени 1, 3, 5 и 7 через одну. Получатся четыре ноты C, E, G, B.

В Cmaj7 звучит B (си) — большая септима, 11 полутонов от C. Опусти B на полутон до Bb (си-бемоля). Получится C7. Цифра 7 в названии C7 подразумевает малую септиму. В формуле это b7, 10 полутонов от C.

Сравни Cmaj7 и C7 по нотам. Затем выбери Cm7. Септима Bb осталась, а терция E опустилась до Eb. Попробуй на гитаре перейти от C к Cmaj7, отпустив указательный палец на второй струне.', 8);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-symbols', 'Что значат sus, add и 6', 'В C звучат C, E, G. В Csus2 вместо терции E играй вторую ступень D, в Csus4 — четвёртую F. Попробуй перейти с Csus4 на C и послушай, как F опускается в E.

Слово add означает «добавить». В Cadd9 к трезвучию добавляется D, а терция E остаётся. В C6 добавляется шестая ступень A. В C6/9 есть и A, и D. Септимы в этих трёх аккордах нет.', 9);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-alterations', 'Уменьшённые и увеличенные', 'Сравни C и Caug. В Caug квинта G поднялась на полутон до G#. Теперь сравни Cm и Cdim. В Cdim квинту опустили до Gb, малая терция Eb осталась.

Если к Cdim добавить Bb, получится Cm7b5. Это полууменьшённый септаккорд. Опусти Bb ещё на полутон и получишь Cdim7. Знак bb7 означает два понижения седьмой ступени. На гитаре Bbb звучит как A.', 10);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-extensions', 'Откуда берутся 9, 11 и 13', 'Продолжи счёт после седьмой ступени. Восьмая — снова C, только октавой выше. Девятая — D, одиннадцатая — F, тринадцатая — A. Так ряд через одну ступень растёт до 1, 3, 5, 7, 9, 11, 13.

Сравни Cadd9 и C9. Во втором аккорде есть ещё малая септима Bb. В Cmaj9 вместо Bb звучит B. Знаки перед цифрой меняют именно эту ступень. В C7#9 нота D повышается до D#.

В полной формуле C13 семь звуков. На шестиструнной гитаре часть из них пропускают, сохраняя характерные ноты.', 11);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-bass', 'Бас и обращения', 'Бас — самая низкая звучащая нота. В обычном C внизу звучит C. Поставь в бас E и получишь C/E. Поставь в бас G и получишь C/G. Та же тройка C, E, G с другой нотой внизу называется обращением.

Если после косой черты стоит буква, она указывает бас. В обозначении 6/9 после черты стоит цифра, это добавленная ступень. Баррэ описывает способ зажать струны одним пальцем и само по себе состав аккорда не меняет.', 12);
INSERT INTO "TheoryLessons" ("Id", "Title", "Body", "SortOrder") VALUES ('chord-key', 'Как подобрать аккорды к гамме', 'Бери ноты до мажора через одну, каждый раз начиная с новой ступени. От C получатся C, E, G — мажор. От D получатся D, F, A — минор. Все три ноты каждого аккорда остаются в гамме.

От пятой ступени G возьми четыре ноты через одну. Получится G7 из G, B, D, F. Здесь F — седьмая от G и четвёртая от C. Ступени аккорда считают от его собственного основного тона.

Сыграй C → Am → Dm → G7 → C. В конце вслушайся в движение B вверх к C и F вниз к E. Так можно услышать, почему после G7 хочется вернуться к C.', 13);
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (0, '1');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (1, 'м2');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (2, 'б2');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (3, 'м3');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (4, 'б3');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (5, 'ч4');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (6, 'тт');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (7, 'ч5');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (8, 'м6');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (9, 'б6');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (10, 'м7');
INSERT INTO "IntervalNames" ("SemitoneOffset", "Name") VALUES (11, 'б7');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('bpm', '80');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('clickSounds', 'click');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('loop', 'true');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('metronome', 'false');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('musicVolume', '0.8');
INSERT INTO "UserSettings" ("Key", "Value") VALUES ('theme', 'studio');
PRAGMA user_version = 1;
COMMIT;
PRAGMA foreign_keys = ON;
