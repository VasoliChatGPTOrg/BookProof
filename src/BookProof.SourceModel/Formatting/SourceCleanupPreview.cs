namespace Vipl.BookProof.SourceModel;

public sealed record SourceCleanupChange( int Start, int Length, string Before, string After, string Description )
{
    /// <summary>Why the author should review this change, or this place left unchanged, before relying on it; null when it is certain.</summary>
    public string? Warning { get; init; }
}

public sealed record SourceCleanupPreview( string Before, string After, IReadOnlyList<SourceCleanupChange> Changes )
{
    /// <summary>
    /// Places the preview leaves as written because any change there would be a guess, such as an unpaired quotation mark or a foreign
    /// word, in source order; each keeps its source text as both Before and After and gives the reason in its warning.
    /// </summary>
    public ImmutableArray<SourceCleanupChange> Unchanged { get; init; } = [];

    /// <summary>Applies edits to an XHTML source and refuses a result that is not well-formed XHTML.</summary>
    public static SourceCleanupPreview Apply( string source, IEnumerable<SourceCleanupChange> edits, CancellationToken cancellationToken = default )
    {
        var changes = edits.OrderBy( edit => edit.Start ).ToImmutableArray();
        var updated = SourceText.ApplyEdits( source, changes.Select( edit => ( edit.Start, edit.Length, edit.After ) ), cancellationToken );
        return new( source, updated, changes );
    }

    /// <summary>Applies edits to any text source, such as CSS or a package document, without treating the result as XHTML.</summary>
    internal static SourceCleanupPreview Splice( string source, IEnumerable<SourceCleanupChange> edits, CancellationToken cancellationToken = default )
    {
        var changes = edits.OrderBy( edit => edit.Start ).ToImmutableArray();
        var updated = SourceText.Splice( source, changes.Select( edit => ( edit.Start, edit.Length, edit.After ) ), cancellationToken );
        return new( source, updated, changes );
    }

    public SourceCleanupPreview SelectChanges( IReadOnlySet<int> selectedStarts ) =>
        Apply( Before, Changes.Where( change => selectedStarts.Contains( change.Start ) ) ) with
        {
            Unchanged = Unchanged
        };

    /// <summary>Where a position is after the changes; text that a change puts there stands before it.</summary>
    public int MapOffset( int offset ) => Map( offset, false );

    /// <summary>Where the end of a range is after the changes; text that a change puts there stands after it.</summary>
    public int MapEnd( int offset ) => Map( offset, true );

    private int Map( int offset, bool end )
    {
        var delta = 0;
        foreach ( var change in Changes )
        {
            if ( offset < change.Start || end && offset == change.Start )
                break;
            if ( offset < change.Start + change.Length )
                return change.Start + delta + Math.Min( offset - change.Start, change.After.Length );
            delta += change.After.Length - change.Length;
        }
        return Math.Clamp( offset + delta, 0, After.Length );
    }
}
