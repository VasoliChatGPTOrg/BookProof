using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite
{
    // 69956b9f9, the change overview. Its marks stay bounded in a dense comparison, and the keyboard reaches every change. Moved here
    // from GuiSuite.ChangeOverview (#581).
    [ AvaloniaFact( DisplayName = "Dense overview rendering remains bounded and keyboard navigation still reaches every hunk" ) ]
    public async Task BoundsTheDenseOverview()
    {
        const int changes = 6000;
        var projection = TextProjection.Build( await QueueBook( "before", "before" ), new() );
        var hunks = Enumerable.Range( 1, changes )
            .Select( number => new TextChange( number, number % projection.Text.Length, 0, number % projection.Text.Length, 1, "", "x", "dense-" + number ) )
            .ToArray();
        ChangesPanel panel = new( new NameScope(), _ => new TextBlock() );
        panel.Refresh( new( projection, projection, hunks ), ImmutableHashSet<string>.Empty, ImmutableHashSet<string>.Empty, false, null, true );
        panel.ShowCurrency( changes, DraftCoverage.None, false );
        Window window = new()
        {
            Width = 400,
            Height = 700,
            Content = panel
        };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.InRange( panel.Overview.BandsDrawn, 1, ChangeOverviewData.MaximumBandsPerSide * 2 );
        // The keys belong to the overview. A visible list would lay out a new row for each of them, which took nearly all of the time.
        panel.Results.IsVisible = false;
        Press( Key.Home );
        for ( var number = 1; number <= changes; number ++ )
        {
            Assert.Equal( number, Assert.IsType<TextChange>( panel.Results.SelectedItem ).Number );
            Press( Key.Down );
        }

        window.Close();
        return;

        void Press( Key key ) => panel.Overview.RaiseEvent( new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent,
            Key = key
        } );
    }
}
