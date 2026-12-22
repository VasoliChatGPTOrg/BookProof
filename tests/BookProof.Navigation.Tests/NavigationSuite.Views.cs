using Avalonia;
using Avalonia.Automation;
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

    // e9e62d57 and #164. The Find panel keeps its own selection, options and status without a Studio window. Moved here with the panel
    // from GuiSuite.ValidationAndFind; the Problems half of that check runs in FindingsSuite.
    [ AvaloniaFact( DisplayName = "The Find panel owns its selection, options and status without a Studio window" ) ]
    public void OwnsFindResults()
    {
        List<string> commands = [];
        var changes = 0;
        var ( names, find ) = FindPanelWith( true );
        find.Attach( () => changes ++, commands.Add );
        Assert.False( find.MoveSelection( 1 ) );
        FindPanelResult first = new( "First", "one.xhtml", 1 );
        FindPanelResult second = new( "Second", "two.xhtml", 2 );
        find.ShowResults( [ first, second ], "Two matches", "Result details" );
        Assert.Empty( commands );
        Assert.Null( find.Selected );
        Assert.True( find.MoveSelection( - 1 ) );
        Assert.Equal( second, find.Selected );
        Assert.Empty( commands );
        find.Results.SelectedItem = first;
        Assert.Equal( [ "find-selected" ], commands );
        find.ShowResults( [], "No matches" );
        Assert.Null( find.Selected );
        Assert.Single( commands );
        Assert.False( find.MoveSelection( 1 ) );
        ( ( ComboBox ) names.Find( "StudioFindScope" )! ).SelectedIndex = 2;
        find.UpdateOptions();
        Assert.False( ( ( Button ) names.Find( "StudioFindOptions" )! ).IsEnabled );
        find.FocusSource( true );
        find.Query = "word";
        Assert.True( find is { Scope: 0, Rendered: false } && changes > 0 && ( ( Expander ) names.Find( "StudioReplacementTools" )! ).IsExpanded );
        var status = ( TextBlock ) names.Find( "StudioFindStatus" )!;
        Assert.Equal( "No matches", status.Text );
        Assert.Equal( "No matches", AutomationProperties.GetName( status ) );
    }

    // #684 (579ab70c0). A reading-only host has no replacement fields, even when focus is requested by a shared shortcut.
    [ AvaloniaFact( DisplayName = "Read-only Find keeps navigation and omits replacement controls" ) ]
    public void OmitsReplacement()
    {
        var ( names, find ) = FindPanelWith( false );
        find.FocusSource( true );
        Assert.IsType<TextBox>( names.Find( "StudioFind" ) );
        Assert.Null( names.Find( "StudioReplace" ) );
        Assert.Null( names.Find( "StudioReplacementTools" ) );
    }

    private static ( NameScope Names, FindPanel Panel ) FindPanelWith( bool editable )
    {
        NameScope names = new();
        return ( names, new( names, Labelled, Labelled, editable ) );
        static Button Labelled( string id, string title, string? icon ) => new()
        {
            Content = title
        };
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
