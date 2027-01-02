using AngleSharp.Dom;
using Vipl.BookProof.BlockEditing.Localization;
using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.RichContent;

/// <summary>
/// The commands that write links, images, tables, lists, notes, index entries and page markers (#646). Each one needs an editable
/// place in the content, which is refused first; some also need the object they change.
/// </summary>
public sealed class RichContentCommands<TOwner>( IRichContentHost<TOwner> host )
{
    public void Register<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
    {
        RegisterEdit( LinkCommands.Link, edit => edit.EditLinkAsync() );
        RegisterEdit( LinkCommands.Edit, edit => edit.EditLinkAsync(), AtLink );
        RegisterEdit( LinkCommands.Remove, edit => edit.RemoveLinkAsync(), AtLink );
        RegisterEdit( LinkCommands.CrossReference, edit => edit.InsertCrossReferenceAsync() );

        RegisterEdit( ImageCommands.Edit, edit => edit.EditImageAsync() );
        foreach ( var part in ImageCommands.Selected )
        {
            RegisterEdit( part.Id, edit => edit.EditImageAsync( part.Field ), AtImage );
        }
        RegisterEdit( ImageCommands.Align, edit => edit.AlignImageAsync(), () => Inside( HtmlTags.Image, HtmlTags.Figure ) );
        RegisterEdit( ImageCommands.Remove, edit => edit.RemoveImageAsync(), AtImage );

        foreach ( var action in TableCommands.Actions )
        {
            RegisterEdit( action.Id, edit => edit.EditTableAsync( action ), () => action.Operation == TableOperation.Insert ? null : Inside( HtmlTags.Table ) );
        }
        RegisterEdit( TableCommands.Properties, edit => edit.EditTableAsync( TableCommands.Dialog ), () => Inside( HtmlTags.Table ) );
        RegisterEdit( TableCommands.Delete, edit => edit.DeleteTableAsync(), () => Inside( HtmlTags.Table ) );
        RegisterEdit( TableCommands.InsertCaption, edit => edit.EditCaptionAsync(), () => Inside( HtmlTags.Table, HtmlTags.Figure ) );
        RegisterEdit( TableCommands.FigureList, edit => edit.GenerateFigureListAsync() );

        RegisterEdit( ListCommands.Bulleted, edit => edit.EditListAsync( ListEdit.Unordered ), () => host.ElementsUnavailable( [ HtmlTags.UnorderedList, HtmlTags.ListItem ] ) );
        RegisterEdit( ListCommands.Numbered, edit => edit.EditListAsync( ListEdit.Ordered ), () => host.ElementsUnavailable( [ HtmlTags.OrderedList, HtmlTags.ListItem ] ) );
        RegisterEdit( ListCommands.Indent, edit => edit.EditListAsync( ListEdit.Indent ), NestingUnavailable );
        RegisterEdit( ListCommands.Outdent, edit => edit.EditListAsync( ListEdit.Outdent ), NestingUnavailable );

        RegisterEdit( ApparatusCommands.Footnote, edit => edit.EditNoteAsync( false ) );
        RegisterEdit( ApparatusCommands.EditReference, edit => edit.EditNoteAsync( false ), AtNote );
        RegisterEdit( ApparatusCommands.Endnote, edit => edit.EditNoteAsync( true ) );
        RegisterEdit( ApparatusCommands.IndexEntry, edit => edit.AddIndexEntryAsync() );
        RegisterEdit( ApparatusCommands.Index, edit => edit.RegenerateIndexAsync() );
        // The Footnote tab names the missing note even in a source that cannot be edited.
        router.Register( ApparatusCommands.Remove,
            () => RunAsync( ApparatusCommands.Remove, edit => edit.RemoveNoteAsync() ),
            () => AtNote() ?? host.EditingUnavailable() );
        router.Register( ApparatusCommands.Renumber, RenumberNotesAsync, () => host.Session.Project.After is null ? ControlsText.OpenARevisionEPUBFirst : null );

        RegisterEdit( MarkerCommands.Page, edit => edit.EditPageMarkerAsync() );
        RegisterEdit( MarkerCommands.NextPage, edit => edit.InsertNextPageMarkerAsync() );
        router.Register( MarkerCommands.ScanPage, InsertScanPageMarkerAsync,
            () => host.EditingUnavailable() ?? ( host.Session.Project.PdfContent.IsDefault ? RichContentText.PageFromPdfRequiresScan : null ) );
        RegisterEdit( MarkerCommands.ThematicBreak, edit => edit.InsertThematicBreakAsync() );
        RegisterEdit( MarkerCommands.Anchor, edit => edit.InsertAnchorAsync() );
        return;

        void RegisterEdit( string id, Func<RichContentWorkflow<TOwner>, Task> edit, Func<string?>? target = null ) =>
            router.Register( id, () => RunAsync( id, edit ), () => host.EditingUnavailable() ?? target?.Invoke() );
    }

