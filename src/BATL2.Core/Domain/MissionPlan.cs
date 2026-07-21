namespace BATL2.Core.Domain;

public sealed class MissionPlan
{
    private double _maxCost = 10;

    public string Title { get; set; } = "Untitled Mission";

    public string SourceAppVersion { get; set; } = string.Empty;

    public TimeTick Duration { get; set; } = TimeTick.FromSeconds(240);

    public TimeTick InitialCostDelay { get; set; } = TimeTick.Zero;

    public bool IsUnrestrictedBattle
    {
        get => _maxCost >= 20;
        set => _maxCost = value ? 20 : 10;
    }

    public string Note { get; set; } = string.Empty;

    public string StageMechanicsJson { get; set; } = StageMechanicsCodec.DefaultJson;

    public EnemyProfile? StageProfileSnapshot { get; set; }

    public EnemySnapshot? MainEnemy { get; set; }

    public List<StudentSnapshot> Students { get; } = [];

    public List<string> InitialCardOrderStudentIds { get; } = [];

    public HashSet<string> CompactStudentIds { get; } = [];

    public List<EnemySnapshot> OtherUnits { get; } = [];

    public List<SkillCast> SkillCasts { get; } = [];

    public List<MissionEvent> Events { get; } = [];

    public List<CostCheckpoint> CostCheckpoints { get; } = [];

    public List<DirectCostChange> DirectCostChanges { get; } = [];

    public List<StageMechanicChangePoint> StageMechanicChanges { get; } = [];

    public List<StudentMechanicTriggerPoint> StudentMechanicTriggers { get; } = [];

    public HashSet<string> SuppressedAutomaticStageMechanicIds { get; } = new(StringComparer.Ordinal);

    public double MaxCost
    {
        get => _maxCost;
        set => _maxCost = value;
    }
}
