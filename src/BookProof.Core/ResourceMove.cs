namespace Vipl.BookProof.Core;

/// <summary>A run of the source of a resource.</summary>
public readonly record struct SourcePlace( string Path, int Start, int Length )
{
    public int End => Start + Length;

    /// <summary>Whether a range stands in this run.</summary>
    public bool Holds( int start, int end ) => Start <= start && end <= End;
}

/// <summary>Content that an edit took from one resource of a book to another: where it stood and where it stands now (#463).</summary>
public sealed record ResourceMove( SourcePlace From, SourcePlace To )
{
    /// <summary>The length that stands for all a resource holds.</summary>
    private const int Everything = int.MaxValue;

    /// <summary>The new ID of each element whose own one was taken where the content came to.</summary>
    public ImmutableDictionary<string, string> ChangedIds { get; init; } = ImmutableDictionary<string, string>.Empty;

    /// <summary>Whether the resource got another name and nothing else moved.</summary>
    public bool Renames => From.Length == Everything;

    /// <summary>The way back, which Undo takes.</summary>
    public ResourceMove Reversed => new( To, From );

    public static ResourceMove Rename( string from, string to ) => new( new( from, 0, Everything ), new( to, 0, Everything ) );
}
