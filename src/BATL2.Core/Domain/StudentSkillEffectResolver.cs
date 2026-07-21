namespace BATL2.Core.Domain;

public sealed record ResolvedStudentSkillEffect(
    SkillEffectKind EffectKind,
    TimeTick PreCast,
    TimeTick Duration,
    SkillDefaultTargetKind? DefaultTarget = null);

public static class StudentSkillEffectResolver
{
    public static IReadOnlyList<ResolvedStudentSkillEffect> Resolve(
        StudentSnapshot student,
        SkillCast cast)
    {
        if (cast.Kind == SkillKind.Ex)
        {
            var option = ResolveExOption(student, cast.ExOptionId);
            if (option is { Effects.Count: > 0 })
            {
                return option.Effects.Take(5)
                    .Select(effect => Resolve(student, effect, option.ProjectileSeconds))
                    .ToArray();
            }

            var effectKind = cast.EffectKind ?? option?.EffectKind ?? student.ExType;
            return
            [
                new ResolvedStudentSkillEffect(
                    effectKind,
                    TimeTick.FromSeconds(Math.Max(0,
                        (option?.PreCastSeconds ?? student.ExPreCast.TotalSeconds) +
                        (option?.ProjectileSeconds ?? 0))),
                    ResolveDuration(student, effectKind, option?.DurationSeconds ?? student.ExDuration.TotalSeconds),
                    option?.DefaultTarget ?? student.ExDefaultTarget)
            ];
        }

        var normalEffects = GetNormalEffects(student);
        if (normalEffects.Count > 0)
        {
            return normalEffects.Take(5).Select(effect => Resolve(student, effect)).ToArray();
        }

        return
        [
            new ResolvedStudentSkillEffect(
                cast.EffectKind ?? student.NormalType,
                student.NormalPreCast,
                ResolveDuration(student, cast.EffectKind ?? student.NormalType, student.NormalDuration.TotalSeconds),
                student.NormalDefaultTarget)
        ];
    }

    public static IReadOnlyList<StudentExOption> GetExOptions(StudentSnapshot student)
    {
        if (student.ExSkillOptions is { Count: > 0 })
        {
            return student.ExSkillOptions;
        }

        return StudentMechanicsCodec.TryParse(student.MechanicsJson, out var legacyProfile, out _) &&
               legacyProfile.ExOptions.Count > 0
            ? legacyProfile.ExOptions
            : [];
    }

    public static IReadOnlyList<StudentSkillEffect> GetNormalEffects(StudentSnapshot student)
    {
        if (student.NormalSkillEffects is { Count: > 0 })
        {
            return student.NormalSkillEffects;
        }

        return StudentMechanicsCodec.TryParse(student.MechanicsJson, out var legacyProfile, out _) &&
               legacyProfile.NormalEffects.Count > 0
            ? legacyProfile.NormalEffects
            : [];
    }

    public static StudentExOption? ResolveExOption(StudentSnapshot student, string? optionId)
    {
        var options = GetExOptions(student);
        var exact = options.FirstOrDefault(option => option.OptionId == optionId);
        return exact ?? (options.Count == 1 ? options[0] : null);
    }

    private static ResolvedStudentSkillEffect Resolve(StudentSnapshot student, StudentSkillEffect effect, double projectileSeconds = 0) => new(
        effect.EffectKind,
        TimeTick.FromSeconds(Math.Max(0, effect.PreCastSeconds + projectileSeconds)),
        ResolveDuration(student, effect.EffectKind, effect.DurationSeconds),
        effect.DefaultTarget);

    private static TimeTick ResolveDuration(StudentSnapshot student, SkillEffectKind effectKind, double durationSeconds)
    {
        var duration = Math.Max(0, durationSeconds);
        if (effectKind == SkillEffectKind.Buff &&
            student.HasS2BuffDurationBonus &&
            student.ApplyS2BuffDurationBonus)
        {
            duration *= 1.19;
        }

        return TimeTick.FromSeconds(duration);
    }
}
