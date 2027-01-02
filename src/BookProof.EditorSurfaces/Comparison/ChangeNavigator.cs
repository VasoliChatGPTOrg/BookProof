using Avalonia.VisualTree;
using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Supplies the live selection, pane geometry and optional scan to comparison navigation.</summary>
public interface IChangeNavigationHost
{
    EditingSession Session { get; }
    TextChange? Focus { get; }
    Comparison? Comparison { get; }

    /// <summary>Whether the comparison has every draft of the revision in it.</summary>
    bool ComparesDrafts { get; }

    SyncPanes ActiveSyncPane { get; }
    SyncPanes Visible { get; }
    Control Editor { get; }
    int Delay { get; }
    bool PdfFocused { get; }
    int PageCount { get; }
    IReadOnlyList<PageMarker> Pages { get; }

    SyncPanes PaneFor( BookSide side );

    Task<NavigationMap> MapAsync( CancellationToken ct );

    Task RenderPdfAsync();

    /// <summary>Marks the lines of a passage on the shown scan page; false when nothing could be marked, so only the page is shown.</summary>
    Task<bool> MarkPassageAsync( ScanPassage? passage, CancellationToken ct );

    string? Unavailable( DocumentLocation location );

    /// <summary>Shows a location at the top of its pane, or the row of another one when both texts have the same rows.</summary>
    void Position( DocumentLocation location, DocumentLocation? row, CancellationToken glides );

    void SelectionChanged( DocumentLocation location );

    void UpdateLayout();

    void Report( string message );

    void Fail( Exception exception );
}

/// <summary>Follows a difference in the visible editor panes and keeps the original typing focus.</summary>
public sealed class ChangeNavigator( IChangeNavigationHost host, DocumentViews views, SuppressionScope applying, SuppressionScope restoring ) : IDisposable
{
    // Session: reset by Cancel.
    private readonly LatestOperation _changeWork = new();
    // Session: kept, a run marks nothing in another session.
    private readonly LatestOperation _markWork = new();
    private CancellationTokenSource? _changeGlides;
    private EditingSession? _marked;

    public Task Completion { get; private set; } = Task.CompletedTask;

    public bool IsRunning => _changeWork.IsRunning;

    public void Dispose()
    {
        Cancel();
        _changeWork.Dispose();
        _markWork.Dispose();
    }

    public void Cancel()
    {
        _changeWork.Cancel();
        _changeGlides?.Cancel();
        _changeGlides?.Dispose();
        _changeGlides = null;
    }

    public static ( SyncPanes Panes, bool Linked ) Targets( WorkspaceState state, SyncPanes leader, SyncPanes visible )
    {
        var linked = state is { EffectiveSyncMode: SynchronizationMode.Locked, SyncScrolling: true } && state.EffectiveSyncGroup.HasFlag( leader );
        return ( ( leader | ( linked ? state.EffectiveSyncGroup : 0 ) ) & visible, linked );
    }

    public void Navigate( TextChange change, bool designFocused )
    {
        Cancel();
        var code = views.Editors.FirstOrDefault( editor => editor.IsKeyboardFocusWithin )?.Tag as DocumentLocation;
        Completion = NavigateAsync( host.Session, change, code, designFocused, _changeWork.Begin() );
    }

