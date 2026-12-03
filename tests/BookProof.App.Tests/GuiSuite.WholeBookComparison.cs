namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void WholeBookComparisonChecks()
    {
        Test( "Compare Design reads across different source splits with whole-book tabs and preserves each resource",
            () =>
        {
            var revision = NavigationBook();
            var body = string.Join( "\n", revision.Documents.Select( document => document.Dom.Body!.InnerHtml ) );
            var original = Completed( Book.LoadBytesAsync( "whole.html", System.Text.Encoding.UTF8.GetBytes( "<html><head><title>Whole book</title></head><body>" + body + "</body></html>" ) ) );
            var originalBytes = Snapshot( original );
            var revisionBytes = Snapshot( revision );
            var studio = OpenComparison( original, revision );
            Execute( studio, "continuous", "view-design" );
            studio.UpdateLayout();
            var tabs = studio.DocumentTabs.Items.OfType<TabItem>().ToArray();
            Check( tabs.Length == 2 && tabs.All( tab => tab.Tag is BookSide ), "Compare showed per-XHTML tabs" );
            Check( tabs.SelectMany( tab => tab.GetVisualDescendants().OfType<Button>() ).All( button => !button.IsEffectivelyVisible ), "A book tab exposed a resource-close button" );
            var paths = studio.Views[ BookSide.Revision ].DesignBlocks.Select( entry => entry.Key.Path ).Distinct().ToArray();
            Check( paths.SequenceEqual( revision.Documents.Select( document => document.Path ) ), "Compare omitted or reordered a spine resource" );
            Check( studio.Views[ BookSide.Original ].DesignBlocks.Select( entry => entry.Key.Path ).Distinct().Count() == 1, "Different source splits were forced to match files" );
            var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
            scroll.Offset = new( 0, Math.Max( 0, scroll.Extent.Height - scroll.Viewport.Height ) );
            studio.UpdateLayout();
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.DesignReadingResources.GetValueOrDefault( BookSide.Revision ) == "second.xhtml", "Scrolling did not cross the XHTML boundary in the same pane" );
            Check( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( tabs ), "Crossing the boundary replaced the book tabs" );
            Check( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Continuous comparison rewrote a source resource" );
            studio.CloseTestSession();
        } );

        Test( "Compare and Edit keep their book or resource tabs while preserving inactive drafts and source selections",
            () =>
        {
            var studio = OpenComparison( NavigationBook(), NavigationBook() );
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<broken>" );
            var draft = buffer.Draft;
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Select( 12, 4 );
            editor.TextArea.Focus();
            Execute( studio, "mode-edit", "current-html" );
            Check( studio.DocumentTabs.Items.OfType<TabItem>().All( tab => tab.Tag is DocumentLocation ), "Edit lost its resource tabs" );
            Check( studio.Views[ BookSide.Revision ].Editors.Count == 1 && studio.State.Scope == BookViewScope.CurrentHtml, "Edit lost its current-resource scope" );
            Execute( studio, "mode-compare" );
            var restored = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( studio.DocumentTabs.ItemCount == 2 && studio.DocumentTabs.Items.OfType<TabItem>().All( tab => tab.Tag is BookSide ), "Returning to Compare restored resource tabs" );
            Check( studio.Views[ BookSide.Revision ].Editors.ContainsKey( "second.xhtml" ) && restored.SelectionStart == 12 && restored.SelectionLength == 4, "Compare lost a source or its selection" );
            Check( buffer.Draft == draft && buffer.Error is not null, "Switching modes overwrote an inactive invalid draft" );
            Check( studio.SearchCommandsFor( UiText.CurrentHTMLFile ).Single( match => match.Id == "current-html" ).DisabledReason == UiText.CompareReadsWholeBooks, "The current-HTML command did not explain Compare's book scope" );
            studio.CloseTestSession();
        } );

        Test( "Book tabs switch active sources and explicit stylesheet navigation stays available in Compare",
            () =>
        {
            var revision = StylesheetNavigationBook();
            var studio = OpenComparison( NavigationBook(), revision );
            studio.DocumentTabs.SelectedItem = studio.DocumentTabs.Items.OfType<TabItem>().Single( tab => tab.Tag is BookSide.Original );
            Dispatcher.UIThread.RunJobs();
            Check( studio.State.ActiveSide == BookSide.Original && studio.DocumentStatus.Text!.Contains( UiText.EntireEpub, StringComparison.Ordinal ), "The book tab did not activate the whole Original" );
            var css = revision.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.Ordinal ) );
            studio.ActivateBookSource( BookSide.Revision, css );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.Views[ BookSide.Revision ].Editors.TryGetValue( css, out var editor ) && !editor.IsReadOnly, "Compare lost explicit stylesheet editing" );
            Check( studio.DocumentTabs.SelectedItem is TabItem { Tag: BookSide.Revision } && studio.DocumentTabs.ItemCount == 2, "Stylesheet navigation created a primary resource tab" );
            studio.CloseTestSession();
        } );
    }
}
