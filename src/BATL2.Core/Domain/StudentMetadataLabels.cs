namespace BATL2.Core.Domain;

public static class StudentMetadataLabels
{
    public static string ToLabel(StudentPositionKind position) =>
        position switch
        {
            StudentPositionKind.Special => "支援",
            _ => "突击"
        };

    public static StudentPositionKind ParsePosition(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "special" or "back" or "rear" or "支援" or "后排" => StudentPositionKind.Special,
            "striker" or "front" or "突击" or "前排" => StudentPositionKind.Striker,
            _ => StudentPositionKind.Striker
        };

    public static string ToLabel(StudentRoleKind role) =>
        role switch
        {
            StudentRoleKind.MainC => "主c",
            StudentRoleKind.Tank => "t",
            StudentRoleKind.Healer => "奶",
            StudentRoleKind.Support => "拐",
            _ => "其他"
        };

    public static StudentRoleKind ParseRole(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "mainc" or "main_c" or "主c" or "主C" => StudentRoleKind.MainC,
            "tank" or "t" => StudentRoleKind.Tank,
            "healer" or "奶" => StudentRoleKind.Healer,
            "support" or "拐" => StudentRoleKind.Support,
            _ => StudentRoleKind.Other
        };

    public static string ToLabel(SkillDefaultTargetKind target) =>
        target switch
        {
            SkillDefaultTargetKind.AllAllies => "全体我方",
            SkillDefaultTargetKind.AllAlliesExceptSelf => "除自身外全体我方",
            SkillDefaultTargetKind.AllFrontAllies => "全体我方前排",
            SkillDefaultTargetKind.AllBackAllies => "全体我方后排",
            SkillDefaultTargetKind.MainC => "主c",
            SkillDefaultTargetKind.MainEnemy => "主敌人",
            _ => "自身"
        };

    public static SkillDefaultTargetKind ParseDefaultTarget(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "allallies" or "all_allies" or "全体我方" => SkillDefaultTargetKind.AllAllies,
            "allalliesexceptself" or "all_allies_except_self" or "除自身外全体我方" => SkillDefaultTargetKind.AllAlliesExceptSelf,
            "allfrontallies" or "all_front_allies" or "全体我方前排" => SkillDefaultTargetKind.AllFrontAllies,
            "allbackallies" or "all_back_allies" or "全体我方后排" => SkillDefaultTargetKind.AllBackAllies,
            "mainc" or "main_c" or "主c" or "主C" => SkillDefaultTargetKind.MainC,
            "mainenemy" or "main_enemy" or "主敌人" => SkillDefaultTargetKind.MainEnemy,
            _ => SkillDefaultTargetKind.Self
        };
}
