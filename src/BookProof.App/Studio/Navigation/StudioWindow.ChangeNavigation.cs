using Avalonia.VisualTree;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly LatestOperation _changeWork = new();
    private bool _applyingChangeNavigation;
    internal Task SelectedChangeTask = Task.CompletedTask;

    internal Task ChangeShortcutTask { get; private set; } = Task.CompletedTask;

    private void CancelChangeNavigation() => _changeWork.Cancel();

    private void UpdateActiveDocumentTabs()
    {
        var book = Session.BookFor( State.ActiveSide );
        if ( book is null )
            return;
        var rendering = _rendering;
        _rendering = true;
        try
        {
            var documents = State.OpenDocumentPathsFor( State.ActiveSide, book );
            var existing = DocumentTabs.Items.OfType<TabItem>().Select( t => t.Tag ).OfType<DocumentLocation>().ToArray();
            if ( existing.Length != documents.Count || existing.Where( ( l, i ) => l.Side != State.ActiveSide || l.Path != documents[ i ] ).Any() )
            {
                DocumentTabs.Items.Clear();
                foreach ( var path in documents )
                {
                    DocumentTabs.Items.Add( DocumentTab( State.ActiveSide, path ) );
                }
            }
            DocumentTabs.SelectedItem = DocumentTabs.Items.OfType<TabItem>().FirstOrDefault( t => t.Tag is DocumentLocation l && l.Path == State.ActivePath );
        }
        finally
        {
            _rendering = rendering;
        }
        UpdateDocumentTabStates();
    }

    private void QueueSelectedChange()
    {
        CancelSynchronization();
        UpdateSelectedChangeDetails();
        if ( _liveChange is null || _liveComparison is null || FileWriteInProgress )
            return;
        // A queued layout/caret reveal must not replace explicit review navigation.
        if ( !_pdfFocused )
        {
            SuppressBookRevealReads( State.ActiveSide );
        }

        SelectedChangeTask = NavigateSelectedChangeAsync( _liveComparison, _liveChange, _changeWork.Begin() );
    }

    private void UpdateSelectedChangeDetails( string? navigation = null )
    {
        UpdatePdfVerificationControls();
        var label = this.FindControl<TextBlock>( "StudioSelectedChangeDetails" )!;
        var change = _liveChange;
        var comparison = _liveComparison;
        if ( change is null || comparison is null )
        {
            label.Text = UiText.NoSelectedChange;
            return;
        }
        string Detail( TextProjection projection, int start, string role )
        {
            var block = projection.BlockAt( start );
            var page = projection.PageAt( start );
            return role + ": " + ( block?.Document ?? "No text anchor" ) + ( page is null ? "" : " · EPUB p. " + page.Label );
        }
        var text = $"Change {change.Number} · {change.Kind} · Committed\n" + Detail( comparison.Before, change.BeforeStart, "Original" ) + "\n" + Detail( comparison.After, change.AfterStart, "Revision" );
        if ( Session.Buffers.Any( b => b.Side == BookSide.Revision && b.Modified ) )
        {
            text += "\nCommitted comparison · revision drafts not located";
        }

        if ( CurrentPdfVerification() is { } verification )
        {
            text += $"\nManually verified against PDF page {verification.Page} · {verification.RecordedAt:yyyy-MM-dd HH:mm} UTC";
        }
        else if ( HasStalePdfVerification() )
        {
            text += "\nPrevious PDF verification is stale for this change/context. Verify again after checking the scan.";
        }

        if ( navigation is not null )
        {
            text += "\n" + navigation;
        }

        label.Text = text;
        Describe( label, text );
    }

    private async Task NavigateSelectedChangeAsync( Comparison comparison, TextChange change, LatestOperation.Ticket operation )
    {
        using var lifetime = operation;
        var ct = operation.Token;
        try
        {
            await Task.Delay( Options.Timing.ChangeNavigationMilliseconds, ct );
            var leader = ActiveSyncPane;
            var visible = VisibleSyncPanes;
            var linked = State.EffectiveSyncMode == SynchronizationMode.Locked && State.SyncScrolling && State.EffectiveSyncGroup.HasFlag( leader );
            var targets = ( leader | ( linked ? State.EffectiveSyncGroup : 0 ) ) & visible;
            var map = await GetNavigationMapAsync( ct );
            ct.ThrowIfCancellationRequested();
            if ( _liveChange?.Fingerprint != change.Fingerprint || !ReferenceEquals( _liveComparison, comparison ) || leader != ActiveSyncPane )
                return;
            var messages = new List<string>();
            var codeFocused = Views.Editors.FirstOrDefault( e => e.IsKeyboardFocusWithin )?.Tag as DocumentLocation;
            var designFocused = _activeText?.IsKeyboardFocusWithin == true;
            _applyingChangeNavigation = true;
            _restoringLocations = true;
            try
            {
                foreach ( var flow in EditorHost.GetVisualDescendants().OfType<DocumentFlowPanel>() )
                {
                    flow.SelectChangeBlock( null );
                }

                foreach ( var side in Enum.GetValues<BookSide>() )
                {
                    var flag = side == BookSide.Original ? SyncPanes.Original : SyncPanes.Revision;
                    if ( !targets.HasFlag( flag ) )
                        continue;
                    if ( side == BookSide.Revision && Session.Buffers.Any( b => b.Side == side && b.Modified ) )
                    {
                        messages.Add( "Revision drafts retained; Apply/discard before locating committed changes" );
                        continue;
                    }
                    var projection = side == BookSide.Original ? comparison.Before : comparison.After;
                    var range = map.RangeAt( projection, side, side == BookSide.Original ? change.BeforeStart : change.AfterStart, side == BookSide.Original ? change.BeforeLength : change.AfterLength );
                    if ( range is null )
                    {
                        messages.Add( side + ": no visible text anchor" );
                        continue;
                    }
                    if ( SynchronizedLocationUnavailable( range.Start ) is { } unavailable )
                    {
                        messages.Add( unavailable );
                        continue;
                    }
                    PositionSynchronizedBook( range.Start, 0, true );
                    SelectChangeRange( range, leader == flag && codeFocused?.Side == side, designFocused && State.ActiveSide == side && !_pdfFocused );
                    if ( range.Truncated )
                    {
                        messages.Add( side + ": selection continues beyond this source range" );
                    }
                }
                UpdateLayout();
            }
            finally
            {
                _applyingChangeNavigation = false;
                _restoringLocations = false;
            }
            if ( targets.HasFlag( SyncPanes.Pdf ) && !Session.Project.PdfContent.IsDefault )
            {
                var marker = comparison.Before.PageAt( change.BeforeStart );
                var page = marker is null ? null : Session.Project.PageMapping.Resolve( marker, _liveBaselinePages );
                if ( page is >= 1 && page <= _livePdfCount )
                {
                    if ( page != Session.Project.PdfPage )
                    {
                        Session.Project.PdfPage = page.Value;
                        await RenderLivePdfAsync();
                    }
                }
                else
                {
                    messages.Add( "PDF: no resolved page anchor for this change" );
                }
            }
            if ( ct.IsCancellationRequested )
                return;
            var result = messages.Count == 0 ? "Selected change located · " + ( linked ? "Locked group" : "active pane only" ) : string.Join( " · ", messages );
            UpdateSelectedChangeDetails( result );
            UpdateDocumentStatus();
            GlobalStatus.Text = result;
        }
        catch ( OperationCanceledException )
        {
        }
        catch ( Exception ex )
        {
            if ( !ct.IsCancellationRequested )
            {
                GlobalStatus.Text = UiText.Format( UiText.ChangeNavigationFailedMessage, ex.Message );
                UpdateSelectedChangeDetails( GlobalStatus.Text );
            }
        }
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
        if ( State.ActiveSide == location.Side && !_pdfFocused && location.BlockIndex is { } index )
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
        if ( location.BlockIndex is not { } block || !Views[ location.Side ].DesignBlocks.TryGetValue( ( location.Path, block ), out var target ) )
            return;
        var display = target as SelectableTextBlock ?? ( target as Grid )?.Children.OfType<SelectableTextBlock>().FirstOrDefault();
        var end = range.End.BlockIndex == block ? range.End.TextOffset : display?.Text?.Length ?? location.TextOffset;
        if ( display is not null )
        {
            display.SelectionStart = location.TextOffset;
            display.SelectionEnd = end;
        }
        target.GetVisualAncestors().OfType<DocumentFlowPanel>().FirstOrDefault()?.SelectChangeBlock( target );
        if ( focusDesign && target is Grid cell && cell.Children.OfType<TextBox>().FirstOrDefault() is { } edit && display is not null )
        {
            display.IsVisible = false;
            edit.IsVisible = true;
            edit.Focus();
            edit.SelectionStart = location.TextOffset;
            edit.SelectionEnd = end;
            edit.CaretIndex = end;
        }
    }
}
