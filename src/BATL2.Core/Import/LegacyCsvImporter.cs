using System.Globalization;
using System.Text;
using BATL2.Core.Domain;
using Microsoft.VisualBasic.FileIO;

namespace BATL2.Core.Import;

public sealed class LegacyCsvImporter
{
    static LegacyCsvImporter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public StudentSnapshot LoadStudent(string path)
    {
        var sections = ReadSections(path, expectedFileType: "student_file");
        var values = sections.ToDictionary(pair => pair.Key, pair => pair.Value.SingleValue);

        return CreateStudent(values, idFromDisplayName: false);
    }

    public MissionPlan LoadMission(string path)
    {
        var sections = ReadSections(path, expectedFileType: "mission_file");
        var durationSeconds = RequiredDouble(sections, "mission_time");
        var plan = new MissionPlan
        {
            Title = RequiredString(sections, "file_name"),
            Duration = TimeTick.FromSeconds(durationSeconds),
            InitialCostDelay = TimeTick.FromSeconds(OptionalDouble(sections, "cost_init_delay")),
            IsUnrestrictedBattle = OptionalBool(sections, "is_udb"),
            Note = OptionalSectionString(sections, "note", string.Empty),
        };

        if (sections.ContainsKey("max_cost"))
        {
            plan.MaxCost = OptionalDouble(sections, "max_cost");
        }

        var studentIdsByFileName = Rows(sections, "student_id_map")
            .Where(row => row.Count >= 2 && !string.IsNullOrWhiteSpace(row[0]) && !string.IsNullOrWhiteSpace(row[1]))
            .ToDictionary(row => row[0], row => row[1], StringComparer.Ordinal);

        foreach (var row in Rows(sections, "student_list"))
        {
            var student = CreateStudent(StudentRowToDictionary(row), idFromDisplayName: true);
            if (studentIdsByFileName.TryGetValue(student.FileName, out var stableId))
            {
                student = student with { Id = stableId };
            }
            plan.Students.Add(student);
        }

        foreach (var row in Rows(sections, "compact_students"))
        {
            if (row.Count > 0 && !string.IsNullOrWhiteSpace(row[0]))
            {
                plan.CompactStudentIds.Add(row[0]);
            }
        }

        if (sections.TryGetValue("enemy", out var enemySection) && enemySection.Rows.Count > 0)
        {
            var row = enemySection.Rows[0];
            plan.MainEnemy = new EnemySnapshot(ValueAt(row, 0, "main-enemy"), ValueAt(row, 1, ValueAt(row, 0, "main-enemy")));
        }

        foreach (var row in Rows(sections, "sub_enemy_list"))
        {
            var fileName = ValueAt(row, 0, string.Empty);
            var displayName = ValueAt(row, 1, fileName);
            if (string.IsNullOrWhiteSpace(fileName) && string.IsNullOrWhiteSpace(displayName))
            {
                continue;
            }

            plan.OtherUnits.Add(new EnemySnapshot(fileName, displayName));
        }

        foreach (var row in Rows(sections, "cost_timeline"))
        {
            if (row.Count < 2)
            {
                continue;
            }

            var time = FromLegacyCountdown(ParseDouble(row[0]), durationSeconds);
            var recoveryPerSecond = ParseDouble(row[1]) / 10000d;
            plan.CostCheckpoints.Add(new CostCheckpoint(
                time,
                recoveryPerSecond,
                ValueAt(row, 2, Guid.NewGuid().ToString("N")),
                "旧作战计划数据"));
        }

        foreach (var row in Rows(sections, "cost_direct"))
        {
            if (row.Count < 2)
            {
                continue;
            }

            var time = FromLegacyCountdown(ParseDouble(row[0]), durationSeconds);
            plan.DirectCostChanges.Add(new DirectCostChange(
                time,
                ParseDouble(row[1]),
                ValueAt(row, 2, string.Empty),
                ValueAt(row, 3, Guid.NewGuid().ToString("N")),
                "旧作战计划数据"));
        }

        foreach (var row in Rows(sections, "student_ex"))
        {
            if (row.Count < 4)
            {
                continue;
            }

            plan.SkillCasts.Add(new SkillCast(
                StudentId: row[0],
                Kind: SkillKind.Ex,
                CastTime: FromLegacyCountdown(ParseDouble(row[1]), durationSeconds),
                Target: ResolveTarget(row[3], plan),
                CostOverride: OptionalInt(row, 2),
                EffectKind: ParseSkillEffectKind(ValueAt(row, 4, string.Empty)),
                Note: ValueAt(row, 5, string.Empty),
                Id: ValueAt(row, 6, Guid.NewGuid().ToString("N")),
                ExOptionId: ValueAt(row, 7, string.Empty),
                IsCostManualOverride: OptionalInt(row, 2).HasValue));
        }

        foreach (var row in Rows(sections, "student_ns"))
        {
            if (row.Count < 3)
            {
                continue;
            }

            plan.SkillCasts.Add(new SkillCast(
                StudentId: row[0],
                Kind: SkillKind.Normal,
                CastTime: FromLegacyCountdown(ParseDouble(row[1]), durationSeconds),
                Target: ResolveTarget(row[2], plan),
                EffectKind: ParseSkillEffectKind(ValueAt(row, 3, string.Empty)),
                Note: ValueAt(row, 4, string.Empty),
                Id: ValueAt(row, 5, Guid.NewGuid().ToString("N"))));
        }

        foreach (var row in Rows(sections, "enemy_event"))
        {
            if (row.Count < 3)
            {
                continue;
            }

            plan.Events.Add(new MissionEvent(
                FromLegacyCountdown(ParseDouble(row[0]), durationSeconds),
                FromLegacyCountdown(ParseDouble(row[1]), durationSeconds),
                row[2],
                ValueAt(row, 3, Guid.NewGuid().ToString("N"))));
        }

        return plan;
    }

