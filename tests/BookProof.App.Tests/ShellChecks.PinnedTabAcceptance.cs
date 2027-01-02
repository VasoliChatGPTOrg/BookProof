using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Issue #584 (follow-up to #577/#422 pinned tabs): closing a pinned tab with a draft still asks about the draft, and only a
    // confirmed close drops the pin; a removed resource drops its pin (a renamed one keeps it, owner decision recorded on #584);
    // a pin belongs to one side and path
    // and survives a comparison, whose header shows the books instead of document tabs.
    [ AvaloniaFact( DisplayName = "A pinned tab with a draft asks before it closes, a removed resource drops its pin, and a pin belongs to its side and survives a comparison" ) ]
    public void PinnedTabAcceptance()
    {
        var studio = OpenTwoDocumentTabs();
        Execute( studio, "pin-document-tab" );
        Assert.True( studio.State.IsPinned( BookSide.Revision, "second.xhtml" ), "The active tab was not pinned" );

        // Closing directly asks about the draft: Cancel keeps the tab, its pin and the draft; Discard closes it and its pin.
        var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- pinned draft -->" );
        var draft = buffer.Draft;
        var prompts = 0;
        studio.Answers.CloseDocument = _ =>
        {
            prompts ++;
            return Task.FromResult( ConfirmationChoice.Cancel );
        };
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
        Assert.True( prompts == 1 && studio.State.IsPinned( BookSide.Revision, "second.xhtml" ) && buffer.Draft == draft && studio.GlobalStatus.Text == DocumentSurfacesText.CloseDocumentCanceled,
            "Cancelling the close of a pinned tab with a draft did not keep the tab, the pin and the draft" );
        CloseRevisionTabAnswering( studio, "second.xhtml", ConfirmationChoice.Discard );
        Assert.True( !studio.State.IsPinned( BookSide.Revision, "second.xhtml" ) && !buffer.Modified
            && !studio.State.OpenDocumentPathsFor( BookSide.Revision, studio.Session.Project.After! ).Contains( "second.xhtml" ),
            "Discarding did not close the pinned tab and drop its pin" );

        studio.CloseTestSession();

        // #734. Use the sample's typed TOC. The new chapter cannot be removed until its entry is unlinked.
        studio = OpenRevision( Sample( "revision.epub" ) );
        const string path = "appendix.xhtml";
        studio.DialogAnswers.FileName = _ => Task.FromResult<FileNameChoice?>( new( path, "Appendix" ) );
        SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), "book.xhtml" );
        Execute( studio, "file-add-document", "pin-document-tab" );
        Assert.True( studio.State.IsPinned( BookSide.Revision, path ), "The added document was not pinned" );
        studio.DialogAnswers.Contents = request =>
        {
            var entries = request.Current.Entries;
            var appendix = Assert.Single( entries, entry => entry.Href == path );
            return Task.FromResult<TocForm?>( request.Current with
            {
                Entries = entries.Remove( appendix )
            } );
        };
        Execute( studio, "toc" );
        Assert.True( studio.State.IsPinned( BookSide.Revision, path ), "Unlinking a chapter removed its pin" );
        SelectRevisionFile( Find<TreeView>( studio, "StudioBookTree" ), path );
        Execute( studio, "file-remove" );
        Assert.True( !studio.Session.Project.After!.Resources.ContainsKey( path ) && !studio.State.IsPinned( BookSide.Revision, path ),
            "Removing a pinned resource kept its pin: " + studio.GlobalStatus.Text );
        studio.CloseTestSession();

        // With both books open a pin belongs to its side: the Original's document of the same path stays unpinned, and the pin
        // survives a comparison, whose header shows the books instead of document tabs, and the return to editing.
        var compare = OpenBooks( NavigationBook(), NavigationBook(), "edit" );
        Execute( compare, "mode-edit" );
        compare.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Settle( compare );
        Execute( compare, "pin-document-tab" );
        compare.ActivateBookSource( BookSide.Original, "second.xhtml" );
        Settle( compare );
        Assert.True( compare.State.IsPinned( BookSide.Revision, "second.xhtml" ) && !compare.State.IsPinned( BookSide.Original, "second.xhtml" ),
            "A pin reached the other side's document of the same path" );
        Execute( compare, "mode-compare" );
        Assert.True( compare.CommandUnavailable( "pin-document-tab" ) is not null, "Comparison offers pinning although its tabs are the books" );
        Execute( compare, "mode-edit" );
        Assert.True( compare.State.IsPinned( BookSide.Revision, "second.xhtml" ) && !compare.State.IsPinned( BookSide.Original, "second.xhtml" ), "The pin did not survive a comparison" );
    }

    /// <summary>
    /// Shared by the docked close (#353) and pinned tab (#584) tests: closes a Revision document tab, answering its draft prompt
    /// with <paramref name="choice"/>.
    /// </summary>
    private static void CloseRevisionTabAnswering( StudioWindow studio, string path, ConfirmationChoice choice )
    {
        studio.Answers.CloseDocument = _ => Task.FromResult( choice );
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, path ) ) );
    }
}
