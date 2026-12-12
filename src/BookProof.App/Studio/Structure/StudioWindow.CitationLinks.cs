namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Describes the citation context of a content selection off the UI thread, against the book and resource it was read from.</summary>
    private static Task<T> DescribeCitationAsync<T>( ContentSelection input, LatestOperation.Ticket work, Func<Book, string, string, int, int, CancellationToken, T> describe )
    {
        var ( revision, path ) = ( input.Source.Book, input.Source.Buffer.Path );
        return DescribeContentAsync( input, work, ( source, anchor, active, ct ) => describe( revision, path, source, anchor, active, ct ) );
    }

    /// <summary>Why the citation commands that choose library records are unavailable: no editable selection, or an empty library.</summary>
    private string? CitationRecordsUnavailable() => ContentEditingUnavailable() ??
        ( Session.Project.Citations.Items.IsEmpty ? ReferenceUiText.ImportABibliographicLibraryFirst : null );

    /// <summary>
    /// Adds a citation rendered from records the reader chooses at the actual caret of the Code or Design editor, keeping selected text
    /// unless the reader explicitly replaces it, as one Undo step. The dialog previews the rendering at that position; cancelling, or a
    /// caret, draft or library that changed while it was open, changes nothing.
    /// </summary>
    private Task AddCitationAsync() => RunContentDialogAsync( "add-citation",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var range = ContentTextRange( input );
        var library = Session.Project.Citations;
        var ( revision, path, source ) = ( input.Source.Book, input.Source.Buffer.Path, input.Source.Text );
        var target = await Task.Run( () => CitationInsertion.Describe( library, revision, path, source, range.Anchor, range.Active, work.Token ), work.Token );
        if ( !Current() || await _runtime.ReferenceDialogs.CitationInsertAsync( this, target ) is not { } choice )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = ReferenceUiText.CitationInsertionContextChanged;
            return;
        }

        var result = await Session.InsertCitationAsync( input.Source.Buffer, range.Anchor, range.Active, choice.Placement, choice.Items, library, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.Format( ReferenceUiText.CitationInserted, Session.Project.Citations.Occurrences[ ^ 1 ].Anchor.Text, path ) );
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context ) && ReferenceEquals( Session.Project.Citations, library );
    } );

    /// <summary>
    /// Links the selected printed or OCR citation text to records the reader chooses explicitly. The visible text stays as it is; a block
    /// without an ID receives one in the same Undo step. Cancelling changes nothing.
    /// </summary>
    private Task LinkExistingCitationAsync() => RunContentDialogAsync( "link-citation",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var path = input.Source.Buffer.Path;
        var target = await DescribeCitationAsync( input, work, CitationLinks.Describe );
        if ( !Current() || await _runtime.ReferenceDialogs.CitationLinkAsync( this, target, Session.Project.Citations.Items ) is not { Length: > 0 } items )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        await Session.LinkExistingCitationAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, [ .. items ], work.Token );
        var status = UiText.Format( ReferenceUiText.CitationLinked, target.Text, items.Length );
        if ( target.NewId is null )
        {
            UpdateContentCommands();
            GlobalStatus.Text = status;
            return;
        }

        var shift = $" {MarkupAttributes.Id}=\"{target.NewId}\"".Length;
        var text = Session.Project.After!.GetDocumentSource( path );
        await ShowContentTransactionAsync( input, new( text, input.Range.Anchor + shift, input.Range.Active + shift ), status );
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );
}
