namespace BATL2.Core.Domain;

public sealed record EnemySnapshot(
    string Id,
    string DisplayName,
    string ImagePath = "",
    string CommonName = "")
{
    public static EnemySnapshot Main(string displayName, string imagePath = "", string commonName = "") =>
        new("main-enemy", displayName, imagePath, commonName);
}
