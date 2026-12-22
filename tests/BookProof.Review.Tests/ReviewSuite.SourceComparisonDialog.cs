using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite
{
    // Issues #28 and #29 (DIFF-03, b395ff6bf): every changed source line is reachable, with each side's own numbers. The dialog needs a UI
    // thread, not the application's window, so this check moved here from GuiSuite.SourceComparison (#667, #581).
    [ AvaloniaFact( DisplayName = "The source comparison shows each file side by side or inline with each side's line numbers and moves between changes and files" ) ]
    public void ShowsChangedSourceLines()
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
        ImmutableArray<SourceFileComparison> files =
        [
            new( "a.xhtml", "a.xhtml", lines ), new( null, "style.css", [ new( SourceLineKind.Added, null, 1, "p { margin: 0 }" ) ] )
        ];
        using SourceComparisonDialog view = new( files );
        var rows = view.FindControl<ListBox>( "SourceComparisonRows" )!;
        Assert.Equal( [ ( 1, 1 ), ( 2, 2 ), ( null, 3 ), ( 3, 4 ), ( 4, null ) ],
            view.Rows.Select( row => ( row.Before?.BeforeLine, row.After?.AfterLine ) ) );
        Assert.Equal( 1, rows.SelectedIndex );
        Click( "SourceComparisonNextChange" );
        Assert.Equal( 4, rows.SelectedIndex );
        Assert.Equal( ControlsText.Format( ReviewText.SourceComparisonChangePosition, 2, 2, 1, 2 ), view.FindControl<TextBlock>( "SourceComparisonPosition" )!.Text );
        view.FindControl<RadioButton>( "SourceComparisonInline" )!.IsChecked = true;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( lines.Select( line => line.Kind ), view.Rows.Select( row => ( row.Before ?? row.After )!.Kind ) );
        Click( "SourceComparisonNextFile" );
        Assert.Equal( files[ 1 ], view.CurrentFile );
        Assert.Equal( 1, view.Rows.Single().After?.AfterLine );
        return;

        void Click( string name )
        {
            view.FindControl<Button>( name )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }
    }
}