    private async Task NavigateAsync( EditingSession session, TextChange change, DocumentLocation? codeFocused, bool designFocused, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            await Task.Delay( host.Delay, ct );
            if ( !ReferenceEquals( session, host.Session ) )
                return;
            var leader = host.ActiveSyncPane;
            var visible = host.Visible;
            var ( targets, linked ) = Targets( session.Workspace, leader, visible );
            var map = await host.MapAsync( ct );
            ct.ThrowIfCancellationRequested();
            // A reflow can replace the comparison while the same change stays selected.
            if ( !ReferenceEquals( session, host.Session ) || host.Focus is not { } selected || selected.Fingerprint != change.Fingerprint ||
                host.Comparison is not { } comparison || leader != host.ActiveSyncPane || ( targets, linked ) != Targets( session.Workspace, leader, host.Visible ) )
                return;
            change = selected;
            var messages = new List<string>();
            var glides = ( _changeGlides ??= new() ).Token;
            using ( applying.Enter() )
            {
                using ( restoring.Enter() )
                {
                    ClearMarks();
                    foreach ( var side in Enum.GetValues<BookSide>().Where( side => targets.HasFlag( host.PaneFor( side ) ) ) )
                    {
                        var focusCode = leader == host.PaneFor( side ) && codeFocused?.Side == side;
                        var focusDesign = designFocused && host.Session.Workspace.ActiveSide == side && !host.PdfFocused;
                        if ( LocateChangeInBook( comparison, change, map, side, focusCode, focusDesign, glides ) is { } message )
                        {
                            messages.Add( message );
                        }
                    }

                    // A pane that keeps its own position still shows which of its words the difference is about (#737).
                    MarkChange( comparison, change, map, visible );
                    _marked = session;
                    host.UpdateLayout();
                }
            }
            if ( targets.HasFlag( SyncPanes.Pdf ) && !host.Session.Project.PdfContent.IsDefault && await FollowChangeInPdfAsync( comparison, change, map, ct ) is { } pdf )
            {
                messages.Add( pdf );
            }
            if ( ct.IsCancellationRequested )
                return;
            var result = messages.Count > 0 ? string.Join( " · ", messages ) :
                linked ? DocumentSurfacesText.ChangeLocatedInGroup : DocumentSurfacesText.ChangeLocatedInActivePane;
            if ( ReferenceEquals( session, host.Session ) && host.Focus?.Fingerprint == change.Fingerprint )
            {
                host.Report( result );
            }
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( !ct.IsCancellationRequested )
            {
                host.Fail( ex );
            }
        }
    }

    /// <summary>
    /// Positions and selects the change in one book, gliding until <paramref name="glides"/> is cancelled; returns why it
    /// could not, or a truncation note.
    /// </summary>
    private string? LocateChangeInBook( Comparison comparison, TextChange change, NavigationMap map, BookSide side, bool focusCode, bool focusDesign, CancellationToken glides )
    {
        if ( DraftsRetained( side ) )
            return DocumentSurfacesText.ChangeNavigationDraftsRetained;
        if ( RangeOf( comparison, change, map, side ) is not { } range )
            return ControlsText.Format( DocumentSurfacesText.ChangeNavigationNoAnchor, side == BookSide.Original ? ControlsText.Original : ControlsText.Revision );
        if ( host.Unavailable( range.Start ) is { } unavailable )
            return unavailable;
        // Beside a passage that only the other text has, this one has an empty row, and its next passage stands below it.
        var beside = views.SameRows && comparison.GapOf( change )?.Side == side ? RangeOf( comparison, change, map, side == BookSide.Original ? BookSide.Revision : BookSide.Original ) : null;
        host.Position( range.Start, beside?.Start, glides );
        SelectChangeRange( range, focusCode, focusDesign );
        return range.Truncated ? ControlsText.Format( DocumentSurfacesText.ChangeNavigationTruncated, side == BookSide.Original ? ControlsText.Original : ControlsText.Revision ) : null;
    }

    /// <summary>Marks the selected difference again in pages that were built or compared anew (#739). No pane moves.</summary>
    public void MarkSelected()
    {
        if ( ReferenceEquals( _marked, host.Session ) )
        {
            _ = MarkSelectedAsync( host.Session );
        }
    }

    private Task MarkSelectedAsync( EditingSession session ) => _markWork.RunAsync( async work =>
    {
        try
        {
            var map = await host.MapAsync( work.Token );
            // A navigation that runs marks its own difference.
            if ( !work.IsCurrent || IsRunning || !ReferenceEquals( session, host.Session ) )
                return;
            ClearMarks();
            if ( host.Focus is { } change && host.Comparison is { } comparison && comparison.Changes.Contains( change ) )
            {
                MarkChange( comparison, change, map, host.Visible );
            }
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            if ( work.IsCurrent )
            {
                host.Fail( error );
            }
        }
    } );

    private void ClearMarks()
    {
        foreach ( var flow in host.Editor.GetVisualDescendants().OfType<DocumentFlowPanel>() )
        {
            flow.SelectChange( null, null, null );
        }
    }

    private bool DraftsRetained( BookSide side ) => side == BookSide.Revision && !host.ComparesDrafts && host.Session.Buffers.Any( buffer => buffer.Side == side && buffer.Modified );

    private static NavigationRange? RangeOf( Comparison comparison, TextChange change, NavigationMap map, BookSide side ) => side == BookSide.Original
        ? map.RangeAt( comparison.Before, side, change.BeforeStart, change.BeforeLength )
        : map.RangeAt( comparison.After, side, change.AfterStart, change.AfterLength );

    private void MarkChange( Comparison comparison, TextChange change, NavigationMap map, SyncPanes visible )
    {
        foreach ( var side in Enum.GetValues<BookSide>().Where( side => visible.HasFlag( host.PaneFor( side ) ) && !DraftsRetained( side ) ) )
        {
            MarkChange( comparison, change, map, side );
        }
    }

    /// <summary>Marks every passage of the difference in a shown text, or the gap it leaves there. The pane does not move.</summary>
    private void MarkChange( Comparison comparison, TextChange change, NavigationMap map, BookSide side )
    {
        if ( views[ side ].DesignFlow is not { } flow )
            return;
        if ( comparison.GapOf( change )?.Side == side )
        {
            flow.SelectChange( null, null, flow.ComparisonGaps.FirstOrDefault( gap => gap.Gap.Change.Fingerprint == change.Fingerprint ) );
        }
        else if ( RangeOf( comparison, change, map, side ) is { Start: { BlockIndex: { } first } start, End.BlockIndex: { } last } )
        {
            flow.SelectChange( BlockAt( first ), BlockAt( last ), null );

            Control? BlockAt( int index ) => views[ side ].TryGetLaidOutDesignBlock( ( start.Path, index ), out var block ) ? block : null;
        }
    }

    /// <summary>
    /// Shows the change on the scan: the page comes from the change's printed page, or from the scan's text when no marker leads to one, and
    /// the words the original has there are marked (#740). Returns what could not be shown.
    /// </summary>
    private async Task<string?> FollowChangeInPdfAsync( Comparison comparison, TextChange change, NavigationMap map, CancellationToken ct )
    {
        var marker = comparison.Before.PageAt( change.BeforeStart );
        var page = marker is null ? null : host.Session.Project.PageMapping.Resolve( marker, host.Pages );
        if ( page is null or < 1 || page > host.PageCount )
        {
            page = map.PdfPageAt( BookSide.Original, change.BeforeStart );
        }

        if ( page is not ( >= 1 and var mapped ) || mapped > host.PageCount )
            return DocumentSurfacesText.ChangeNavigationPdfUnmapped;
        if ( mapped != host.Session.Project.PdfPage )
        {
            host.Session.ShowPdfPage( mapped );
            await host.RenderPdfAsync();
        }

        // Text that only the revision has stands nowhere on the scan.
        var passage = change.BeforeLength == 0 ? null : map.ScanPassageAt( BookSide.Original, change.BeforeStart, change.BeforeLength, mapped );
        return await host.MarkPassageAsync( passage, ct ) || change.BeforeLength == 0 ? null : DocumentSurfacesText.ChangeNavigationPdfPageOnly;
    }

    private void SelectChangeRange( NavigationRange range, bool focusCode, bool focusDesign )
    {
        var location = range.Start;
        var view = host.Session.Workspace.ViewFor( location.Side, location.Path );
        view.Selection = new( range.Start, range.End );
        view.SelectionStart = range.Start.SourceOffset ?? 0;
        view.SelectionEnd = range.End.SourceOffset ?? view.SelectionStart;
        view.Position = range.End;
        host.SelectionChanged( location );
        if ( views[ location.Side ].Editors.TryGetValue( location.Path, out var code ) )
        {
            code.Select( view.SelectionStart, Math.Max( 0, view.SelectionEnd - view.SelectionStart ) );
            if ( focusCode )
            {
                code.TextArea.Focus();
            }
        }
        if ( location.BlockIndex is not { } block || !views[ location.Side ].TryGetDesignBlock( ( location.Path, block ), out var target ) )
            return;
        var display = EditableDesignParagraph.DisplayOf( target );
        var end = range.End.BlockIndex == block ? range.End.TextOffset : display is null ? location.TextOffset : DesignTextSelection.Length( display );
        if ( display is not null )
        {
            DesignTextSelection.Select( display, location.TextOffset, end );
        }
        if ( focusDesign && target is EditableDesignParagraph cell )
        {
            cell.OpenEditor( location.TextOffset, end );
        }
    }
}
