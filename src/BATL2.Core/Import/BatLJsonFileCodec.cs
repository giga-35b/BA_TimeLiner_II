using System.Text.Json;
using System.Text.Encodings.Web;
using System.Text.Json.Serialization;
using BATL2.Core.Domain;

namespace BATL2.Core.Import;

public sealed class BatLJsonFileCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public string SaveStudent(StudentSnapshot student, string directory)
    {
        ArgumentNullException.ThrowIfNull(student);
        Directory.CreateDirectory(directory);
        var fileName = SanitizeFileName(string.IsNullOrWhiteSpace(student.FileName) ? student.DisplayName : student.FileName);
        var path = Path.Combine(directory, $"{fileName}.json");
        SaveStudentToPath(student, path);
        return path;
    }

    public void SaveStudentToPath(StudentSnapshot student, string path)
    {
        ArgumentNullException.ThrowIfNull(student);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        var wrapper = new StudentJsonFile(student);
        File.WriteAllText(path, JsonSerializer.Serialize(wrapper, Options));
    }

    public StudentSnapshot LoadStudent(string path)
    {
        if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return new LegacyCsvImporter().LoadStudent(path);
        }

        var wrapper = JsonSerializer.Deserialize<StudentJsonFile>(File.ReadAllText(path), Options) ??
                      throw new InvalidDataException("Student json is empty.");
        if (!string.Equals(wrapper.FileType, StudentJsonFile.ExpectedFileType, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"'{path}' is not a BATL2 student json file.");
        }

        return wrapper.Student with { SourceAppVersion = wrapper.AppVersion };
    }

    public string SaveMission(MissionPlan mission, string directory)
    {
        ArgumentNullException.ThrowIfNull(mission);
        Directory.CreateDirectory(directory);
        var rawFileName = string.IsNullOrWhiteSpace(mission.Title) ? "mission" : mission.Title;
        var path = Path.Combine(directory, $"{SanitizeFileName(Path.GetFileNameWithoutExtension(rawFileName))}.json");
        SaveMissionToPath(mission, path);
        return path;
    }

    public void SaveMissionToPath(MissionPlan mission, string path)
    {
        ArgumentNullException.ThrowIfNull(mission);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
        var wrapper = new MissionJsonFile(MissionJsonDto.FromMission(mission));
        File.WriteAllText(path, JsonSerializer.Serialize(wrapper, Options));
    }

    public MissionPlan LoadMission(string path)
    {
        if (Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return new LegacyCsvImporter().LoadMission(path);
        }

        var wrapper = JsonSerializer.Deserialize<MissionJsonFile>(File.ReadAllText(path), Options) ??
                      throw new InvalidDataException("Mission json is empty.");
        if (!string.Equals(wrapper.FileType, MissionJsonFile.ExpectedFileType, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"'{path}' is not a BATL2 mission json file.");
        }

        var mission = wrapper.Mission.ToMission();
        mission.SourceAppVersion = wrapper.AppVersion;
        return mission;
    }

    private static string SanitizeFileName(string value)
    {
        var fileName = string.IsNullOrWhiteSpace(value) ? "batl2_file" : value.Trim();
        foreach (var invalidCharacter in Path.GetInvalidFileNameChars())
        {
            fileName = fileName.Replace(invalidCharacter, '_');
        }

        return fileName;
    }

    private sealed class StudentJsonFile
    {
        public const string ExpectedFileType = "batl2_student";

        public StudentJsonFile()
        {
        }

        public StudentJsonFile(StudentSnapshot student)
        {
            AppVersion = BatLAppVersion.Current;
            Student = student;
        }

        [JsonPropertyName("app_version")]
        public string AppVersion { get; init; } = string.Empty;

        [JsonPropertyName("file_type")]
        public string FileType { get; init; } = ExpectedFileType;

        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; } = 1;

        [JsonPropertyName("student")]
        public StudentSnapshot Student { get; init; } = StudentSnapshot.Minimal("new_student", "New Student", 3);
    }

    private sealed class MissionJsonFile
    {
        public const string ExpectedFileType = "batl2_mission";

        public MissionJsonFile()
        {
        }

        public MissionJsonFile(MissionJsonDto mission)
        {
            AppVersion = BatLAppVersion.Current;
            Mission = mission;
        }

        [JsonPropertyName("app_version")]
        public string AppVersion { get; init; } = string.Empty;

        [JsonPropertyName("file_type")]
        public string FileType { get; init; } = ExpectedFileType;

        [JsonPropertyName("schema_version")]
        public int SchemaVersion { get; init; } = 2;

        [JsonPropertyName("mission")]
        public MissionJsonDto Mission { get; init; } = new();
    }

    private sealed class MissionJsonDto
    {
        [JsonPropertyName("title")]
        public string Title { get; init; } = "Untitled Mission";

        [JsonPropertyName("duration_seconds")]
        public double? DurationSeconds { get; init; }

        [JsonPropertyName("initial_cost_delay_seconds")]
        public double? InitialCostDelaySeconds { get; init; }

        [JsonPropertyName("is_unrestricted_battle")]
        public bool? IsUnrestrictedBattle { get; init; }

        [JsonPropertyName("max_cost")]
        public double MaxCost { get; init; } = 10;

        [JsonPropertyName("note")]
        public string Note { get; init; } = string.Empty;

        [JsonPropertyName("stage_mechanics_json")]
        public string? StageMechanicsJson { get; init; }

        [JsonPropertyName("main_enemy")]
        public EnemySnapshot? MainEnemy { get; init; }

        [JsonPropertyName("stage_profile_snapshot")]
        public EnemyProfile? StageProfileSnapshot { get; init; }

        [JsonPropertyName("students")]
        public List<StudentSnapshot> Students { get; init; } = [];

        [JsonPropertyName("initial_card_order_student_ids")]
        public List<string> InitialCardOrderStudentIds { get; init; } = [];

        [JsonPropertyName("compact_student_ids")]
        public List<string> CompactStudentIds { get; init; } = [];

        [JsonPropertyName("other_units")]
        public List<EnemySnapshot>? OtherUnits { get; init; }

        [JsonPropertyName("skill_casts")]
        public List<SkillCastJsonDto> SkillCasts { get; init; } = [];

        [JsonPropertyName("events")]
        public List<MissionEventJsonDto> Events { get; init; } = [];

        [JsonPropertyName("cost_checkpoints")]
        public List<CostCheckpointJsonDto> CostCheckpoints { get; init; } = [];

        [JsonPropertyName("direct_cost_changes")]
        public List<DirectCostChangeJsonDto> DirectCostChanges { get; init; } = [];

        [JsonPropertyName("stage_mechanic_changes")]
        public List<StageMechanicChangeJsonDto> StageMechanicChanges { get; init; } = [];

        [JsonPropertyName("student_mechanic_triggers")]
        public List<StudentMechanicTriggerJsonDto> StudentMechanicTriggers { get; init; } = [];

        [JsonPropertyName("suppressed_automatic_stage_mechanic_ids")]
        public List<string> SuppressedAutomaticStageMechanicIds { get; init; } = [];

        public static MissionJsonDto FromMission(MissionPlan mission) => new()
        {
            Title = mission.Title,
            MaxCost = mission.MaxCost,
            Note = mission.Note,
            StageProfileSnapshot = CreateStageProfileSnapshot(mission),
            Students = mission.Students.ToList(),
            InitialCardOrderStudentIds = mission.InitialCardOrderStudentIds.ToList(),
            CompactStudentIds = mission.CompactStudentIds.ToList(),
            SkillCasts = mission.SkillCasts.Select(SkillCastJsonDto.FromDomain).ToList(),
            Events = mission.Events.Select(MissionEventJsonDto.FromDomain).ToList(),
            CostCheckpoints = mission.CostCheckpoints.Select(CostCheckpointJsonDto.FromDomain).ToList(),
            DirectCostChanges = mission.DirectCostChanges.Select(DirectCostChangeJsonDto.FromDomain).ToList(),
            StageMechanicChanges = mission.StageMechanicChanges.Select(StageMechanicChangeJsonDto.FromDomain).ToList(),
            StudentMechanicTriggers = mission.StudentMechanicTriggers.Select(StudentMechanicTriggerJsonDto.FromDomain).ToList(),
            SuppressedAutomaticStageMechanicIds = mission.SuppressedAutomaticStageMechanicIds.ToList()
        };

        public MissionPlan ToMission()
        {
            var durationSeconds = StageProfileSnapshot?.BattleTimeSeconds ?? DurationSeconds ?? 240;
            var initialCostDelaySeconds = StageProfileSnapshot?.InitialCostDelaySeconds ?? InitialCostDelaySeconds ?? 0;
            var isUnrestrictedBattle = StageProfileSnapshot?.IsUnrestrictedBattle ?? IsUnrestrictedBattle ?? false;
            var mechanicsJson = StageProfileSnapshot?.MechanicsJson ?? StageMechanicsJson ?? StageMechanicsCodec.DefaultJson;
            var mainEnemy = StageProfileSnapshot is { } stage
                ? EnemySnapshot.Main(stage.MainEnemyName, stage.MainEnemyImagePath, stage.CommonName)
                : MainEnemy;
            var mission = new MissionPlan
            {
                Title = Title,
                Duration = TimeTick.FromSeconds(Math.Max(0, durationSeconds)),
                InitialCostDelay = TimeTick.FromSeconds(Math.Clamp(initialCostDelaySeconds, 0, Math.Max(0, durationSeconds))),
                IsUnrestrictedBattle = isUnrestrictedBattle,
                MaxCost = MaxCost,
                Note = Note,
                StageMechanicsJson = string.IsNullOrWhiteSpace(mechanicsJson)
                    ? StageMechanicsCodec.DefaultJson
                    : mechanicsJson,
                MainEnemy = mainEnemy,
                StageProfileSnapshot = StageProfileSnapshot
            };
            mission.Students.AddRange(Students);
            mission.InitialCardOrderStudentIds.AddRange(InitialCardOrderStudentIds.Where(item => !string.IsNullOrWhiteSpace(item)));
            foreach (var studentId in CompactStudentIds.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                mission.CompactStudentIds.Add(studentId);
            }
            if (StageProfileSnapshot is { } stageProfile)
            {
                mission.OtherUnits.AddRange(stageProfile.OtherUnits
                    .Where(unit => !string.IsNullOrWhiteSpace(unit.Name))
                    .Select((unit, index) => new EnemySnapshot(
                        string.IsNullOrWhiteSpace(unit.Id) ? $"stage-unit-{index + 1}" : unit.Id,
                        unit.Name)));
            }
            else
            {
                mission.OtherUnits.AddRange(OtherUnits ?? []);
                mission.StageProfileSnapshot = CreateStageProfileSnapshot(mission);
            }
            mission.SkillCasts.AddRange(SkillCasts.Select(item => item.ToDomain()));
            mission.Events.AddRange(Events.Select(item => item.ToDomain()));
            mission.CostCheckpoints.AddRange(CostCheckpoints.Select(item => item.ToDomain()));
            mission.DirectCostChanges.AddRange(DirectCostChanges.Select(item => item.ToDomain()));
            mission.StageMechanicChanges.AddRange(StageMechanicChanges.Select(item => item.ToDomain()));
            mission.StudentMechanicTriggers.AddRange(StudentMechanicTriggers.Select(item => item.ToDomain()));
            foreach (var id in SuppressedAutomaticStageMechanicIds.Where(item => !string.IsNullOrWhiteSpace(item)))
            {
                mission.SuppressedAutomaticStageMechanicIds.Add(id);
            }
            return mission;
        }

        private static EnemyProfile CreateStageProfileSnapshot(MissionPlan mission)
        {
            if (mission.StageProfileSnapshot is { } snapshot)
            {
                return new EnemyProfile
                {
                    AppVersion = BatLAppVersion.Current,
                    SchemaVersion = snapshot.SchemaVersion,
                    FileName = snapshot.FileName,
                    MainEnemyName = snapshot.MainEnemyName,
                    MainEnemyImagePath = snapshot.MainEnemyImagePath,
                    CommonName = snapshot.CommonName,
                    ArmorType = snapshot.ArmorType,
                    BattleTimeSeconds = snapshot.BattleTimeSeconds,
                    InitialCostDelaySeconds = snapshot.InitialCostDelaySeconds,
                    IsUnrestrictedBattle = snapshot.IsUnrestrictedBattle,
                    OtherUnits = snapshot.OtherUnits.Select(unit => new StageOtherUnitProfile
                    {
                        Id = unit.Id,
                        Name = unit.Name,
                        Kind = unit.Kind,
                        IsTemplateGenerated = unit.IsTemplateGenerated
                    }).ToList(),
                    Note = snapshot.Note,
                    MechanicsJson = snapshot.MechanicsJson,
                    SpecialMechanicId = snapshot.SpecialMechanicId
                };
            }

            return new EnemyProfile
            {
                AppVersion = BatLAppVersion.Current,
                FileName = string.IsNullOrWhiteSpace(mission.MainEnemy?.DisplayName)
                    ? "embedded_stage"
                    : mission.MainEnemy.DisplayName,
                MainEnemyName = mission.MainEnemy?.DisplayName ?? string.Empty,
                MainEnemyImagePath = mission.MainEnemy?.ImagePath ?? string.Empty,
                CommonName = mission.MainEnemy?.CommonName ?? string.Empty,
                BattleTimeSeconds = mission.Duration.TotalSeconds,
                InitialCostDelaySeconds = mission.InitialCostDelay.TotalSeconds,
                IsUnrestrictedBattle = mission.IsUnrestrictedBattle,
                OtherUnits = mission.OtherUnits.Select(unit => new StageOtherUnitProfile
                {
                    Id = unit.Id,
                    Name = unit.DisplayName,
                    Kind = StageOtherUnitKind.Enemy
                }).ToList(),
                MechanicsJson = mission.StageMechanicsJson,
                SpecialMechanicId = StageMechanicsCodec.DetectTemplateId(mission.StageMechanicsJson)
            };
        }
    }

    private sealed record SkillCastJsonDto(
        string StudentId,
        SkillKind Kind,
        double CastTimeSeconds,
        UnitRef Target,
        int? CostOverride,
        SkillEffectKind? EffectKind,
        string Note,
        string Id,
        string ExOptionId,
        IReadOnlyList<UnitRef>? EffectTargets,
        bool? IsCopiedCard = null,
        bool? IsCostManualOverride = null)
    {
        public static SkillCastJsonDto FromDomain(SkillCast cast) => new(
            cast.StudentId,
            cast.Kind,
            cast.CastTime.TotalSeconds,
            cast.Target,
            cast.CostOverride,
            cast.EffectKind,
            cast.Note,
            cast.Id,
            cast.ExOptionId,
            cast.EffectTargets,
            cast.IsCopiedCard,
            cast.Kind == SkillKind.Ex ? cast.IsCostManualOverride : null);

        public SkillCast ToDomain() => new(
            StudentId,
            Kind,
            TimeTick.FromSeconds(Math.Max(0, CastTimeSeconds)),
            Target,
            CostOverride,
            EffectKind,
            Note,
            Id,
            ExOptionId,
            EffectTargets,
            IsCopiedCard,
            IsCostManualOverride ?? CostOverride.HasValue);
    }

    private sealed record MissionEventJsonDto(double StartSeconds, double EndSeconds, string Note, string Id)
    {
        public static MissionEventJsonDto FromDomain(MissionEvent item) => new(
            item.StartTime.TotalSeconds,
            item.EndTime.TotalSeconds,
            item.Note,
            item.Id);

        public MissionEvent ToDomain() => new(
            TimeTick.FromSeconds(Math.Max(0, StartSeconds)),
            TimeTick.FromSeconds(Math.Max(0, EndSeconds)),
            Note,
            Id);
    }

    private sealed record CostCheckpointJsonDto(
        double TimeSeconds,
        double RecoveryPerSecond,
        string Id,
        string Source = "")
    {
        public static CostCheckpointJsonDto FromDomain(CostCheckpoint item) => new(
            item.Time.TotalSeconds,
            item.RecoveryPerSecond,
            item.Id,
            item.Source);

        public CostCheckpoint ToDomain() => new(
            TimeTick.FromSeconds(Math.Max(0, TimeSeconds)),
            RecoveryPerSecond,
            Id,
            string.IsNullOrWhiteSpace(Source) ? "旧作战计划数据" : Source);
    }

    private sealed record DirectCostChangeJsonDto(
        double TimeSeconds,
        double Amount,
        string Note,
        string Id,
        string Source = "")
    {
        public static DirectCostChangeJsonDto FromDomain(DirectCostChange item) => new(
            item.Time.TotalSeconds,
            item.Amount,
            item.Note,
            item.Id,
            item.Source);

        public DirectCostChange ToDomain() => new(
            TimeTick.FromSeconds(Math.Max(0, TimeSeconds)),
            Amount,
            Note,
            Id,
            string.IsNullOrWhiteSpace(Source) ? "旧作战计划数据" : Source);
    }

    private sealed record StageMechanicChangeJsonDto(
        string MechanismId,
        double StartSeconds,
        double? EndSeconds,
        bool LinkStartAndEnd,
        string Id,
        string Note,
        string SourceSkillId = "",
        bool IsTimeOverridden = false,
        UnitRef? Target = null)
    {
        public static StageMechanicChangeJsonDto FromDomain(StageMechanicChangePoint item) => new(
            item.MechanismId,
            item.StartTime.TotalSeconds,
            item.EndTime?.TotalSeconds,
            item.LinkStartAndEnd,
            item.Id,
            item.Note,
            item.SourceSkillId,
            item.IsTimeOverridden,
            item.Target);

        public StageMechanicChangePoint ToDomain() => new(
            MechanismId,
            TimeTick.FromSeconds(Math.Max(0, StartSeconds)),
            EndSeconds is { } endSeconds ? TimeTick.FromSeconds(Math.Max(0, endSeconds)) : null,
            LinkStartAndEnd,
            Id,
            Note,
            SourceSkillId,
            IsTimeOverridden)
        {
            Target = Target
        };
    }

    private sealed record StudentMechanicTriggerJsonDto(
        string StudentId,
        string RuleId,
        double TimeSeconds,
        string Id,
        string Note)
    {
        public static StudentMechanicTriggerJsonDto FromDomain(StudentMechanicTriggerPoint item) => new(
            item.StudentId,
            item.RuleId,
            item.Time.TotalSeconds,
            item.Id,
            item.Note);

        public StudentMechanicTriggerPoint ToDomain() => new(
            StudentId,
            RuleId,
            TimeTick.FromSeconds(Math.Max(0, TimeSeconds)),
            Id,
            Note);
    }
}
