namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditFootnoteAsync() => EditNoteAsync( ApparatusCommands.Footnote, false );

    private Task InsertEndnoteAsync() => EditNoteAsync( ApparatusCommands.Endnote, true );

    private Task EditNoteAsync( string command, bool endnote ) =>
        RunRichContentAsync( command, edit => edit.Apparatus.EditNoteAsync( endnote, ( target, canSet ) => Dialogs.FootnoteAsync( this, target, canSet ) ) );

    private Task RegenerateIndexAsync() =>
        RunRichContentAsync( ApparatusCommands.Index, edit => edit.Apparatus.RegenerateIndexAsync( view => DialogViewWindow.ShowAsync<object?>( this, view ) ) );

    private Task AddIndexEntryAsync() =>
        RunRichContentAsync( ApparatusCommands.IndexEntry, edit => edit.Apparatus.AddIndexEntryAsync( target => Dialogs.IndexEntryAsync( this, target ) ) );

    /// <summary>Removes the note reference at the caret after previewing whether its body goes with it or stays for other references.</summary>
    private Task RemoveFootnoteAsync() => RemoveContentAsync( ApparatusCommands.Remove,
        "StudioRemoveFootnoteDialog",
        RichContentText.RibbonRemoveFootnote,
        RichContentText.RibbonRemoveFootnote,
        RichContentText.FootnoteEditContextChanged,
        RichContentText.FootnoteRemoved,
        Session.RemoveFootnoteAsync,
        async ( input, work ) =>
    {
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var removal = await SourceContentEdits.DescribeAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) );
        return ApparatusEdits.DescribeRemoval( removal );
    } );

    private async Task RenumberFootnotesAsync()
    {
        var session = Session;
        var outcome = await ApparatusEdits.RenumberAsync( session, () => ReferenceEquals( session, Session ),
            preview => Dialogs.FootnoteNumberingAsync( this, preview ), RefreshAfterStructureChangeAsync );
        GlobalStatus.Text = outcome ?? GlobalStatus.Text;
    }

    private void RegisterFootnoteCommands()
    {
        ApparatusCommands apparatus = new( RevisionUnavailable, ContentEditingUnavailable, () => ContextUnavailable( StudioRibbonTab.Footnote ) );
        apparatus.Register( _commandRouter, new( EditFootnoteAsync, InsertEndnoteAsync, RemoveFootnoteAsync, RenumberFootnotesAsync, AddIndexEntryAsync, RegenerateIndexAsync ) );
    }
}
