using Avalonia.Automation;
using BookProof.App.Shell.Ribbon;

internal sealed partial class GuiSuite
{
    private void ReferencesRibbon() => Test( "References groups notes, citations, bibliography, navigation, captions and Zotero and names the tracked issue of each missing command",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        ResizeStudio( studio, 1440 );
        var initial = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;

        var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        string[] groups = [ UiText.RibbonNotes, UiText.RibbonCitations, UiText.RibbonBibliography, UiText.RibbonNavigation, UiText.RibbonCaptionsAndIndex, UiText.RibbonZotero ];
        Check( references.Children.OfType<RibbonGroup>().Select( group => AutomationProperties.GetName( group ) ).SequenceEqual( groups ), "References groups differ from V8.2" );

        // Existing note, navigation and index commands moved here with their identities; Insert keeps content, structure and links.
        string[] moved = [ "insert-footnote", "insert-endnote", "toc", "generate-toc", "insert-cross-reference", "insert-caption", "insert-index-entry" ];
        Check( moved.All( id => studio.Commands[ id ].Any( control => control.GetVisualAncestors().Contains( references ) ) ), "A moved command is not placed on References" );
        var insert = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Insert ).Content!;
        Check( insert.Children.OfType<RibbonGroup>().Select( group => AutomationProperties.GetName( group ) ).SequenceEqual( [ UiText.Content, UiText.Structure, UiText.RibbonLinks ] ),
            "Insert groups differ from V8.2" );

        ( string Command, string Title, int Issue )[] missing =
        [
            ( "next-note", UiText.RibbonNextNote, 381 ),
            ( "show-notes", UiText.RibbonShowNotes, 382 ),
            ( "citation-library", UiText.RibbonZoteroLibrary, 387 ),
            ( "citation-style", UiText.RibbonCitationStyle, 392 ),
            ( "zotero-connect", UiText.RibbonConnectZotero, 384 )
        ];
        foreach ( var ( command, title, issue ) in missing )
        {
            var running = studio.ExecuteAsync( command );
            WaitForUi( () => running.IsCompleted || studio.OwnedWindows.OfType<RibbonNoticeDialog>().Any() );
            var notice = studio.OwnedWindows.OfType<RibbonNoticeDialog>().Single();
            var expected = UiText.Format( UiText.FeatureNotImplementedDetail, title, issue );
            Check( notice.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == expected ), command + " does not name its tracked issue" );
            notice.Close();
            Pump( running );
        }

        Check( Preserved( studio.Session.Project.After!, initial ) && studio.Session.ChangeVersion == version, "A placeholder changed the book" );
        studio.CloseTestSession();
    } );
}
