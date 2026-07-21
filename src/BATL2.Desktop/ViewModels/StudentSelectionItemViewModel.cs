using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using BATL2.Core.Domain;

namespace BATL2.Desktop.ViewModels;

public sealed class StudentSelectionItemViewModel : ViewModelBase
{
    private bool _showSourceFileName;
    private bool _applyS2BuffDurationBonus;

    public StudentSelectionItemViewModel(StudentSnapshot student, string workspaceRoot, string? sourcePath = null)
    {
        Student = student;
        SourcePath = sourcePath;
        Icon = LoadIcon(student.ImagePath, workspaceRoot, sourcePath);
        _applyS2BuffDurationBonus = student.ApplyS2BuffDurationBonus;
    }

    public StudentSnapshot Student { get; }

    public string? SourcePath { get; }

    public Bitmap? Icon { get; }

    public IBrush BackgroundBrush => new SolidColorBrush(
        Color.FromRgb(Student.ColorR, Student.ColorG, Student.ColorB));

    public string DisplayName => Student.DisplayName;

    public bool ShowSourceFileName
    {
        get => _showSourceFileName;
        internal set => SetProperty(ref _showSourceFileName, value);
    }

    public string SourceFileName => SourcePath is null ? string.Empty : Path.GetFileName(SourcePath);

    public bool ShowS2BuffOption => Student.HasS2BuffDurationBonus;

    public bool ApplyS2BuffDurationBonus
    {
        get => _applyS2BuffDurationBonus;
        set
        {
            if (SetProperty(ref _applyS2BuffDurationBonus, value))
            {
                OnPropertyChanged(nameof(MetadataSummary));
                OnPropertyChanged(nameof(S2BuffSummary));
            }
        }
    }

    public string MetadataSummary =>
        $"常用称呼：{DisplayOrUnset(Student.CommonName)}\n" +
        $"前后排：{(Student.Position == StudentPositionKind.Special ? "后排" : "前排")}    " +
        $"角色定位：{StudentMetadataLabels.ToLabel(Student.Role)}";

    public string S2BuffSummary => $"s2 buff持续力：{(ApplyS2BuffDurationBonus ? "已应用" : "未应用")}";

    public string SkillSummary => BuildSkillSummary(Student);

    public StudentSnapshot ToSelectedSnapshot() =>
        Student with
        {
            ApplyS2BuffDurationBonus = Student.HasS2BuffDurationBonus && ApplyS2BuffDurationBonus
        };

    private static string BuildSkillSummary(StudentSnapshot student)
    {
        var builder = new StringBuilder();
        var exOptions = StudentSkillEffectResolver.GetExOptions(student);
        if (exOptions.Count == 0)
        {
            builder.AppendLine($"EX    费用：{student.ExCost}");
            AppendEffect(
                builder,
                1,
                student.ExType,
                student.ExDefaultTarget,
                student.ExPreCast.TotalSeconds,
                student.ExDuration.TotalSeconds);
        }
        else
        {
            for (var optionIndex = 0; optionIndex < exOptions.Count; optionIndex++)
            {
                if (optionIndex > 0)
                {
                    builder.AppendLine();
                }

                var option = exOptions[optionIndex];
                var exName = exOptions.Count == 1 ? "EX" : $"EX {Roman(optionIndex + 1)}";
                builder.Append(exName).Append("    费用：").Append(option.Cost);
                if (!string.IsNullOrWhiteSpace(option.Label))
                {
                    builder.Append("    常用称呼：").Append(option.Label);
                }
                builder.AppendLine();

                if (option.Effects.Count == 0)
                {
                    AppendEffect(
                        builder,
                        1,
                        option.EffectKind,
                        option.DefaultTarget,
                        option.PreCastSeconds,
                        option.DurationSeconds);
                }
                else
                {
                    for (var effectIndex = 0; effectIndex < option.Effects.Count; effectIndex++)
                    {
                        var effect = option.Effects[effectIndex];
                        AppendEffect(
                            builder,
                            effectIndex + 1,
                            effect.EffectKind,
                            effect.DefaultTarget ?? option.DefaultTarget,
                            effect.PreCastSeconds,
                            effect.DurationSeconds);
                    }
                }
            }
        }

        builder.AppendLine();
        builder.Append("NS    CD：").Append(FormatSeconds(student.NormalCooldown.TotalSeconds)).AppendLine();
        var normalEffects = StudentSkillEffectResolver.GetNormalEffects(student);
        if (normalEffects.Count == 0)
        {
            AppendEffect(
                builder,
                1,
                student.NormalType,
                student.NormalDefaultTarget,
                student.NormalPreCast.TotalSeconds,
                student.NormalDuration.TotalSeconds);
        }
        else
        {
            for (var effectIndex = 0; effectIndex < normalEffects.Count; effectIndex++)
            {
                var effect = normalEffects[effectIndex];
                AppendEffect(
                    builder,
                    effectIndex + 1,
                    effect.EffectKind,
                    effect.DefaultTarget ?? student.NormalDefaultTarget,
                    effect.PreCastSeconds,
                    effect.DurationSeconds);
            }
        }

        if (!string.IsNullOrWhiteSpace(student.Note))
        {
            builder.AppendLine().Append("说明：").Append(student.Note.Trim());
        }

        return builder.ToString().TrimEnd();
    }

    private static void AppendEffect(
        StringBuilder builder,
        int index,
        SkillEffectKind kind,
        SkillDefaultTargetKind target,
        double preCastSeconds,
        double durationSeconds) =>
        builder.Append("  效果").Append(index)
            .Append("    类型：").Append(EffectKindLabel(kind))
            .Append("    默认目标：").Append(StudentMetadataLabels.ToLabel(target))
            .Append("\n           前摇：").Append(FormatSeconds(preCastSeconds))
            .Append("    持续时间：").Append(FormatSeconds(durationSeconds))
            .AppendLine();

    private static string EffectKindLabel(SkillEffectKind kind) => kind switch
    {
        SkillEffectKind.Damage => "伤害",
        SkillEffectKind.Buff => "buff",
        _ => "常规"
    };

    private static string FormatSeconds(double seconds)
    {
        var value = double.IsFinite(seconds) ? Math.Max(0, seconds) : 0;
        value = Math.Round(value * TimeTick.TicksPerSecond, MidpointRounding.AwayFromZero) /
                TimeTick.TicksPerSecond;
        return $"{value.ToString("0.0##", CultureInfo.InvariantCulture)}s";
    }

    private static string DisplayOrUnset(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "未设置" : value.Trim();

    private static string Roman(int value) => value switch
    {
        1 => "I",
        2 => "II",
        3 => "III",
        4 => "IV",
        _ => value.ToString(CultureInfo.InvariantCulture)
    };

    private static Bitmap? LoadIcon(string? imagePath, string workspaceRoot, string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(imagePath))
        {
            return null;
        }

        string[] candidates = Path.IsPathFullyQualified(imagePath)
            ? [imagePath]
            :
            [
                Path.Combine(workspaceRoot, imagePath),
                Path.Combine(workspaceRoot, "src", imagePath),
                Path.Combine(Path.GetDirectoryName(sourcePath) ?? string.Empty, imagePath)
            ];

        foreach (var candidate in candidates)
        {
            try
            {
                if (File.Exists(candidate))
                {
                    return new Bitmap(candidate);
                }
            }
            catch (Exception)
            {
                // A broken image must not prevent the student CSV from being selected.
            }
        }

        return null;
    }
}
