using Avalonia.VisualTree;
using Vipl.BookProof.Review.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    // Session: reset by CancelChangeNavigation.
    private readonly LatestOperation _changeWork = new();
    private readonly SuppressionScope _applyingChangeNavigation = new();
    internal Task SelectedChangeTask = Task.CompletedTask;

    internal Task ChangeShortcutTask { get; private set; } = Task.CompletedTask;

    /// <summary>Owns the glides the latest change navigation started; they outlive its task and stop when navigation is cancelled.</summary>
    private CancellationTokenSource? _changeGlides;

    private void CancelChangeNavigation()
    {
        _changeWork.Cancel();
        _changeGlides?.Cancel();
        _changeGlides?.Dispose();
        _changeGlides = null;
    }

    private void QueueSelectedChange()
    {
        CancelSynchronization();
        UpdateSelectedChangeDetails();
        if ( _liveChange is null || LiveComparison is null || FileWriteInProgress )
            return;
        // A queued layout/caret reveal must not replace explicit review navigation.
        if ( !PdfFocused )
        {
            SuppressBookRevealReads( State.ActiveSide );
        }

        // Where typing focus was when the change was requested decides where navigation keeps it, even if focus moves during the delay.
        var codeFocused = Views.Editors.FirstOrDefault( editor => editor.IsKeyboardFocusWithin )?.Tag as DocumentLocation;
        var designFocused = _activeText?.IsKeyboardFocusWithin == true;
        SelectedChangeTask = NavigateSelectedChangeAsync( _liveChange, codeFocused, designFocused, _changeWork.Begin() );
    }

    private void UpdateSelectedChangeDetails( string? navigation = null )
    {
        UpdatePdfVerificationControls();
        var label = _inspector.ChangeDetails;
        var change = _liveChange;
        var comparison = LiveComparison;
        if ( change is null || comparison is null )
        {
            label.Text = ShellText.NoSelectedChange;
            return;
        }

        var text = UiText.Format( UiText.CommittedChangeHeader, change.Number, ChangesPanel.KindLabel( change.Category ) )
                   + "\n" + Detail( comparison.Before, change.BeforeStart, ControlsText.Original )
                   + "\n" + Detail( comparison.After, change.AfterStart, ControlsText.Revision );
        if ( Session.Buffers.Any( b => b is { Side: BookSide.Revision, Modified: true } ) )
        {
            text += "\n" + UiText.CommittedChangeDraftsExcluded;
        }

        if ( CurrentPdfVerification() is { } verification )
        {
            text += "\n" + UiText.Format( UiText.ChangePdfVerificationDetails, verification.Page, verification.RecordedAt );
        }
        else if ( HasStalePdfVerification() )
        {
            text += "\n" + UiText.ChangePdfVerificationStale;
        }

        if ( navigation is not null )
        {
            text += "\n" + navigation;
        }

        label.Text = text;
        Describe( label, text );
        return;

        string Detail( TextProjection projection, int start, string role )
        {
            var block = projection.BlockAt( start );
            var page = projection.PageAt( start );
            var source = UiText.Format( UiText.ChangeSourceAnchor, role, block?.Document ?? ReviewText.NoChangeTextAnchor );
            return page is null ? source : JoinPosition( source, UiText.Format( UiText.PdfPositionLabel, page.Label ) );
        }
    }

    private async Task NavigateSelectedChangeAsync( TextChange change, DocumentLocation? codeFocused, bool designFocused, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            await Task.Delay( Options.Timing.ChangeNavigationMilliseconds, ct );
            var leader = ActiveSyncPane;
            var visible = VisibleSyncPanes;
            var linked = State is { EffectiveSyncMode: SynchronizationMode.Locked, SyncScrolling: true } && State.EffectiveSyncGroup.HasFlag( leader );
            var targets = ( leader | ( linked ? State.EffectiveSyncGroup : 0 ) ) & visible;
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( _liveChange?.Fingerprint != change.Fingerprint || LiveComparison is null || leader != ActiveSyncPane )
                return;

            // A refresh during the delay can replace the comparison while the same change stays selected; follow the current one.
            var comparison = LiveComparison;
            change = _liveChange!;
            var messages = new List<string>();
            var glides = ( _changeGlides ??= new() ).Token;
            using ( _applyingChangeNavigation.Enter() )
            {
                using ( _restoringLocations.Enter() )
                {
                    foreach ( var flow in EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>() )
                    {
                        flow.SelectChangeBlock( null );
                    }

                    foreach ( var side in Enum.GetValues<BookSide>().Where( side => targets.HasFlag( PaneFor( side ) ) ) )
                    {
                        var focusCode = leader == PaneFor( side ) && codeFocused?.Side == side;
                        var focusDesign = designFocused && State.ActiveSide == side && !PdfFocused;
                        if ( LocateChangeInBook( comparison, change, map, side, focusCode, focusDesign, glides ) is { } message )
                        {
                            messages.Add( message );
                        }
                    }
                    UpdateLayout();
                }
            }
            if ( targets.HasFlag( SyncPanes.Pdf ) && !Session.Project.PdfContent.IsDefault && !await FollowChangeInPdfAsync( comparison, change ) )
            {
                messages.Add( UiText.ChangeNavigationPdfUnmapped );
            }
            if ( ct.IsCancellationRequested )
                return;
            var result = messages.Count > 0 ? string.Join( " · ", messages ) :
                linked ? UiText.ChangeLocatedInGroup : UiText.ChangeLocatedInActivePane;
            UpdateSelectedChangeDetails( result );
            UpdateDocumentStatus();
            GlobalStatus.Text = result;
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            var failure = OperationFailure( ex, ControlsText.Changes, UiText.ChangeNavigationFailedMessage );
            if ( !ct.IsCancellationRequested && failure is not null )
            {
                GlobalStatus.Text = failure;
                UpdateSelectedChangeDetails( GlobalStatus.Text );
            }
        }
    }

    /// <summary>
    /// Positions and selects the change in one book, gliding until <paramref name="glides"/> is cancelled; returns why it
    /// could not, or a truncation note.
    /// </summary>
    private string? LocateChangeInBook( Comparison comparison, TextChange change, NavigationMap map, BookSide side, bool focusCode, bool focusDesign, CancellationToken glides )
    {
        if ( side == BookSide.Revision && Session.Buffers.Any( b => b.Side == side && b.Modified ) )
            return UiText.ChangeNavigationDraftsRetained;
        var original = side == BookSide.Original;
        var range = map.RangeAt( original ? comparison.Before : comparison.After, side, original ? change.BeforeStart : change.AfterStart, original ? change.BeforeLength : change.AfterLength );
        if ( range is null )
            return UiText.Format( UiText.ChangeNavigationNoAnchor, UiText.Caption( side ) );
        if ( SynchronizedLocationUnavailable( range.Start ) is { } unavailable )
            return unavailable;
        _ = PositionSynchronizedBook( Session.Open( side, range.Start.Path ), range.Start, 0, true, glides );
        SelectChangeRange( range, focusCode, focusDesign );
        return range.Truncated ? UiText.Format( UiText.ChangeNavigationTruncated, UiText.Caption( side ) ) : null;
    }

    /// <summary>Shows the scan page mapped from the change's printed page; false when the page does not map into the scan.</summary>
    private async Task<bool> FollowChangeInPdfAsync( Comparison comparison, TextChange change )
    {
        var marker = comparison.Before.PageAt( change.BeforeStart );
        var page = marker is null ? null : Session.Project.PageMapping.Resolve( marker, _liveBaselinePages );
        if ( page is not ( >= 1 and var mapped ) || mapped > _scan.PageCount )
            return false;
        if ( mapped == Session.Project.PdfPage )
            return true;
        Session.ShowPdfPage( mapped );
        await RenderLivePdfAsync();
        return true;
    }

    private void SelectChangeRange( NavigationRange range, bool focusCode, bool focusDesign )
    {
        var location = range.Start;
        var view = State.ViewFor( location.Side, location.Path );
        view.Selection = new( range.Start, range.End );
        view.SelectionStart = range.Start.SourceOffset ?? 0;
        view.SelectionEnd = range.End.SourceOffset ?? view.SelectionStart;
        view.Position = range.End;
        _syncReading[ location.Side ] = false;
        if ( State.ActiveSide == location.Side && !PdfFocused && location.BlockIndex is { } index )
        {
            StyleSelection = new( location.Side, location.Path, index, Session.Open( location.Side, location.Path ).Revision );
            UpdateStyleInspector();
        }
        if ( Views[ location.Side ].Editors.TryGetValue( location.Path, out var code ) )
        {
            code.Select( view.SelectionStart, Math.Max( 0, view.SelectionEnd - view.SelectionStart ) );
            if ( focusCode )
            {
                code.TextArea.Focus();
            }
        }
        if ( location.BlockIndex is not { } block || !Views[ location.Side ].TryGetDesignBlock( ( location.Path, block ), out var target ) )
            return;
        var display = EditableDesignParagraph.DisplayOf( target );
        var end = range.End.BlockIndex == block ? range.End.TextOffset : display is null ? location.TextOffset : DesignTextSelection.Length( display );
        if ( display is not null )
        {
            DesignTextSelection.Select( display, location.TextOffset, end );
        }
        target.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault()?.SelectChangeBlock( target );
        if ( focusDesign && target is EditableDesignParagraph cell )
        {
            cell.OpenEditor( location.TextOffset, end );
        }
    }
}
