using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>One content document a reviewed preparation read, with its source before any change.</summary>
public sealed record PreparationDocument( string Path, string Before );

/// <summary>A place a reviewed preparation leaves as written, such as a foreign word, with the reason.</summary>
public sealed record PreparationNote( string Path, string Text, string Reason );

/// <summary>
/// One change a reviewed preparation proposes. Its source edits are written together: there is more than one only when
/// markup splits the changed text, as in a word with an emphasized ending. <see cref="Before"/> and <see cref="After"/>
/// are the source from the first edit to the end of the last one, before and with the change.
/// </summary>
public sealed record PreparationChange<TFinding>( int Number, string Path, ImmutableArray<SourceCleanupChange> Edits, string Before, string After, TFinding Finding )
{
    public int Start => Edits[ 0 ].Start;

    public int End => Edits[ ^ 1 ].Start + Edits[ ^ 1 ].Length;
}

/// <summary>
/// The immutable result of a reviewed preparation over copies of the Revision's content documents, such as text
/// normalization (#451) or OCR heuristics (#452): the options it ran with, the documents it read, its numbered changes
/// in document and source order and the places it left as written. Unlike transform rules, no change reads another,
/// so any subset of the changes can be accepted. A preview changes nothing; accepting returns copies of the sources.
/// </summary>
public sealed class PreparationPreview<TOptions, TFinding> : ITransformPreview
{
    private EditingSession? Owner { get; }

    EditingSession? ITransformPreview.Owner => Owner;

    public TOptions Options { get; }

    public ImmutableArray<PreparationDocument> Documents { get; }

    public ImmutableArray<PreparationChange<TFinding>> Changes { get; }

    public ImmutableArray<PreparationNote> Notes { get; }

    /// <summary>The number of documents at least one change edits.</summary>
    public int ChangedDocuments => Changes.Select( change => change.Path ).Distinct( StringComparer.Ordinal ).Count();

    private PreparationPreview( EditingSession? owner, TOptions options, ImmutableArray<PreparationDocument> documents, ImmutableArray<PreparationChange<TFinding>> changes,
        ImmutableArray<PreparationNote> notes )
    {
        Owner = owner;
        Options = options;
        Documents = documents;
        Changes = changes;
        Notes = notes;
    }

    /// <summary>
    /// Writes the accepted changes as one undoable step of the session whose Revision this preview read. Every document it
    /// changes must still read as it did, or nothing is written.
    /// </summary>
    /// <returns>The documents written, with their source before and after.</returns>
    /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session.</exception>
    public Task<ImmutableArray<SourceFileTransformation>> ApplyAsync( EditingSession session, IEnumerable<int> accepted, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( session );
        ArgumentNullException.ThrowIfNull( accepted );
        return RevisionTransforms.ApplyAcceptedAsync( session, this, accepted, ct );
    }

    /// <summary>Numbers the proposed changes in the order of their documents, then by source offset.</summary>
    /// <param name="owner">The session whose Revision the preparation read, or null for a preview of loose sources.</param>
    /// <param name="options">The options the preparation ran with.</param>
    /// <param name="documents">The content documents the preparation read, in their order, each with its source before any change.</param>
    /// <param name="proposed">Each document's changes as source edits that are written together, with what the change is.</param>
    /// <param name="notes">The places the preparation leaves as written, each with its reason.</param>
    /// <exception cref="BookOperationRefusedException">The run proposes more changes than one preview lists.</exception>
    internal static PreparationPreview<TOptions, TFinding> Create( EditingSession? owner, TOptions options, IEnumerable<PreparationDocument> documents,
        IEnumerable<( string Path, ImmutableArray<SourceCleanupChange> Edits, TFinding Finding )> proposed, IEnumerable<PreparationNote> notes )
    {
        ImmutableArray<PreparationDocument> read = [ .. documents ];
        var order = read.Select( ( document, index ) => ( document.Path, index ) ).ToDictionary( entry => entry.Path, entry => entry.index, StringComparer.Ordinal );
        var sorted = proposed
            .Where( change => !change.Edits.IsEmpty )
            .OrderBy( change => order[ change.Path ] )
            .ThenBy( change => change.Edits[ 0 ].Start )
            .ToArray();
        if ( sorted.Length > TextReview.MaximumEntries )
        {
            throw new BookOperationRefusedException( TypographyErrors.TypographyChangeLimit );
        }

        var changes = sorted.Select( ( change, index ) => Numbered( index + 1, read[ order[ change.Path ] ].Before, change.Path, change.Edits, change.Finding ) );
        return new( owner, options, read, [ .. changes ], [ .. notes ] );
    }

    private static PreparationChange<TFinding> Numbered( int number, string source, string path, ImmutableArray<SourceCleanupChange> edits, TFinding finding )
    {
        var start = edits[ 0 ].Start;
        var end = edits[ ^ 1 ].Start + edits[ ^ 1 ].Length;
        var after = SourceText.Splice( source[ start .. end ], edits.Select( edit => ( edit.Start - start, edit.Length, edit.After ) ) );
        return new( number, path, edits, source[ start .. end ], after, finding );
    }

    public ImmutableArray<SourceFileTransformation> AcceptAll( CancellationToken ct = default ) => Accept( Changes.Select( change => change.Number ), ct );

