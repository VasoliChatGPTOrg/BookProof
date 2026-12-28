namespace Vipl.BookProof.RichContent;

/// <summary>
/// Previews links, lists, page markers, breaks and anchors at the selection their command started from, and applies what the user
/// confirms while that place is still the same.
/// </summary>
public sealed partial class RichContentWorkflow<TOwner>( IRichContentHost<TOwner> host, IContentEdit edit )
{
    public Task RemoveLinkAsync() => ApplyLinkAsync( new( "", Remove: true ), LinkTargets.Capture( edit.Session ), RichContentText.LinkUpdatedDraft );

    public async Task EditLinkAsync()
    {
        var targets = LinkTargets.Capture( edit.Session );
        var path = edit.Buffer.Path;
        var allowed = edit.Profile.AllowedElements.Contains( HtmlTags.Anchor ) && edit.Profile.AllowedAttributes.Contains( MarkupAttributes.Href );
        var request = await edit.DescribeAsync( ( source, anchor, active, ct ) =>
            new LinkDialogRequest( SourceLinks.Describe( source, anchor, active, ct ), targets.Suggestions( path, ct ), allowed ) );
        if ( !edit.IsCurrent )
            return;
        var choice = await host.Dialogs.LinkAsync( host.Owner, request );
        if ( choice is null )
            return;
        await ApplyLinkAsync( choice, targets, RichContentText.LinkUpdatedDraft );
    }

    /// <summary>
    /// Links the selected text to a chosen heading, figure, table or anchor of the book with a relative internal reference. The visible
    /// text stays as it is; cancelling or a changed selection leaves the source unchanged.
    /// </summary>
    public async Task InsertCrossReferenceAsync()
    {
        if ( edit.Anchor == edit.Active )
        {
            edit.Report( RichContentText.SelectLinkTextOrExistingAnchor );
            return;
        }

        var targets = LinkTargets.Capture( edit.Session );
        var path = edit.Buffer.Path;
        var choices = await Task.Run( () => targets.CrossReferences( path, edit.Cancellation ), edit.Cancellation );
        if ( !edit.IsCurrent || await host.Dialogs.CrossReferenceAsync( host.Owner, choices ) is not { } href )
            return;
        await ApplyLinkAsync( new( href ), targets, ControlsText.Format( RichContentText.CrossReferenceInserted, href ) );
    }

    /// <summary>Applies a confirmed link to the selection, or reports that the selection changed while the dialog was open.</summary>
    private async Task ApplyLinkAsync( LinkEdit link, LinkTargets targets, string status )
    {
        if ( !edit.CanApply( RichContentText.LinkContextChanged ) )
            return;

        var path = edit.Buffer.Path;
        await edit.TransformAsync( ( source, anchor, active, ct ) => SourceLinks.Apply( source, anchor, active, link, edit.Profile, targets, path, ct ), status );
    }

    public async Task EditListAsync( ListEdit operation )
    {
        if ( await edit.TransformAsync( ( source, anchor, active, ct ) => SourceLists.Apply( source, anchor, active, operation, ct ), RichContentText.ListStructureUpdatedDraft )
            && edit.DesignRange is not null )
        {
            host.ShowDesignRange( edit.Buffer );
        }
    }

    private string NextPageLabel()
    {
        var book = edit.Book;
        var preceding = book.Documents.TakeWhile( document => document.Path != edit.Buffer.Path )
            .Select( document => edit.Session.FindBuffer( BookSide.Revision, document.Path )?.ValidPreview ?? book.GetDocumentSource( document.Path ) );
        return PageLabels.Suggest( preceding, edit.Text, Math.Max( edit.Anchor, edit.Active ), edit.Cancellation ).Next ?? "";
    }

    public Task InsertNextPageMarkerAsync() => EditMarkerAsync( NextPageLabel );

    public Task EditPageMarkerAsync( string? label = null ) => EditMarkerAsync( label is null ? null : () => label );

    private async Task EditMarkerAsync( Func<string>? suggested )
    {
        var target = await edit.DescribeAsync( SourcePageMarkers.Describe );
        if ( !edit.IsCurrent )
            return;
        if ( !target.Existing && suggested is not null )
        {
            target = target with
            {
                Label = suggested()
            };
        }
        var choice = await host.Dialogs.PageMarkerAsync( host.Owner, target, SourcePageMarkers.Allows( edit.Profile, target ) );
        if ( choice is null || !edit.CanApply( RichContentText.PageMarkerEditContextChanged ) )
            return;
        var result = await edit.Session.EditPageMarkerAsync( edit.Buffer, edit.Anchor, edit.Active, choice, edit.Cancellation );
        await edit.ShowAsync( result, RichContentText.PageMarkerUpdated );
    }

    /// <summary>Inserts a thematic break at the caret as one undoable draft edit, splitting a paragraph when the caret is inside it.</summary>
    public Task InsertThematicBreakAsync() => edit.TransformAsync( SourceBreaks.InsertThematicBreak, RichContentText.ThematicBreakInserted );

    public async Task InsertAnchorAsync()
    {
        var used = SourceAnchors.UsedIds( edit.Text, edit.Cancellation );
        var suggested = Enumerable.Range( 1, used.Count + 1 ).Select( number => "anchor-" + number ).First( id => !used.Contains( id ) );
        var id = await host.Dialogs.AnchorAsync( host.Owner, edit.Buffer.Path, used, suggested );
        if ( string.IsNullOrWhiteSpace( id ) || !edit.CanApply( RichContentText.AnchorTargetChanged ) )
            return;
        await edit.TransformAsync( ( source, anchor, active, ct ) => SourceAnchors.Insert( source, anchor, active, id, ct ),
            ControlsText.Format( RichContentText.AnchorInserted, id ) );
    }
}
