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
            var semantic = studio.Commands[ "mode-compare" ].OfType<MenuItem>().Single( item => Equals( item.Header, UiText.SemanticText ) );
            Check( semantic.IsEnabled && !studio.Commands.ContainsKey( "semantic" ), "Semantic Text remained an unimplemented placement" );
            semantic.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.State.Mode == WorkMode.Compare && studio.State.ThreeWay && Find<ListBox>( studio, "StudioChanges" ).ItemCount > 0,
                "Semantic Text did not activate the existing comparison arrangement" );
            Check( buffer.Draft == draft && buffer.Modified && !studio.Session.CanUndo
                && ReferenceEquals( before, studio.Session.Project.Before ) && ReferenceEquals( after, studio.Session.Project.After ),
                "Choosing Semantic Text changed a book, a draft or committed history" );
            studio.CloseTestSession();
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
            Check( shown.Length == 2 && shown[ 0 ] is { BeforePath: "original.html", AfterPath: "book.xhtml" } && shown[ 1 ] is { BeforePath: null, AfterPath: "nav.xhtml" }
                && studio.GlobalStatus.Text == UiText.Format( UiText.SourceFilesDiffer, 2 ) && Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ),
                "The changed source files were not listed: " + string.Join( ", ", shown.Select( file => file.Path ) ) );
            studio.CloseTestSession();
        } );

        Test( "The source comparison shows each file side by side or inline with each side's line numbers and moves between changes and files",
            () =>
        {
            ImmutableArray<SourceDiffLine> lines =
            [
                new( SourceLineKind.Same, 1, 1, "<p>One</p>" ),
                new( SourceLineKind.Removed, 2, null, "<p>Two</p>" ),
                new( SourceLineKind.Added, null, 2, "<p>Two!</p>" ),
                new( SourceLineKind.Added, null, 3, "<p>Extra</p>" ),
                new( SourceLineKind.Same, 3, 4, "<p>Three</p>" ),
                new( SourceLineKind.Removed, 4, null, "<p>Four</p>" )
            ];
            var files = ImmutableArray.Create( new SourceFileComparison( "a.xhtml", "a.xhtml", lines ), new SourceFileComparison( null, "style.css", [ new( SourceLineKind.Added, null, 1, "p { margin: 0 }" ) ] ) );
            var dialog = Track( new SourceComparisonDialog( files ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            var rows = dialog.FindControl<ListBox>( "SourceComparisonRows" )!;
            Check( dialog.Rows.Select( row => ( row.Before?.BeforeLine, row.After?.AfterLine ) ).SequenceEqual( new ( int?, int? )[]
            {
                ( 1, 1 ), ( 2, 2 ), ( null, 3 ), ( 3, 4 ), ( 4, null )
            } ) && rows.SelectedIndex == 1,
                "Side by side did not align removed and added lines with their own numbers" );
            dialog.FindControl<Button>( "SourceComparisonNextChange" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( rows.SelectedIndex == 4 && dialog.FindControl<TextBlock>( "SourceComparisonPosition" )!.Text == UiText.Format( UiText.SourceComparisonChangePosition, 2, 2, 1, 2 ),
                "Next change did not move to the second change" );
            dialog.FindControl<RadioButton>( "SourceComparisonInline" )!.IsChecked = true;
            Dispatcher.UIThread.RunJobs();
            Check( dialog.Rows.Count == lines.Length && dialog.Rows.Select( row => ( row.Before ?? row.After )!.Kind ).SequenceEqual( lines.Select( line => line.Kind ) ),
                "Inline did not list every line once" );
            dialog.FindControl<Button>( "SourceComparisonNextFile" )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Check( dialog.CurrentFile == files[ 1 ] && dialog.Rows.Single().After?.AfterLine == 1, "Next file did not show the next changed file" );
            dialog.Close();
        } );
    }
}