    /// <summary>The documents the accepted changes edit, each with its source before and after, in document order.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A number names no change of this preview.</exception>
    /// <exception cref="InvalidDataException">The accepted changes would leave a document that is not well-formed XHTML.</exception>
    public ImmutableArray<SourceFileTransformation> Accept( IEnumerable<int> numbers, CancellationToken ct = default )
    {
        var accepted = numbers.Distinct().Select( Change ).ToLookup( change => change.Path, StringComparer.Ordinal );
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        foreach ( var document in Documents.Where( document => accepted.Contains( document.Path ) ) )
        {
            ct.ThrowIfCancellationRequested();
            var written = SourceCleanupPreview.Apply( document.Before, accepted[ document.Path ].SelectMany( change => change.Edits ), ct );
            files.Add( new( document.Path, document.Before, written.After, [ written ] ) );
        }

        return files.ToImmutable();
    }

    /// <exception cref="ArgumentOutOfRangeException">The number names no change of this preview.</exception>
    internal PreparationChange<TFinding> Change( int number )
    {
        ArgumentOutOfRangeException.ThrowIfLessThan( number, 1 );
        ArgumentOutOfRangeException.ThrowIfGreaterThan( number, Changes.Length );
        return Changes[ number - 1 ];
    }

    /// <summary>The source edits of one finding, grouped so that edits only markup separates stay one change.</summary>
    /// <param name="edits">Edits in source order, as a text review lists them.</param>
    /// <param name="source">The source the edits read.</param>
    internal static IEnumerable<ImmutableArray<SourceCleanupChange>> GroupSplitByMarkup( string source, IReadOnlyList<SourceCleanupChange> edits )
    {
        var group = ImmutableArray.CreateBuilder<SourceCleanupChange>();
        foreach ( var edit in edits )
        {
            if ( group.Count > 0 && !OnlyMarkupBetween( source, group[ ^ 1 ].Start + group[ ^ 1 ].Length, edit.Start ) )
            {
                yield return group.ToImmutable();
                group.Clear();
            }

            group.Add( edit );
        }

        if ( group.Count > 0 )
        {
            yield return group.ToImmutable();
        }
    }

    /// <summary>Whether the source between two edits is one or more tags and nothing else, so that the edits change one piece of text.</summary>
    private static bool OnlyMarkupBetween( string source, int end, int start )
    {
        if ( start <= end || source[ end ] != '<' || source[ start - 1 ] != '>' )
            return false;
        for ( var index = end; index < start; index ++ )
        {
            var close = source.IndexOf( '>', index );
            if ( source[ index ] != '<' || close < 0 || close >= start )
                return false;
            index = close;
        }

        return true;
    }
}

/// <summary>Creates selections over a preview; the type arguments follow from the preview.</summary>
public static class PreparationSelection
{
    /// <summary>Every change of the preview accepted, as the run proposes them.</summary>
    public static PreparationSelection<TOptions, TFinding> All<TOptions, TFinding>( PreparationPreview<TOptions, TFinding> preview )
    {
        ArgumentNullException.ThrowIfNull( preview );
        return new( preview, [ .. preview.Changes.Select( change => change.Number ) ] );
    }
}

/// <summary>
/// The changes of one reviewed preparation a reviewer accepts. Its changes are independent, so accepting or rejecting one
/// leaves every other as it was. Each edit returns a new selection.
/// </summary>
public sealed class PreparationSelection<TOptions, TFinding> : ITransformSelection<PreparationSelection<TOptions, TFinding>>
{
    public PreparationPreview<TOptions, TFinding> Preview { get; }

    public ImmutableSortedSet<int> Accepted { get; }

    internal PreparationSelection( PreparationPreview<TOptions, TFinding> preview, ImmutableSortedSet<int> accepted )
    {
        Preview = preview;
        Accepted = accepted;
    }

    public int ChangeCount => Preview.Changes.Length;

    public bool IsAccepted( int number ) => Accepted.Contains( number );

    public PreparationSelection<TOptions, TFinding> Accept( int number ) => new( Preview, Accepted.Add( Preview.Change( number ).Number ) );

    public PreparationSelection<TOptions, TFinding> Reject( int number ) => new( Preview, Accepted.Remove( Preview.Change( number ).Number ) );

    public PreparationSelection<TOptions, TFinding> WithAll( bool accepted ) => accepted ? PreparationSelection.All( Preview ) : new( Preview, [] );

    /// <summary>A reviewed preparation has no rules of its own to count changes for.</summary>
    public ( int Changes, int Matches )? Found( string ruleId ) => null;

    /// <summary>
    /// The change in its source, with <paramref name="context"/> characters on each side: before any change and as the
    /// accepted changes of its document leave it.
    /// </summary>
    public TextTransformComparison Compare( int number, int context, CancellationToken ct = default )
    {
        ArgumentOutOfRangeException.ThrowIfNegative( context );
        var change = Preview.Change( number );
        var document = Preview.Documents.First( candidate => candidate.Path == change.Path );
        var accepted = Accepted.Select( Preview.Change ).Where( other => other.Path == change.Path ).ToArray();
        var after = accepted.Length == 0 ? document.Before : Preview.Accept( accepted.Select( other => other.Number ), ct )[ 0 ].After;
        var shift = accepted
            .Where( other => other.End <= change.Start && other.Number != number )
            .Sum( other => other.After.Length - other.Before.Length );
        var length = IsAccepted( number ) ? change.After.Length : change.Before.Length;
        var ( before, beforeChange ) = TextTransformSelection.Excerpt( document.Before, change.Start, change.End, context );
        var ( shown, afterChange ) = TextTransformSelection.Excerpt( after, change.Start + shift, change.Start + shift + length, context );
        return new( change.Path, IsAccepted( number ), before, beforeChange, shown, afterChange );
    }
}
