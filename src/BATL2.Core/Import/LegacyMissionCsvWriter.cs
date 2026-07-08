using System.Globalization;
using System.Text;
using BATL2.Core.Domain;

namespace BATL2.Core.Import;

public sealed class LegacyMissionCsvWriter
{
    static LegacyMissionCsvWriter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public string Save(MissionPlan mission, string directory)
    {
        ArgumentNullException.ThrowIfNull(mission);
        Directory.CreateDirectory(directory);

        var rawFileName = string.IsNullOrWhiteSpace(mission.Title) ? "mission" : mission.Title;
        var fileName = Path.GetFileNameWithoutExtension(rawFileName);
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidCharacter, '_');
        }
        var path = Path.Combine(directory, $"{fileName}.csv");
        SaveToPath(mission, path);
        return path;
    }

    public void SaveToPath(MissionPlan mission, string path)
    {
        ArgumentNullException.ThrowIfNull(mission);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");

        using var writer = new StreamWriter(path, false, Encoding.GetEncoding(936));
        WriteRow(writer, "file_type", "mission_file");
        WriteRow(writer, "format_version", 2);
        WriteRow(writer, "file_name", mission.Title);
        WriteRow(writer, "mission_time", mission.Duration.TotalSeconds);
        WriteRow(writer, "cost_init_delay", mission.InitialCostDelay.TotalSeconds);
        WriteRow(writer, "is_udb", mission.IsUnrestrictedBattle);
        WriteRow(writer, "max_cost", mission.MaxCost);
        WriteRow(writer, "note", mission.Note);

        WriteRows(writer, "cost_timeline", mission.CostCheckpoints.Select(checkpoint => new object?[]
        {
            ToCountdown(mission, checkpoint.Time),
            checkpoint.RecoveryPerSecond * 10000,
            checkpoint.Id
        }));
        WriteRows(writer, "cost_direct", mission.DirectCostChanges.Select(change => new object?[]
        {
            ToCountdown(mission, change.Time),
            change.Amount,
            change.Note,
            change.Id
        }));
        WriteRows(writer, "student_list", mission.Students.Select(ToStudentRow));
        WriteRows(writer, "student_id_map", mission.Students.Select(student => new object?[] { student.FileName, student.Id }));
        WriteRows(writer, "compact_students", mission.CompactStudentIds.Select(studentId => new object?[] { studentId }));

        if (mission.MainEnemy is { } enemy)
        {
            WriteRow(writer, "enemy", enemy.Id, enemy.DisplayName);
        }
        else
        {
            WriteRow(writer, "enemy", string.Empty, string.Empty);
        }

        WriteRows(writer, "sub_enemy_list", mission.OtherUnits.Select(unit => new object?[] { unit.Id, unit.DisplayName }));
        WriteRows(writer, "student_ex", mission.SkillCasts
            .Where(cast => cast.Kind == SkillKind.Ex)
            .Select(cast => ToSkillRow(mission, cast, includeCost: true)));
        WriteRows(writer, "student_ns", mission.SkillCasts
            .Where(cast => cast.Kind == SkillKind.Normal)
            .Select(cast => ToSkillRow(mission, cast, includeCost: false)));
        WriteRows(writer, "enemy_event", mission.Events.Select(item => new object?[]
        {
            ToCountdown(mission, item.StartTime),
            ToCountdown(mission, item.EndTime),
            item.Note,
            item.Id
        }));
    }

    private static object?[] ToStudentRow(StudentSnapshot student) =>
    [
        student.FileName, student.DisplayName, student.ImagePath ?? string.Empty,
        student.ColorR, student.ColorG, student.ColorB,
        student.Star, student.Level,
        student.ExLevel, student.NormalLevel, student.PassiveLevel, student.SubSkillLevel,
        student.Equipment1, student.Equipment2, student.Equipment3, student.UniqueEquipment,
        student.PotentialHp, student.PotentialAttack, student.PotentialHealing,
        student.Affection1, student.Affection2, student.Affection3, student.Affection4,
        ToLegacySkillType(student.ExType), student.ExCost, student.ExPreCast.TotalSeconds, student.ExDuration.TotalSeconds,
        ToLegacySkillType(student.NormalType), student.NormalCooldown.TotalSeconds,
        student.NormalPreCast.TotalSeconds, student.NormalDuration.TotalSeconds,
        student.Note,
        student.MechanicsJson,
        StudentSpecialMechanics.Normalize(student.SpecialMechanicId),
        StudentMetadataLabels.ToLabel(student.Role),
        StudentMetadataLabels.ToLabel(student.ExDefaultTarget),
        StudentMetadataLabels.ToLabel(student.NormalDefaultTarget),
        StudentMetadataLabels.ToLabel(student.Position)
    ];

    private static object?[] ToSkillRow(MissionPlan mission, SkillCast cast, bool includeCost)
    {
        var student = mission.Students.FirstOrDefault(item => item.Id == cast.StudentId);
        var target = ResolveTargetName(mission, cast.Target);
        var effect = ToLegacySkillType(cast.EffectKind ?? SkillEffectKind.Default);

        return includeCost
            ? [cast.StudentId, ToCountdown(mission, cast.CastTime), cast.CostOverride ?? student?.ExCost ?? 0, target, effect, cast.Note, cast.Id, cast.ExOptionId]
            : [cast.StudentId, ToCountdown(mission, cast.CastTime), target, effect, cast.Note, cast.Id];
    }

    private static string ResolveTargetName(MissionPlan mission, UnitRef target) =>
        target.Kind switch
        {
            UnitKind.Student => mission.Students.FirstOrDefault(student => student.Id == target.Id)?.DisplayName ?? target.Id,
            UnitKind.AllAllies => "全体我方",
            UnitKind.AllAlliesExceptSelf => "除自身外全体我方",
            UnitKind.AllFrontAllies => "全体我方前排",
            UnitKind.AllBackAllies => "全体我方后排",
            UnitKind.AllFrontAlliesExceptSelf => "除自身外全体我方前排",
            UnitKind.OtherUnit => mission.OtherUnits.FirstOrDefault(unit => unit.Id == target.Id)?.DisplayName ?? target.Id,
            _ => mission.MainEnemy?.DisplayName ?? target.Id
        };

    private static double ToCountdown(MissionPlan mission, TimeTick time) =>
        Math.Max(0, mission.Duration.TotalSeconds - time.TotalSeconds);

    private static string ToLegacySkillType(SkillEffectKind kind) =>
        kind switch
        {
            SkillEffectKind.Damage => "伤害",
            SkillEffectKind.Buff => "buff",
            _ => "常规"
        };

    private static void WriteRows(StreamWriter writer, string key, IEnumerable<object?[]> rows)
    {
        var wroteAny = false;
        foreach (var row in rows)
        {
            WriteRow(writer, wroteAny ? string.Empty : key, row);
            wroteAny = true;
        }

        if (!wroteAny)
        {
            WriteRow(writer, key);
        }
    }

    private static void WriteRow(StreamWriter writer, string key, params object?[] values)
    {
        writer.Write(Escape(key));
        foreach (var value in values)
        {
            writer.Write(',');
            writer.Write(Escape(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
        }
        writer.WriteLine();
    }

    private static string Escape(string value)
    {
        if (!value.Contains(',') && !value.Contains('"') && !value.Contains('\r') && !value.Contains('\n'))
        {
            return value;
        }

        return $"\"{value.Replace("\"", "\"\"")}\"";
    }
}
