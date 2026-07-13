namespace BATL2.Desktop.ViewModels;

using System;
using System.ComponentModel;
using System.IO;
using System.Reflection;
using BATL2.Core.Domain;
using BATL2.Core.Import;
using BATL2.Desktop.Services;

public partial class MainWindowViewModel : ViewModelBase
{
    private static readonly string WorkspaceRoot = WorkspacePaths.Root;
    private static readonly string AppVersion = ResolveAppVersion();
    private MissionPageViewModel _mission = MissionPageViewModel.CreateDefault();
    private string _notificationMessage = string.Empty;
    private bool _isDarkMode = true;

    public MainWindowViewModel()
    {
        StudentEditor.PropertyChanged += OnStudentEditorPropertyChanged;
        EnemyEditor.PropertyChanged += OnEnemyEditorPropertyChanged;
        WireMission(_mission);
    }

    public string VersionText { get; } = $"v{AppVersion}";

    public string Title { get; } = $"BATL2 v{AppVersion}";

    public string WindowTitle { get; } = $"BATL2 v{AppVersion}";

    public string WelcomeTitle { get; } = $"欢迎使用 BATL2 v{AppVersion}";

    public bool IsDarkMode
    {
        get => _isDarkMode;
        set
        {
            if (SetProperty(ref _isDarkMode, value))
            {
                OnPropertyChanged(nameof(IsLightMode));
            }
        }
    }

    public bool IsLightMode => !IsDarkMode;

    public StudentEditorViewModel StudentEditor { get; } = StudentEditorViewModel.CreateDefault(WorkspaceRoot);

    public EnemyEditorViewModel EnemyEditor { get; } = EnemyEditorViewModel.CreateDefault(WorkspaceRoot);

    public MissionPageViewModel Mission
    {
        get => _mission;
        private set => SetProperty(ref _mission, value);
    }

    public string NotificationMessage
    {
        get => _notificationMessage;
        private set => SetProperty(ref _notificationMessage, value);
    }

    public string WelcomeText { get; } =
        "BATL2 是面向《蔚蓝档案》作业规划与复盘的时间轴工具，支持手动编辑作战计划、费用轴计算、关卡与学生特殊机制，以及由 LLM 辅助的文字轴导入。\n\n" +
        "核心用途是规划和核对 EX 技能的释放顺序与精确时间点；费用变化、技能目标、Buff 区间、NS、受击和关卡事件等信息用于辅助判断这条技能轴是否可执行。";

    public string QuickStartText { get; } =
        "1. 在“学生创建/编辑”中建立或读取学生文件，确认技能数据、默认目标、定位和特殊机制。\n" +
        "2. 在“关卡创建/编辑”中建立关卡文件并配置敌人、战斗时间和特殊机制，然后在“作战计划”中读取该关卡。\n" +
        "3. 配置队伍后，可以在控制台手动添加或拖入 EX、费用节点与事件，也可以使用“作业导入”解析文字轴。文字轴导入需要用户自行填写 DeepSeek API Key，由 LLM 辅助解析并需要人工确认；当前仍为实验功能，复杂或不规范作业可能识别错误。\n" +
        "4. 检查 EX 顺序、时间点、费用曲线、技能目标与 Buff 区间，确认可执行后保存作战计划。";

    public string HelpText { get; } =
        "【时间轴操作】\n" +
        "• 鼠标滚轮缩放时间轴，缩放中心跟随指针；在左侧学生列表上滚轮可纵向滚动。\n" +
        "• 右键拖动时间轴可横向平移；左键拖动技能、事件和费用节点可调整时间。吸附精度随缩放自动变化。\n" +
        "• 单击对象可编辑属性或删除；Ctrl+Z 撤销，Ctrl+Y 重做。学生头像也可拖动排序。\n\n" +
        "【关卡、费用与特殊机制】\n" +
        "• EX/NS 可分别配置 1–5 个效果；同一次释放中的伤害、Buff 等效果可以使用不同前摇和持续时间，并会分别显示在时间轴中。\n" +
        "• 先在关卡创建页保存关卡文件，再由作战计划读取。固定时间的关卡机制会自动生成变化点，并参与 Buff 与费用轴计算。\n" +
        "• 一键自动设置会按学生基础回费率、学生/关卡 JSON 机制和 EX Buff 区间重建费用轴，并替换现有费用节点；该操作可以撤销。\n" +
        "• 机制下拉框用于生成模板，实际计算依据是 JSON 中可识别的规则和参数。自行编辑后请检查悬浮信息与费用结果。\n\n" +
        "【文字轴导入】\n" +
        "• 作业导入会先进行本地预处理和简称映射确认，再调用 DeepSeek 解析，最后由用户确认候选项。不要未经检查直接采用模型结果。\n" +
        "• API Key 由用户自行提供；仅在勾选“记住 API Key”时保存到本机。该功能仍在完善中，特殊写法、目标与触发条件可能需要手动修正。\n\n" +
        "【文件与兼容】\n" +
        "• 当前学生、关卡和作战计划均以 JSON 保存。作战计划内包含学生与关卡快照；修改本地资料文件不会自动改写已经保存的计划。\n" +
        "• 旧版 BATL 的 CSV 学生文件和作战计划仍可读取，但旧字段与当前数据结构、技能和特殊机制可能不完全适配，请读取后检查并另存为 JSON。\n" +
        "• “替换学生”会迁移原学生的技能时间、目标和备注，并按新学生数据重新计算 Buff；操作前后均可撤销。\n" +
        "• 保存、覆盖、清空或自动重建前请确认底部通知栏；较长通知可悬浮查看全文。";

