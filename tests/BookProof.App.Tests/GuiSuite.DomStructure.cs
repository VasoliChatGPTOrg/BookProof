namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void DomStructureChecks()
    {
        Test( "Structure shows the breadcrumb and DOM path of the element at the selection, and a chosen breadcrumb item or tree node selects that element in Code and Design",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Execute( studio, "view-split" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            var view = studio.State.ViewFor( BookSide.Revision, "second.xhtml" );
            code.TextArea.Focus();
            var anchor = code.Text.IndexOf( "inline anchor</span>", StringComparison.Ordinal );
            code.Select( anchor + 3, 0 );
            code.CaretOffset = anchor + 3;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var breadcrumb = Find<WrapPanel>( studio, "StudioBreadcrumb" );
            var tree = Find<TreeView>( studio, "StudioDomTree" );
            Check( Crumbs().SequenceEqual( new[] { "body", "p#target-paragraph", "span#inline-anchor" } ), "The breadcrumb did not show the element's path: " + string.Join( " ", Crumbs() ) );
            var root = tree.Items.OfType<TreeViewItem>().Single();
            Check( root.Header as string == "body" && root.Items.OfType<TreeViewItem>().Any( item => item.Header as string == "h1#start" )
                && TreeNodes( tree ).Single( node => node.IsSelected ).Header as string == "span#inline-anchor",
                "The DOM tree did not show the path with its siblings and the selected element" );

            breadcrumb.Children.OfType<Button>().ElementAt( 1 ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.DomStructureTask );
            Dispatcher.UIThread.RunJobs();
            code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];

            Check( Selects( "<p id='target-paragraph'>", "</p>" ) && Crumbs().SequenceEqual( new[] { "body", "p#target-paragraph" } ),
                $"Choosing a breadcrumb item did not select the element in Code and Design: {string.Join( " ", Crumbs() )}, caret {code.CaretOffset}, position {view.Position?.SourceOffset}" );

            tree.SelectedItem = TreeNodes( tree ).Single( node => node.Header as string == "h2#target-heading" );
            Pump( studio.DomStructureTask );
            Dispatcher.UIThread.RunJobs();
            code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( Selects( "<h2 id='target-heading'>", "</h2>" ) && Crumbs().SequenceEqual( new[] { "body", "h2#target-heading" } ),
                $"Choosing a DOM tree node did not select the element in Code and Design: {string.Join( " ", Crumbs() )}, caret {code.CaretOffset}, position {view.Position?.SourceOffset}" );
            return;

            string?[] Crumbs() => [ .. breadcrumb.Children.OfType<Button>().Select( crumb => crumb.Content as string ) ];

            // Split view keeps Code and Design on the chosen element; Design may place the Code caret in its text.
            bool Selects( string start, string end ) => code.Text.IndexOf( start, StringComparison.Ordinal ) is var from && code.CaretOffset >= from
                                                                                                                         && code.CaretOffset < code.Text.IndexOf( end, from, StringComparison.Ordinal ) + end.Length && view.Position?.SourceOffset is { } position && position >= from;
        } );
    }
}
