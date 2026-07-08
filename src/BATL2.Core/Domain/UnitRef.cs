namespace BATL2.Core.Domain;

public sealed record UnitRef(UnitKind Kind, string Id)
{
    public static UnitRef Student(string id) => new(UnitKind.Student, id);

    public static UnitRef AllAllies() => new(UnitKind.AllAllies, "all-allies");

    public static UnitRef AllAlliesExceptSelf() => new(UnitKind.AllAlliesExceptSelf, "all-allies-except-self");

    public static UnitRef AllFrontAllies() => new(UnitKind.AllFrontAllies, "all-front-allies");

    public static UnitRef AllBackAllies() => new(UnitKind.AllBackAllies, "all-back-allies");

    public static UnitRef AllFrontAlliesExceptSelf() => new(UnitKind.AllFrontAlliesExceptSelf, "all-front-allies-except-self");

    public static UnitRef MainEnemy(string id = "main-enemy") => new(UnitKind.MainEnemy, id);

    public static UnitRef OtherUnit(string id) => new(UnitKind.OtherUnit, id);
}
