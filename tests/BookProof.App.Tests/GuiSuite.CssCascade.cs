using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CssCascadeChecks()
    {
        // #677: the Formatting inspector explains the active selection and delegates source navigation to the host.
        Test( "The CSS tab explains the inspected paragraph's cascade with each rule's location, and a rule link opens the rule in its source",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "view-split" );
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
            Check( label == UiText.Format( FormattingText.CssDeclarationApplied, "p", "line-height: 1.5", "book.xhtml", 1 ), "The applied rule and its location were not shown: " + label );

            // The rule is in the document head, which only Code shows.
            Execute( studio, "view-code" );
            code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( 0, 0 );
            link.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
            Dispatcher.UIThread.RunJobs();
            code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( code.CaretOffset == code.Text.IndexOf( "p{line-height", StringComparison.Ordinal ), $"The rule link did not open the rule in its source: caret {code.CaretOffset}" );
        } );
    }
}
