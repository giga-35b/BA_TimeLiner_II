using System.Globalization;
using System.Text;
using BATL2.Core.Domain;

namespace BATL2.Core.Import;

public sealed class LegacyStudentCsvWriter
{
    static LegacyStudentCsvWriter()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public void Save(StudentSnapshot student, string directory)
    {
        ArgumentNullException.ThrowIfNull(student);
        Directory.CreateDirectory(directory);

        var fileName = string.IsNullOrWhiteSpace(student.FileName)
            ? student.DisplayName
            : student.FileName;
        var path = Path.Combine(directory, $"{fileName}.csv");
        SaveToPath(student, path);
    }

    public void SaveToPath(StudentSnapshot student, string path)
    {
        ArgumentNullException.ThrowIfNull(student);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");

        using var writer = new StreamWriter(path, false, Encoding.GetEncoding(936));
        WriteRow(writer, "file_type", "student_file");
        WriteRow(writer, "file_name", student.FileName);
        WriteRow(writer, "display_name", student.DisplayName);
        WriteRow(writer, "img_file_path", student.ImagePath ?? string.Empty);
        WriteRow(writer, "color_r", student.ColorR);
        WriteRow(writer, "color_g", student.ColorG);
        WriteRow(writer, "color_b", student.ColorB);
        WriteRow(writer, "star", student.Star);
        WriteRow(writer, "lvl", student.Level);
        WriteRow(writer, "skl_ex", student.ExLevel);
        WriteRow(writer, "skl_ns", student.NormalLevel);
        WriteRow(writer, "skl_ps", student.PassiveLevel);
        WriteRow(writer, "skl_ss", student.SubSkillLevel);
        WriteRow(writer, "eq_1", student.Equipment1);
        WriteRow(writer, "eq_2", student.Equipment2);
        WriteRow(writer, "eq_3", student.Equipment3);
        WriteRow(writer, "eq_u", student.UniqueEquipment);
        WriteRow(writer, "pu_hp", student.PotentialHp);
        WriteRow(writer, "pu_ak", student.PotentialAttack);
        WriteRow(writer, "pu_hl", student.PotentialHealing);
        WriteRow(writer, "aff_1", student.Affection1);
        WriteRow(writer, "aff_2", student.Affection2);
        WriteRow(writer, "aff_3", student.Affection3);
        WriteRow(writer, "aff_4", student.Affection4);
        WriteRow(writer, "ex_type", ToLegacySkillType(student.ExType));
        WriteRow(writer, "ex_cost", student.ExCost);
        WriteRow(writer, "ex_pre", student.ExPreCast.TotalSeconds);
        WriteRow(writer, "ex_dur", student.ExDuration.TotalSeconds);
        WriteRow(writer, "ns_type", ToLegacySkillType(student.NormalType));
        WriteRow(writer, "ns_cd", student.NormalCooldown.TotalSeconds);
        WriteRow(writer, "ns_pre", student.NormalPreCast.TotalSeconds);
        WriteRow(writer, "ns_dur", student.NormalDuration.TotalSeconds);
        WriteRow(writer, "note", student.Note);
        WriteRow(writer, "special_mechanic", StudentSpecialMechanics.Normalize(student.SpecialMechanicId));
        WriteRow(writer, "mechanics_json", student.MechanicsJson);
        WriteRow(writer, "position", StudentMetadataLabels.ToLabel(student.Position));
        WriteRow(writer, "role", StudentMetadataLabels.ToLabel(student.Role));
        WriteRow(writer, "ex_default_target", StudentMetadataLabels.ToLabel(student.ExDefaultTarget));
        WriteRow(writer, "ns_default_target", StudentMetadataLabels.ToLabel(student.NormalDefaultTarget));
    }

    private static string ToLegacySkillType(SkillEffectKind kind) =>
        kind switch
        {
            SkillEffectKind.Damage => "伤害",
            SkillEffectKind.Buff => "buff",
            _ => "常规"
        };

    private static void WriteRow(StreamWriter writer, string key, object? value)
    {
        writer.Write(Escape(key));
        writer.Write(',');
        writer.Write(Escape(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty));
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
