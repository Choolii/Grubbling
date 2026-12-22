namespace Grubbling.HomeModel;

public sealed record HomeRoom
{
    public string Name { get; init; } = string.Empty;

    public List<HomeDevice> Devices { get; init; } = [];
}
