using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Media;
using Avalonia.Platform;
using CultureInfo = System.Globalization.CultureInfo;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // The two openings below are shared by the change overview and review batch checks: one owner each, required by the duplicate-code gate (CodeMetrics clones);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.

    /// <summary>The sample comparison with its change overview and list of changes.</summary>
    private ( StudioWindow Studio, ChangeOverview Map, ListBox List ) OpenChangeOverview()
    {
        var studio = ComparisonWorkspace();
        return ( studio, Find<ChangeOverview>( studio, "StudioChangeOverview" ), Find<ListBox>( studio, "StudioChanges" ) );
    }

    /// <summary>The review books compared in Code; both books are returned for inspection.</summary>
    private ( StudioWindow Studio, Book Original, Book Revision ) OpenReviewComparison()
    {
        var ( original, revision ) = ReviewBooks();
        return ( OpenComparison( original, revision ), original, revision );
    }

    private StudioWindow ComparisonWorkspace() => OpenComparison( Sample( "original.html" ), Sample( "revision.epub" ) );

    private StudioWindow OpenComparison( Book original, Book revision )
    {
        var studio = OpenBooks( original, revision );
        Execute( studio, "view-code" );
        return studio;
    }

    private static void OverviewKey( ChangeOverview map, Key key ) => map.RaiseEvent( new KeyEventArgs
    {
        RoutedEvent = InputElement.KeyDownEvent,
        Key = key
    } );

    private void ChangeOverviewChecks()
    {
        Test( "Change overview keyboard navigation selects committed hunks through the existing Changes workflow",
            () =>
        {
            var ( studio, map, list ) = OpenChangeOverview();
            Check( map.Data.Entries.Length == list.ItemCount && list.ItemCount > 1, "The overview omitted visible changes" );
            map.Focus();
            OverviewKey( map, Key.End );
            Pump( studio.WhenIdleAsync() );
            var last = map.Data.Entries[ ^ 1 ].Change;
            Check( ReferenceEquals( list.SelectedItem, last ), "End did not select the last visible change" );
            Check( Find<TextBox>( studio, "StudioAfterChange" ).Text == last.AfterText, "The overview bypassed the correction selection" );
            var before = studio.SelectedChangeTask;
            OverviewKey( map, Key.Enter );
            Check( !ReferenceEquals( before, studio.SelectedChangeTask ), "Returning to the selected mark did not navigate again" );
            Pump( studio.WhenIdleAsync() );
            OverviewKey( map, Key.Home );
            Pump( studio.WhenIdleAsync() );
            Check( ReferenceEquals( list.SelectedItem, map.Data.Entries[ 0 ].Change ), "Home did not select the first visible change" );
            OverviewKey( map, Key.Right );
            Pump( studio.WhenIdleAsync() );
            Check( ReferenceEquals( list.SelectedItem, map.Data.Entries[ 1 ].Change ), "Arrow navigation skipped a visible change" );
            Check( map.IsKeyboardFocusWithin, "Change navigation took keyboard focus away from the overview" );
        } );

        Test( "Each overview track locates its nearest hunk by mouse and exposes both source locations",
            () =>
        {
            var ( studio, map, list ) = OpenChangeOverview();
            // Start from a middle hunk, so each click has to change the selection to its own hunk.
            list.SelectedItem = map.Data.Entries[ 1 ].Change;
            Pump( studio.WhenIdleAsync() );
            foreach ( var original in new[] { true, false } )
            {
                var entry = original ? map.Data.Entries[ 0 ] : map.Data.Entries[ ^ 1 ];
                var range = original ? entry.Before : entry.After;
                var point = map.TranslatePoint( new Point( 3 + range.Center * ( map.Bounds.Width - 6 ), map.Bounds.Height * ( original ? .25 : .75 ) ), studio )!.Value;
                // A reader moves the pointer to the track before clicking; a press at a new position without that move is not
                // always delivered to the overview in the headless platform.
                studio.MouseMove( point );
                studio.MouseDown( point, MouseButton.Left );
                studio.MouseUp( point, MouseButton.Left );
                Pump( studio.WhenIdleAsync() );
                Check( ReferenceEquals( list.SelectedItem, entry.Change ), "A track selected the wrong hunk" );
                var peer = ControlAutomationPeer.CreatePeerForElement( map );
                Check( peer.GetName().Contains( "Original:" ) && peer.GetName().Contains( "Revision:" ), "The overview hid a source location from assistive technology" );
                Check( peer.GetHelpText().Contains( "Arrow keys" ), "The overview did not explain keyboard navigation" );
                Check( Find<TextBlock>( studio, "StudioChangeOverviewPosition" ).Text!.Contains( "line" ), "The selected source line was not visible" );
            }
        } );

        Test( "The overview respects review and text filters while keeping reviewed marks distinct and an empty map inert",
            () =>
        {
            var ( studio, map, list ) = OpenChangeOverview();
            var reviewed = ( TextChange ) list.SelectedItem!;
            Execute( studio, "reviewed" );
            Check( map.Data.Entries.Single( entry => entry.Change.Fingerprint == reviewed.Fingerprint ).Reviewed, "Review state did not reach the overview" );
            Check( map.Data.Before.Any( band => band.Reviewed ) || map.Data.After.Any( band => band.Reviewed ), "Reviewed marks lost their shape distinction" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Check( map.Data.Entries.All( entry => !entry.Reviewed ), "The pending filter retained a reviewed hunk" );
            Check( map.Data.Entries.Select( entry => entry.Change ).ToHashSet().SetEquals( list.Items.OfType<TextChange>() ), "The map and filtered queue disagreed" );
            OverviewKey( map, Key.End );
            Pump( studio.WhenIdleAsync() );
            Check( !ReferenceEquals( list.SelectedItem, reviewed ), "Keyboard navigation selected a hidden reviewed hunk" );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Check( map.Data.Entries is [ { Reviewed: true } ], "The reviewed filter did not reduce the map" );
            SearchChanges( studio, "missing overview query" );
            OverviewKey( map, Key.Home );
            Check( map.Data.Entries.Length == 0 && !map.IsEnabled && list.SelectedItem is null, "An empty map navigated outside the current filter" );
        } );

        Test( "Committed overview navigation preserves an invalid Revision draft and every source byte",
            () =>
        {
            var studio = ComparisonWorkspace();
            var ( original, revision, originalBytes, revisionBytes ) = SnapshotProjectBooks( studio );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var code = studio.Views[ BookSide.Revision ].Editors[ buffer.Path ];
            code.Text += "<broken>";
            new SourceSelection( code.Text.Length, code.Text.Length - 3 ).Restore( code, true );
            var draft = buffer.Draft;
            var selection = SourceSelection.Capture( code );
            Check( buffer.Error is not null, "The preservation fixture did not have an invalid draft" );
            var map = Find<ChangeOverview>( studio, "StudioChangeOverview" );
            map.Focus();
            OverviewKey( map, Key.End );
            Pump( studio.WhenIdleAsync() );
            Check( buffer.Draft == draft && buffer.Error is not null, "Overview navigation changed the invalid draft" );
            Check( SourceSelection.Capture( code ) == selection, "Committed navigation moved the pending draft selection" );
            Check( Preserved( original, originalBytes ) && Preserved( revision, revisionBytes ), "Overview navigation wrote source bytes" );
            studio.CloseTestSession();
        } );

        Test( "Overview tracks and accessible descriptions follow English Serbian and all application contrast themes",
            () =>
        {
            var culture = CultureInfo.CurrentUICulture;
            try
            {
                foreach ( var language in new[] { "en", "sr-Latn" } )
                {
                    CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                    var studio = ComparisonWorkspace();
                    var map = Find<ChangeOverview>( studio, "StudioChangeOverview" );
                    foreach ( var platform in new[] { null, HighContrastPlatform( PlatformThemeVariant.Dark ) } )
                    {
                        foreach ( var theme in LightAndDarkThemes )
                        {
                            StudioAppearance.Show( theme, platform );
                            Dispatcher.UIThread.RunJobs();
                            studio.UpdateLayout();
                            using var frame = studio.CaptureRenderedFrame();
                            Check( frame is not null && map.BandsDrawn > 0, "The themed overview did not render its hunks" );
                            Check( map is { OriginalInk: ISolidColorBrush, RevisionInk: ISolidColorBrush, OutlineInk: ISolidColorBrush }, "The overview did not resolve semantic theme brushes" );
                            Check( AutomationProperties.GetName( map )!.StartsWith( UiText.Format( ReviewText.ChangeOverviewAccessible, "" ), StringComparison.Ordinal ), "The overview name did not follow the interface language" );
                            var selected = Find<ListBox>( studio, "StudioChanges" ).SelectedItem;
                            map.IsEnabled = false;
                            OverviewKey( map, Key.End );
                            Check( Find<ListBox>( studio, "StudioChanges" ).SelectedItem == selected, "A disabled overview navigated" );
                            map.IsEnabled = true;
                        }
                    }

                    studio.CloseTestSession();
                }
            }
            finally
            {
                CultureInfo.CurrentUICulture = culture;
                StudioAppearance.Show( AppearancePreference.Light );
            }
        } );

        Test( "Dense overview rendering remains bounded and keyboard navigation still reaches every hunk",
            () =>
        {
            const int changes = 6000;
            var studio = OpenStudio();
            var book = Sample( "revision.epub" );
            var projection = TextProjection.Build( book, new CompareOptions() );
            var hunks = Enumerable.Range( 1, changes )
                .Select( number => new TextChange( number, number % projection.Text.Length, 0, number % projection.Text.Length, 1, "", "x", "dense-" + number ) )
                .ToArray();
            var panel = new ChangesPanel( new NameScope(), _ => new TextBlock(), null );
            panel.Refresh( new( projection, projection, hunks ), ImmutableHashSet<string>.Empty, ImmutableHashSet<string>.Empty, false, null, true );
            panel.ShowCurrency( changes, false, false );
            studio.Content = panel;
            studio.UpdateLayout();
            using var frame = studio.CaptureRenderedFrame();
            Check( frame is not null && panel.Overview.BandsDrawn is > 0 and <= ChangeOverviewData.MaximumBandsPerSide * 2, "Dense drawing was not bounded by the sampling budget" );
            OverviewKey( panel.Overview, Key.Home );
            for ( var number = 1; number <= changes; number ++ )
            {
                Check( ( ( TextChange ) panel.Results.SelectedItem! ).Number == number, "A dense hunk was unreachable by keyboard" );
                OverviewKey( panel.Overview, Key.Down );
            }
        } );
    }
}