    public string AboutText { get; } =
        "BATL2摸轴工具，来助你成为总力战高手！\n" +
        $"BATL2 v{AppVersion}\n" +
        "BA TimeLiner 2\n" +
        "用于规划、检查和分享《蔚蓝档案》EX 技能释放轴。\n" +
        "基于 Avalonia 与 .NET 构建；包含时间轴编辑、费用计算、特殊机制配置和实验性的 LLM 文字轴导入。";

    public string DebugText { get; } =
        "Debug placeholder. Current verification is covered by importer tests and solution build.";

    public bool LoadMissionFromFile(string path)
    {
        using var operation = DiagnosticLog.Begin("LoadMissionFromFile", $"path={path}");
        try
        {
            DiagnosticLog.Write("LoadMissionFromFile: decoding file");
            var plan = new BatLJsonFileCodec().LoadMission(path);
            DiagnosticLog.Write(
                $"LoadMissionFromFile: decoded | duration={plan.Duration.TotalSeconds:0.###}; " +
                $"students={plan.Students.Count}; skills={plan.SkillCasts.Count}; events={plan.Events.Count}; " +
                $"costNodes={plan.CostCheckpoints.Count}; directChanges={plan.DirectCostChanges.Count}; " +
                $"stageChanges={plan.StageMechanicChanges.Count}");
            DiagnosticLog.Write("LoadMissionFromFile: constructing MissionPageViewModel");
            var newMission = new MissionPageViewModel(plan, path);
            DiagnosticLog.Write("LoadMissionFromFile: MissionPageViewModel constructed");
            UnwireMission(Mission);
            DiagnosticLog.Write("LoadMissionFromFile: assigning Mission property");
            Mission = newMission;
            DiagnosticLog.Write("LoadMissionFromFile: Mission property assigned");
            WireMission(Mission);
            var versionNotice = Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
                ? BatLAppVersion.BuildMismatchNotice(plan.SourceAppVersion)
                : string.Empty;
            SetNotification($"已读取作战计划：{path}{versionNotice}");
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.WriteException("LoadMissionFromFile", ex);
            SetNotification($"读取失败：{ex.Message}");
            return false;
        }
    }

    private static string ResolveAppVersion()
    {
        var informational = typeof(MainWindowViewModel).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational.Split('+', 2)[0];
        }

        return typeof(MainWindowViewModel).Assembly.GetName().Version is { } version
            ? $"{version.Major}.{version.Minor}.{version.Build}"
            : "0.0.0";
    }

    public void SetNotification(string? message)
    {
        if (!string.IsNullOrWhiteSpace(message))
        {
            NotificationMessage = message;
            DiagnosticLog.WriteUserAction("Notification", message.Replace(Environment.NewLine, " "));
        }
    }

    private void WireMission(MissionPageViewModel mission) => mission.PropertyChanged += OnMissionPropertyChanged;

    private void UnwireMission(MissionPageViewModel mission) => mission.PropertyChanged -= OnMissionPropertyChanged;

    private void OnMissionPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(MissionPageViewModel.OperationStatus))
        {
            SetNotification(Mission.OperationStatus);
        }
    }

    private void OnStudentEditorPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(StudentEditorViewModel.SaveStatus))
        {
            SetNotification(StudentEditor.SaveStatus);
        }
    }

    private void OnEnemyEditorPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(EnemyEditorViewModel.SaveStatus))
        {
            SetNotification(EnemyEditor.SaveStatus);
        }
    }
}