    /// <summary>Whether the selection is inside a table, also in a book that cannot be edited.</summary>
    public bool InTable => Inside( HtmlTags.Table ) is null;

    /// <summary>Marks the list toggles whose list the selection is in; a selection in both kinds of list leaves them undecided.</summary>
    public void ShowLists()
    {
        var lists = host.SelectedLists;
        host.ShowToggle( ListCommands.Bulleted, lists.Bulleted );
        host.ShowToggle( ListCommands.Numbered, lists.Numbered );
    }

    private Task RunAsync( string command, Func<RichContentWorkflow<TOwner>, Task> edit ) =>
        host.RunAtSelectionAsync( command, place => edit( new( host, place ) ) );

    private static string? Matching( bool selected ) => selected ? null : ControlsText.SelectMatchingDocumentObject;

    private string? AtImage() => Matching( host.SelectedElement?.LocalName == HtmlTags.Image );

    private string? AtNote() => Matching( Enclosing().Any( IsNote ) );

    private string? Inside( params string[] tags ) => Matching( Enclosing().Any( element => tags.Contains( element.LocalName ) ) );

    /// <summary>The selected element and those around it, from the inside out.</summary>
    private IEnumerable<IElement> Enclosing()
    {
        for ( var element = host.SelectedElement; element is not null; element = element.ParentElement )
        {
            yield return element;
        }
    }

    // Note references need their paired note operation. Named destinations without a URL have no link to remove.
    private string? AtLink()
    {
        var link = Enclosing().FirstOrDefault( element => element.LocalName == HtmlTags.Anchor );
        return Matching( link is not null && link.HasAttribute( MarkupAttributes.Href ) && !IsNote( link ) );
    }

    private static bool IsNote( IElement element )
    {
        var types = element.GetAttribute( MarkupAttributes.EpubType );
        var role = element.GetAttribute( MarkupAttributes.Role );
        return NoteSemantics.IsNote( types, role ) || NoteSemantics.IsReference( types, role );
    }

    private string? NestingUnavailable() => host.SelectedLists.ItemsOnly ? null : BlockEditingErrors.SelectListItemsToChangeNesting;

    /// <summary>
    /// Proposes the printed label that the calibration assigns to the current page of the scan and inserts it only after the user
    /// approves it in the marker editor. A page with no label or with several refuses instead of inventing one.
    /// </summary>
    private async Task InsertScanPageMarkerAsync()
    {
        var page = host.Session.Project.PdfPage;
        var label = await host.PrintedLabelsAsync( page ) switch
        {
            [ var only ] => only,
            [] => throw new BookOperationRefusedException( ControlsText.Format( RichContentText.PdfPageHasNoPrintedLabel, page ) ),
            _ => throw new BookOperationRefusedException( ControlsText.Format( RichContentText.PdfPageLabelAmbiguous, page ) )
        };
        await RunAsync( MarkerCommands.ScanPage, edit => edit.EditPageMarkerAsync( label ) );
    }

    /// <summary>
    /// Previews renumbered labels of the committed revision, then renumbers with the user's exclusions in one Undo step. Refuses a
    /// revision that changed while the preview was open.
    /// </summary>
    private async Task RenumberNotesAsync()
    {
        var session = host.Session;
        var version = session.ChangeVersion;
        var catalog = FootnoteCatalog.Capture( session );
        if ( Preview( ImmutableHashSet<string>.Empty ).Labels.IsEmpty )
        {
            host.Report( NotesErrors.NoNumberedFootnotes );
            return;
        }
        if ( await host.Dialogs.FootnoteNumberingAsync( host.Owner, Preview ) is not { } excluded )
            return;
        if ( !ReferenceEquals( session, host.Session ) || session.ChangeVersion != version )
        {
            host.Report( RichContentText.FootnoteEditContextChanged );
            return;
        }
        var changed = await session.RenumberFootnotesAsync( excluded );
        await host.RefreshAfterStructureChangeAsync();
        host.Report( ControlsText.Format( RichContentText.FootnotesRenumbered, changed ) );
        return;

        FootnoteNumberingPreview Preview( IReadOnlySet<string> keys ) => FootnoteNumbering.Preview( catalog, keys );
    }
}
