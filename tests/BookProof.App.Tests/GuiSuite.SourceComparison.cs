namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void SourceComparisonChecks()
    {
        Test( "Semantic Text enters Compare through its shared command while retaining the source arrangement and invalid draft",
            () =>
        {
            var studio = ComparisonWorkspace();
            Execute( studio, "three-way", "mode-edit", "view-code" );
            var before = studio.Session.Project.Before;
            var after = studio.Session.Project.After;
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = buffer.Draft + "<";
            studio.Session.UpdateDraft( buffer, draft );
            studio.Ribbon.SelectedItem = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );
            var semantic = studio.Commands[ "mode-compare" ].OfType<MenuItem>().Single( item => Equals( item.Header, ReviewText.SemanticText ) );
            Check( semantic.IsEnabled && !studio.Commands.ContainsKey( "semantic" ), "Semantic Text remained an unimplemented placement" );
            semantic.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            PumpCommand( studio );
            Check( studio.State is { Mode: WorkMode.Compare, ThreeWay: true } && Find<ListBox>( studio, "StudioChanges" ).ItemCount > 0,
                "Semantic Text did not activate the existing comparison arrangement" );
            Check( buffer.Draft == draft && buffer.Modified && !studio.Session.CanUndo
                && ReferenceEquals( before, studio.Session.Project.Before ) && ReferenceEquals( after, studio.Session.Project.After ),
                "Choosing Semantic Text changed a book, a draft or committed history" );
        } );

        Test( "Compare sources lists the changed XHTML and CSS files of the Original and the revision without changing either book",
            () =>
        {
            var studio = OpenStudio();
            var original = Sample( "original.html" );
            var revision = Sample( "revision.epub" );
            var ( originalBytes, revisionBytes ) = ( Snapshot( original ), Snapshot( revision ) );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Check( studio.SearchCommandsFor( UiText.CompareXhtmlAndCssSources ).Single( match => match.Id == "source-diff" ).DisabledReason == UiText.OpenAnOriginalAndARevisionToCompareTheirSources,
                "Source comparison was offered without a revision" );
            Pump( studio.LoadBookAsync( BookSide.Revision, revision ) );
            ImmutableArray<SourceFileComparison> shown = [];
            studio.DialogAnswers.SourceComparison = files =>
            {
                shown = files;
                return Task.CompletedTask;
            };
            Execute( studio, "source-diff" );
            Check( shown is [ { BeforePath: "original.html", AfterPath: "book.xhtml" }, { BeforePath: null, AfterPath: "nav.xhtml" } ]
                   && studio.GlobalStatus.Text == UiText.Format( ReviewText.SourceFilesDiffer, 2 ) && Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ),
                "The changed source files were not listed: " + string.Join( ", ", shown.Select( file => file.Path ) ) );
        } );
    }
}
