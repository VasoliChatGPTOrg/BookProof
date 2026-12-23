

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    // EPUB-05 (23da398ee): "the Inspector's Structure tab shows the element at the Code or Design selection as a breadcrumb from body and as a
    // DOM tree of that path". The tab is opened first, as a reader does: while it is hidden it waits (#63, HiddenInspectorTabsWait).
    [ AvaloniaFact( DisplayName = "Structure shows the breadcrumb and DOM path of the element at the selection, and a chosen breadcrumb item or tree node selects that element in Code and Design" ) ]
    public void StructureShowsBreadcrumbAndDomPathOfElement()
    {
        var studio = OpenNavigationRevisionAt( "second.xhtml", "view-split" );
        Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = ( int ) InspectorTab.Structure;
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
        Assert.True( Crumbs().SequenceEqual( new[] { "body", "p#target-paragraph", "span#inline-anchor" } ), "The breadcrumb did not show the element's path: " + string.Join( " ", Crumbs() ) );
        var root = tree.Items.OfType<TreeViewItem>().Single();
        Assert.True( root.Header as string == "body" && root.Items.OfType<TreeViewItem>().Any( item => item.Header as string == "h1#start" )
            && TreeNodes( tree ).Single( node => node.IsSelected ).Header as string == "span#inline-anchor",
            "The DOM tree did not show the path with its siblings and the selected element" );

        ChoosingSelects( () => breadcrumb.Children.OfType<Button>().ElementAt( 1 ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) ),
            "<p id='target-paragraph'>",
            "</p>",
            [ "body", "p#target-paragraph" ],
            "a breadcrumb item" );

        ChoosingSelects( () => tree.SelectedItem = TreeNodes( tree ).Single( node => node.Header as string == "h2#target-heading" ),
            "<h2 id='target-heading'>", "</h2>", [ "body", "h2#target-heading" ], "a DOM tree node" );
        return;

        // Shared by the breadcrumb and DOM tree steps of this test: one owner for choosing an element, waiting for the
        // structure and checking that Code, Design and the breadcrumb follow it, required by the duplicate-code gate
        // (tools/BookProof.CodeMetrics); owner request 2026-12-06 to refactor instead of extending the test clone list.
        void ChoosingSelects( Action choose, string start, string end, string[] path, string chosen )
        {
            choose();
            Pump( studio.WhenIdleAsync() );
            Dispatcher.UIThread.RunJobs();
            code = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Assert.True( Selects( start, end ) && Crumbs().SequenceEqual( path ),
                $"Choosing {chosen} did not select the element in Code and Design: {string.Join( " ", Crumbs() )}, caret {code.CaretOffset}, position {view.Position?.SourceOffset}" );
        }

        string?[] Crumbs() => [ .. breadcrumb.Children.OfType<Button>().Select( crumb => crumb.Content as string ) ];

        // Split view keeps Code and Design on the chosen element; Design may place the Code caret in its text.
        bool Selects( string start, string end ) => code.Text.IndexOf( start, StringComparison.Ordinal ) is var from && code.CaretOffset >= from
                                                                                                                     && code.CaretOffset < code.Text.IndexOf( end, from, StringComparison.Ordinal ) + end.Length && view.Position?.SourceOffset is { } position && position >= from;
    }
}
