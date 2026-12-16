using Avalonia.Controls;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.View.TestFixtures;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite
{
    private Task ViewChecks()
    {
        // #684 and #667: the bounds check from GuiSuite.LanguageAndSource. Cancellation and editor focus stay in Studio.
        return Test( "The source line dialog bounds the column to the selected line",
            () =>
        {
            ViewTestHost.Start( new NavigationModule().CreateStyles );
            // #649: The dialog must find its sizing resources even when Studio is absent.
            Check( StudioLayout.Number( "SourceLineDialog.Width" ) > 0 );
            using var view = new SourceLineDialog( "book.xhtml", [ 10, 3 ], new( 1, 8 ) );
            var dialog = ViewTestHost.Show( view, view.Names );
            view.ReportOpened();
            var line = dialog.FindControl<NumericUpDown>( "SourceGoLine" )!;
            var column = dialog.FindControl<NumericUpDown>( "SourceGoColumn" )!;
            line.Value = 2;
            Check( column is { Maximum: 4, Value: <= 4 } );
            dialog.Close();
            return Task.CompletedTask;
        } );
    }
}
