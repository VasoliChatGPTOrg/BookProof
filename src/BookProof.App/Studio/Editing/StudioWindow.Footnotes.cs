using Vipl.BookProof.Notes.Localization;
using Vipl.BookProof.Core.Localization;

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
        UiText.RibbonRemoveFootnote,
        UiText.RibbonRemoveFootnote,
        RichContentText.FootnoteEditContextChanged,
        UiText.FootnoteRemoved,
        Session.RemoveFootnoteAsync,
        async ( input, work ) =>
    {
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var removal = await SourceContentEdits.DescribeAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) );
        return ApparatusEdits.DescribeRemoval( removal );
    } );

    /// <summary>
    /// Previews renumbered labels from the committed revision, then renumbers with the user's exclusions in one Undo step; a revision
    /// that changed while the preview was open is refused.
    /// </summary>
    private async Task RenumberFootnotesAsync()
    {
        var session = Session;
        var version = session.ChangeVersion;
        var catalog = FootnoteCatalog.Capture( session );
        if ( FootnoteNumbering.Preview( catalog, ImmutableHashSet<string>.Empty ).Labels.IsEmpty )
        {
            GlobalStatus.Text = NotesErrors.NoNumberedFootnotes;
            return;
        }

        var excluded = await Dialogs.FootnoteNumberingAsync( this, keys => FootnoteNumbering.Preview( catalog, keys ) );
        if ( excluded is null )
            return;
        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = RichContentText.FootnoteEditContextChanged;
            return;
        }

        var changed = await session.RenumberFootnotesAsync( excluded );
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.FootnotesRenumbered, changed );
    }

    private void RegisterFootnoteCommands()
    {
        ApparatusCommands apparatus = new( RevisionUnavailable, ContentEditingUnavailable, () => ContextUnavailable( StudioRibbonTab.Footnote ) );
        apparatus.Register( _commandRouter, new( EditFootnoteAsync, InsertEndnoteAsync, RemoveFootnoteAsync, RenumberFootnotesAsync, AddIndexEntryAsync, RegenerateIndexAsync ) );
    }
}
