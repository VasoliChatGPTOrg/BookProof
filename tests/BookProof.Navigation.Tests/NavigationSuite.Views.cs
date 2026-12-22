using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.View.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    // #684 and #667: the bounds check from GuiSuite.LanguageAndSource. Cancellation and editor focus stay in Studio.
    [ AvaloniaFact( DisplayName = "The source line dialog bounds the column to the selected line" ) ]
    public async Task BoundsSourceColumn()
    {
        Application.Current!.Styles.Add( new NavigationModule().CreateStyles() );
        // #649: The dialog must find its sizing resources even when Studio is absent.
        Assert.True( StudioLayout.Number( "SourceLineDialog.Width" ) > 0 );
        // #651 and #684. The module creates the view and passes the request to the supplied presenter.
        INavigationDialogs<Action<DialogView>> dialogs = new LinePresenter();
        var shown = false;
        var result = await dialogs.SourceLineAsync( Inspect, "book.xhtml", [ 10, 3 ], new( 1, 8 ) );
        Assert.True( shown && result is null );
        return;
        void Inspect( DialogView view )
        {
            shown = true;
            Assert.True( view is SourceLineDialog );
            var dialog = ViewTestHost.Show( view, view.Names );
            view.ReportOpened();
            var line = dialog.FindControl<NumericUpDown>( "SourceGoLine" )!;
            var column = dialog.FindControl<NumericUpDown>( "SourceGoColumn" )!;
            line.Value = 2;
            Assert.True( column is { Maximum: 4, Value: <= 4 } );
            dialog.Close();
        }
    }

    private sealed class LinePresenter : INavigationDialogs<Action<DialogView>>
    {
        public Task<TResult> ShowAsync<TResult>( Action<DialogView> owner, DialogView view )
        {
            using ( view )
            {
                owner( view );
            }

            return Task.FromResult( default( TResult )! );
        }
    }
}
