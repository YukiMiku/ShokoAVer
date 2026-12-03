namespace ShokoAver.Jav;

public sealed record JavMovie(string Number, string ContentId, string Title,
    string[] Actors, string Maker, string Date, Uri? Cover, string Description,
    string[] Tags, int? DurationMinutes, string Source)
{
    public string Director { get; init; } = "";
    public string Label { get; init; } = "";
    public string Series { get; init; } = "";
    public string[] Samples { get; init; } = [];
    public double? Rating { get; init; }
    public string DetailUrl { get; init; } = "";
}

public interface IJavSource
{
    string Name { get; }
    Task<JavMovie?> FindAsync(string number, CancellationToken cancellationToken);
    Task<IReadOnlyList<JavMovie>> SearchAsync(string keyword, int limit, CancellationToken ct);
}

public sealed class JavSourceException(string code, int? status = null) : Exception(code)
{
    public string Code { get; } = code;
    public int? Status { get; } = status;
}
