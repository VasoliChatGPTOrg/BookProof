using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    // EPUB-06 (5f2300a0e): "the Inspector's CSS tab keeps the computed preview and adds the cascade of the inspected element". #677: the
    // Formatting inspector explains the active selection and delegates source navigation to the host. The tab is opened first, as a
    // reader does: while it is hidden it waits (#63, HiddenInspectorTabsWait).
    [ AvaloniaFact( DisplayName = "The CSS tab explains the inspected paragraph's cascade with each rule's location, and a rule link opens the rule in its source" ) ]
    public void CssTabExplainsInspectedParagraphCascade()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-split" );
        Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = ( int ) InspectorTab.Css;
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        code.TextArea.Focus();
        var text = code.Text.IndexOf( "Numbers matter", StringComparison.Ordinal );
        code.Select( text + 2, 0 );
        code.CaretOffset = text + 2;
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var cascade = Find<StackPanel>( studio, "StudioCssCascade" );
        var row = cascade.Children.OfType<StackPanel>().Single( property => property.Children.OfType<TextBlock>().First().Text!.StartsWith( "line-height:", StringComparison.Ordinal ) );
        var link = row.Children.OfType<Button>().Single();
        var label = ( ( TextBlock ) link.Content! ).Text!;
        Assert.True( label == UiText.Format( FormattingText.CssDeclarationApplied, "p", "line-height: 1.5", "book.xhtml", 1 ), "The applied rule and its location were not shown: " + label );

        // The rule is in the document head, which only Code shows.
        Execute( studio, "view-code" );
        code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        code.Select( 0, 0 );
        link.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Dispatcher.UIThread.RunJobs();
        code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( code.CaretOffset == code.Text.IndexOf( "p{line-height", StringComparison.Ordinal ), $"The rule link did not open the rule in its source: caret {code.CaretOffset}" );
    }

    // #63 ("representative large local documents"): with every key the Inspector rebuilt the DOM tree and the cascade behind its hidden tabs,
    // which took longer than the key itself in a long book. A hidden tab waits and explains the current place as soon as it opens.
    [ AvaloniaFact( DisplayName = "The hidden DOM and CSS tabs of the Inspector wait and explain the current place when they open" ) ]
    public void HiddenInspectorTabsWait()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-code" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        code.TextArea.Focus();
        var tabs = Find<TabControl>( studio, "StudioInspectorTabs" );
        var tree = Find<TreeView>( studio, "StudioDomTree" );
        var cascade = Find<StackPanel>( studio, "StudioCssCascade" );
        PlaceCaret( "Numbers matter" );
        Assert.True( tabs.SelectedIndex == ( int ) InspectorTab.Text && tree.Items.Count == 0 && cascade.Children.Count == 0, "A hidden tab was filled" );
        Show( InspectorTab.Css );
        Assert.Contains( Properties(), property => property.StartsWith( "line-height:", StringComparison.Ordinal ) );
        Show( InspectorTab.Structure );
        Assert.Equal( "p", Inspected() );

        Show( InspectorTab.Text );
        PlaceCaret( "A small editorial test</h1>" );
        Assert.Equal( "p", Inspected() );
        Show( InspectorTab.Structure );
        Assert.Equal( "h1", Inspected() );
        Show( InspectorTab.Css );
        Assert.DoesNotContain( Properties(), property => property.StartsWith( "line-height: 1.5", StringComparison.Ordinal ) );
        return;

        void PlaceCaret( string text )
        {
            code.Select( code.Text.IndexOf( text, StringComparison.Ordinal ) + 2, 0 );
            Dispatcher.UIThread.RunJobs();
        }

        void Show( InspectorTab tab )
        {
            tabs.SelectedIndex = ( int ) tab;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
        }

        string? Inspected() => TreeNodes( tree ).Single( node => node.IsSelected ).Header as string;

        IEnumerable<string> Properties() => cascade.Children.OfType<StackPanel>().Select( property => property.Children.OfType<TextBlock>().First().Text! );
    }
}