    private static StudentSnapshot CreateStudent(IReadOnlyDictionary<string, string> values, bool idFromDisplayName)
    {
        var fileName = RequiredString(values, "file_name");
        var displayName = OptionalString(values, "display_name", fileName) ?? fileName;
        var id = idFromDisplayName ? displayName : fileName;

        return new StudentSnapshot(
            Id: id,
            FileName: fileName,
            DisplayName: displayName,
            ImagePath: OptionalString(values, "img_file_path", null),
            ColorR: ToByte(OptionalDouble(values, "color_r", 255)),
            ColorG: ToByte(OptionalDouble(values, "color_g", 255)),
            ColorB: ToByte(OptionalDouble(values, "color_b", 255)),
            Star: OptionalInt(values, "star", 0),
            Level: OptionalInt(values, "lvl", 0),
            ExLevel: OptionalInt(values, "skl_ex", 0),
            NormalLevel: OptionalInt(values, "skl_ns", 0),
            PassiveLevel: OptionalInt(values, "skl_ps", 0),
            SubSkillLevel: OptionalInt(values, "skl_ss", 0),
            Equipment1: OptionalInt(values, "eq_1", 0),
            Equipment2: OptionalInt(values, "eq_2", 0),
            Equipment3: OptionalInt(values, "eq_3", 0),
            UniqueEquipment: OptionalInt(values, "eq_u", 0),
            PotentialHp: OptionalInt(values, "pu_hp", 0),
            PotentialAttack: OptionalInt(values, "pu_ak", 0),
            PotentialHealing: OptionalInt(values, "pu_hl", 0),
            Affection1: OptionalInt(values, "aff_1", 0),
            Affection2: OptionalInt(values, "aff_2", 0),
            Affection3: OptionalInt(values, "aff_3", 0),
            Affection4: OptionalInt(values, "aff_4", 0),
            ExCost: OptionalInt(values, "ex_cost", 0),
            ExType: ParseSkillEffectKind(OptionalString(values, "ex_type", string.Empty) ?? string.Empty),
            ExPreCast: TimeTick.FromSeconds(OptionalDouble(values, "ex_pre", 0)),
            ExDuration: TimeTick.FromSeconds(OptionalDouble(values, "ex_dur", 0)),
            NormalType: ParseSkillEffectKind(OptionalString(values, "ns_type", string.Empty) ?? string.Empty),
            NormalCooldown: TimeTick.FromSeconds(OptionalDouble(values, "ns_cd", 0)),
            NormalPreCast: TimeTick.FromSeconds(OptionalDouble(values, "ns_pre", 0)),
            NormalDuration: TimeTick.FromSeconds(OptionalDouble(values, "ns_dur", 0)),
            Note: OptionalString(values, "note", string.Empty) ?? string.Empty,
            MechanicsJson: OptionalString(values, "mechanics_json", StudentMechanicsCodec.DefaultJson) ??
                           StudentMechanicsCodec.DefaultJson,
            SpecialMechanicId: StudentSpecialMechanics.Normalize(OptionalString(values, "special_mechanic", StudentSpecialMechanics.None)),
            Position: StudentMetadataLabels.ParsePosition(OptionalString(values, "position", null)),
            Role: StudentMetadataLabels.ParseRole(OptionalString(values, "role", null)),
            ExDefaultTarget: StudentMetadataLabels.ParseDefaultTarget(OptionalString(values, "ex_default_target", null)),
            NormalDefaultTarget: StudentMetadataLabels.ParseDefaultTarget(OptionalString(values, "ns_default_target", null)));
    }

