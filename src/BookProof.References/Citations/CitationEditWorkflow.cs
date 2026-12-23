namespace Vipl.BookProof.References;

/// <summary>Source offsets captured by the active Code or Design editor before a citation dialog receives focus.</summary>
public sealed record CitationSourceRange( SourceBuffer Buffer, string Text, int Anchor, int Active );

/// <summary>A citation change may also need a new source selection if it inserted text or a block ID.</summary>
internal sealed record CitationEditResult( string Message, SourceStructureResult? Source = null, bool Changed = true );

/// <summary>Resolves and applies a dialog choice only in the revision and library that supplied it.</summary>
internal sealed class CitationEditWorkflow( Func<EditingSession?> current )
{
    public async Task<CitationEditResult?> InsertAsync( CitationSourceRange input, Func<CitationInsertionContext, Task<CitationInsertChoice?>> choose, CancellationToken ct )
    {
        if ( Capture() is not { } target )
            return null;
        var path = input.Buffer.Path;
        var context = await Task.Run( () => CitationInsertion.Describe( target.Library, target.Revision, path, input.Text, input.Anchor, input.Active, ct ), ct );
        if ( !Current( target ) || await choose( context ) is not { } choice )
            return null;
        if ( !Current( target ) )
            return new( ReferenceUiText.CitationInsertionContextChanged, Changed: false );

        var result = await target.Session.InsertCitationAsync( input.Buffer, input.Anchor, input.Active, choice.Placement, choice.Items, target.Library, ct );
        var text = target.Session.Project.Citations.Occurrences[ ^ 1 ].Anchor.Text;
        return new( ControlsText.Format( ReferenceUiText.CitationInserted, text, path ), result );
    }

    public async Task<CitationEditResult?> LinkAsync( CitationSourceRange input,
        Func<CitationLinkTarget, IReadOnlyList<BibliographicItem>, Task<CitationItem[]?>> choose,
        CancellationToken ct )
    {
        if ( Capture() is not { } target )
            return null;
        var path = input.Buffer.Path;
        var link = await Task.Run( () => CitationLinks.Describe( target.Revision, path, input.Text, input.Anchor, input.Active, ct ), ct );
        if ( !Current( target ) || await choose( link, target.Library.Items ) is not { Length: > 0 } items )
            return null;
        if ( !Current( target ) )
            return new( ReferenceUiText.CitationLinkContextChanged, Changed: false );

        var applied = await target.Session.LinkExistingCitationAsync( input.Buffer, input.Anchor, input.Active, [ .. items ], ct );
        var status = ControlsText.Format( ReferenceUiText.CitationLinked, link.Text, items.Length );
        if ( applied.NewId is null )
            return new( status );

        var text = target.Session.Project.After!.GetDocumentSource( path );
        var shift = text.Length - input.Text.Length;
        return new( status, new( text, input.Anchor + shift, input.Active + shift ) );
    }

    public async Task<CitationEditResult?> EditAsync( CitationSourceRange input,
        Func<CitationOccurrence, IReadOnlyList<BibliographicItem>, Task<CitationItem[]?>> choose,
        CancellationToken ct )
    {
        if ( Capture() is not { } target )
            return null;
        var occurrence = await Task.Run( () => CitationEditing.At( target.Library, target.Revision, input.Buffer.Path, input.Text, input.Anchor, input.Active, ct ), ct );
        if ( !Current( target ) )
            return null;
        return occurrence is null ? new( ReferenceUiText.SelectALinkedCitation, Changed: false ) : await EditAsync( target, occurrence, choose );
    }

    /// <summary>Edits the citation with this ID, wherever the caret is.</summary>
    public async Task<CitationEditResult?> EditAsync( Guid citation, Func<CitationOccurrence, IReadOnlyList<BibliographicItem>, Task<CitationItem[]?>> choose, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( Capture() is not { } target )
            return null;
        return Find( target, citation ) is { } occurrence ? await EditAsync( target, occurrence, choose ) : Gone();
    }

    private async Task<CitationEditResult?> EditAsync( CitationEditTarget target,
        CitationOccurrence occurrence,
        Func<CitationOccurrence, IReadOnlyList<BibliographicItem>, Task<CitationItem[]?>> choose )
    {
        if ( await choose( occurrence, target.Library.Items ) is not { Length: > 0 } items || !Current( target ) )
            return null;
        target.Session.ChangeCitations( target.Library, CitationEditing.Replace( target.Library, target.Revision, occurrence.Id, [ .. items ] ) );
        return new( ControlsText.Format( ReferenceUiText.CitationEdited, occurrence.Anchor.Text, items.Length ) );
    }

    public async Task<CitationEditResult?> UnlinkAsync( CitationSourceRange? input,
        Func<IReadOnlyDictionary<CitationUnlinkScope, ImmutableArray<CitationOccurrence>>, CitationUnlinkScope, Task<CitationUnlinkScope?>> choose,
        CancellationToken ct )
    {
        if ( Capture() is not { } target )
            return null;
        var scopes = await Task.Run( () => ( input is null ? [ CitationUnlinkScope.Book ] : Enum.GetValues<CitationUnlinkScope>() )
                .ToDictionary( scope => scope,
                    scope => CitationUnlinking.Select( target.Library,
                        target.Revision,
                        scope,
                        input?.Buffer.Path ?? "",
                        input?.Text ?? "",
                        input?.Anchor ?? 0,
                        input?.Active ?? 0,
                        ct ) ),
            ct );
        if ( !Current( target ) )
            return null;
        var initial = scopes.First( scope => !scope.Value.IsEmpty ).Key;
        if ( await choose( scopes, initial ) is not { } chosen || !Current( target ) )
            return null;
        return Unlink( target, scopes[ chosen ] );
    }

    /// <summary>Unlinks the citation with this ID. The text stays and Undo restores the link, so nothing is asked.</summary>
    public CitationEditResult? Unlink( Guid citation )
    {
        if ( Capture() is not { } target )
            return null;
        return Find( target, citation ) is { } occurrence ? Unlink( target, [ occurrence ] ) : Gone();
    }

    private static CitationEditResult Unlink( CitationEditTarget target, ImmutableArray<CitationOccurrence> removed )
    {
        target.Session.ChangeCitations( target.Library, CitationUnlinking.Without( target.Library, removed ) );
        return new( ControlsText.Format( ReferenceUiText.CitationsUnlinked, removed.Length ) );
    }

    private static CitationOccurrence? Find( CitationEditTarget target, Guid citation ) => target.Library.Occurrences.FirstOrDefault( occurrence => occurrence.Id == citation );

    private static CitationEditResult Gone() => new( ReferenceUiText.ReferenceUsageContextChanged, Changed: false );

    private CitationEditTarget? Capture() => CitationEditTarget.Capture( current() );

    private bool Current( CitationEditTarget target ) => ReferenceEquals( current(), target.Session ) && target.IsCurrent && ReferenceEquals( target.Session.Project.Citations, target.Library );
}
