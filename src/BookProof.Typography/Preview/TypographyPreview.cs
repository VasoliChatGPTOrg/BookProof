namespace Vipl.BookProof.Typography;

public sealed record TypographyChange( TypographyRule Rule, string Language, string Before, string After, string Context );

/// <summary>A source-bound immutable preview whose sequential text edits retain an original selection map.</summary>
public sealed class TypographyPreview
{
    public string Before { get; }
    public string After { get; }
    public TypographyOptions Options { get; }
    public ImmutableArray<TypographyChange> Changes { get; }

    private readonly ImmutableArray<SourceCleanupPreview> _passes;

    internal TypographyPreview( string source, string after, TypographyOptions options, IEnumerable<TypographyChange> changes, IEnumerable<SourceCleanupPreview> passes )
    {
        Before = source;
        After = after;
        Options = options;
        Changes = [ .. changes ];
        _passes = [ .. passes ];
    }

    private int MapOffset( int offset ) => _passes.Aggregate( offset, ( mapped, pass ) => pass.MapOffset( mapped ) );

    public SourceStructureResult Result( int anchor, int active ) => new( After, MapOffset( anchor ), MapOffset( active ) );
}
