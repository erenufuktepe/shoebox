namespace Shoebox.Core.Model;

public sealed record Place(string City, string? Admin1, string Country)
{
    public string Label => $"{City}, {Country}";
}
