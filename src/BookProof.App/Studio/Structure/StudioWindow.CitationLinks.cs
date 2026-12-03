namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Describes the citation context of a content selection off the UI thread, against the book and resource it was read from.</summary>
    private static Task<T> DescribeCitationAsync<T>( ContentSelection input, LatestOperation.Ticket work, Func<Book, string, string, int, int, CancellationToken, T> describe )
    {
        var ( revision, path ) = ( input.Source.Book, input.Source.Buffer.Path );
        return DescribeContentAsync( input, work, ( source, anchor, active, ct ) => describe( revision, path, source, anchor, active, ct ) );
    }

    private string? LinkCitationUnavailable() => ContentEditingUnavailable() ??
        ( Session.Project.Citations.Items.IsEmpty ? UiText.ImportABibliographicLibraryFirst : null );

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
        if ( !Current() || await Dialogs.CitationLinkAsync( this, target, Session.Project.Citations.Items ) is not { Length: > 0 } items )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        await Session.LinkExistingCitationAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, [ .. items ], work.Token );
        var status = UiText.Format( UiText.CitationLinked, target.Text, items.Length );
        if ( target.NewId is null )
        {
            UpdateContentCommands();
            GlobalStatus.Text = status;
            return;
        }

        var shift = $" {MarkupAttributes.Id}=\"{target.NewId}\"".Length;
        var text = Session.Project.After!.GetDocumentSource( path );
        await ShowContentTransactionAsync( input, new( text, input.Range.Anchor + shift, input.Range.Active + shift ), status );

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );
}