    private static Dictionary<string, string> StudentRowToDictionary(IReadOnlyList<string> row)
    {
        string[] keys =
        [
            "file_name", "display_name", "img_file_path", "color_r", "color_g", "color_b",
            "star", "lvl", "skl_ex", "skl_ns", "skl_ps", "skl_ss",
            "eq_1", "eq_2", "eq_3", "eq_u",
            "pu_hp", "pu_ak", "pu_hl",
            "aff_1", "aff_2", "aff_3", "aff_4",
            "ex_type", "ex_cost", "ex_pre", "ex_dur",
            "ns_type", "ns_cd", "ns_pre", "ns_dur", "note", "mechanics_json", "special_mechanic",
            "role", "ex_default_target", "ns_default_target", "position"
        ];

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < keys.Length && i < row.Count; i++)
        {
            values[keys[i]] = row[i];
        }

        return values;
    }

    private static UnitRef ResolveTarget(string targetName, MissionPlan plan)
    {
        if (plan.Students.Any(student => student.Id == targetName || student.DisplayName == targetName))
        {
            return UnitRef.Student(targetName);
        }

        if (plan.OtherUnits.Any(unit => unit.Id == targetName || unit.DisplayName == targetName))
        {
            return UnitRef.OtherUnit(targetName);
        }

        if (targetName is "全体我方" or "all-allies")
        {
            return UnitRef.AllAllies();
        }

        if (targetName is "除自身外全体我方" or "all-allies-except-self")
        {
            return UnitRef.AllAlliesExceptSelf();
        }

        if (targetName is "全体我方前排" or "all-front-allies")
        {
            return UnitRef.AllFrontAllies();
        }

        if (targetName is "全体我方后排" or "all-back-allies")
        {
            return UnitRef.AllBackAllies();
        }

        return UnitRef.MainEnemy(targetName);
    }

    private static IReadOnlyList<IReadOnlyList<string>> Rows(IReadOnlyDictionary<string, LegacySection> sections, string key) =>
        sections.TryGetValue(key, out var section) ? section.Rows : [];

    private static Dictionary<string, LegacySection> ReadSections(string path, string expectedFileType)
    {
        var rows = ReadRows(path);
        if (rows.Count == 0 || rows[0].Count < 2 || rows[0][0] != "file_type" || rows[0][1] != expectedFileType)
        {
            throw new InvalidDataException($"'{path}' is not a legacy {expectedFileType}.");
        }

        var sections = new Dictionary<string, LegacySection>(StringComparer.Ordinal);
        string? currentKey = null;

        foreach (var row in rows.Skip(1))
        {
            if (row.Count == 0)
            {
                continue;
            }

            if (!string.IsNullOrEmpty(row[0]))
            {
                currentKey = row[0];
                sections[currentKey] = new LegacySection();
            }
            else if (currentKey is null)
            {
                continue;
            }

            sections[currentKey!].Rows.Add(row.Skip(1).ToArray());
        }

        return sections;
    }

    private static List<IReadOnlyList<string>> ReadRows(string path)
    {
        using var parser = new TextFieldParser(path, ResolveLegacyEncoding())
        {
            TextFieldType = FieldType.Delimited,
            HasFieldsEnclosedInQuotes = true,
            TrimWhiteSpace = false
        };
        parser.SetDelimiters(",");

        var rows = new List<IReadOnlyList<string>>();
        while (!parser.EndOfData)
        {
            rows.Add(parser.ReadFields() ?? []);
        }

        return rows;
    }

    private static Encoding ResolveLegacyEncoding()
    {
        try
        {
            return Encoding.GetEncoding(936);
        }
        catch (NotSupportedException)
        {
            return Encoding.UTF8;
        }
    }

    private static TimeTick FromLegacyCountdown(double countdownSeconds, double durationSeconds) =>
        TimeTick.FromSeconds(Math.Max(0, durationSeconds - countdownSeconds));

    private static SkillEffectKind ParseSkillEffectKind(string value) =>
        value.Trim().ToLowerInvariant() switch
        {
            "damage" or "伤害" => SkillEffectKind.Damage,
            "buff" => SkillEffectKind.Buff,
            "default" or "默认" or "常规" => SkillEffectKind.Default,
            _ => SkillEffectKind.Default
        };

    private static string RequiredString(IReadOnlyDictionary<string, LegacySection> sections, string key) =>
        sections.TryGetValue(key, out var section) ? section.SingleValue : throw new InvalidDataException($"Missing '{key}'.");

    private static double RequiredDouble(IReadOnlyDictionary<string, LegacySection> sections, string key) =>
        ParseDouble(RequiredString(sections, key));

    private static bool OptionalBool(IReadOnlyDictionary<string, LegacySection> sections, string key) =>
        sections.TryGetValue(key, out var section) && bool.TryParse(section.SingleValue, out var value) && value;

    private static string OptionalSectionString(IReadOnlyDictionary<string, LegacySection> sections, string key, string fallback) =>
        sections.TryGetValue(key, out var section) ? section.SingleValue : fallback;

    private static double OptionalDouble(IReadOnlyDictionary<string, LegacySection> sections, string key) =>
        sections.TryGetValue(key, out var section) ? ParseDouble(section.SingleValue) : 0;

    private static string RequiredString(IReadOnlyDictionary<string, string> values, string key) =>
        values.TryGetValue(key, out var value) ? value : throw new InvalidDataException($"Missing '{key}'.");

    private static string? OptionalString(IReadOnlyDictionary<string, string> values, string key, string? fallback) =>
        values.TryGetValue(key, out var value) && value.Length > 0 ? value : fallback;

    private static int OptionalInt(IReadOnlyDictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var value) && value.Length > 0 ? (int)Math.Round(ParseDouble(value)) : fallback;

    private static double OptionalDouble(IReadOnlyDictionary<string, string> values, string key, double fallback) =>
        values.TryGetValue(key, out var value) && value.Length > 0 ? ParseDouble(value) : fallback;

    private static int? OptionalInt(IReadOnlyList<string> row, int index) =>
        row.Count > index && !string.IsNullOrWhiteSpace(row[index]) ? (int)Math.Round(ParseDouble(row[index])) : null;

    private static string ValueAt(IReadOnlyList<string> row, int index, string fallback) =>
        row.Count > index && row[index].Length > 0 ? row[index] : fallback;

    private static double ParseDouble(string value) =>
        double.Parse(value, NumberStyles.Float, CultureInfo.InvariantCulture);

    private static byte ToByte(double value) => (byte)Math.Clamp((int)Math.Round(value), byte.MinValue, byte.MaxValue);

    private sealed class LegacySection
    {
        public List<IReadOnlyList<string>> Rows { get; } = [];

        public string SingleValue => Rows.Count > 0 && Rows[0].Count > 0 ? Rows[0][0] : string.Empty;
    }
}
