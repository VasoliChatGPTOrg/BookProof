using Avalonia.VisualTree;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal EditingSession Session;

    private Comparison? LiveComparison => _analysis.Comparison;

    private TextChange? _liveChange;
    private IReadOnlyList<PageMarker> _liveBaselinePages = [];
    private readonly SuppressionScope _rendering = new();
    internal readonly DocumentViews Views = new();
    private SourceBuffer? _designChanging;

    internal Task PreviewUpdateTask { get; private set; } = Task.CompletedTask;

    private TextBox? _activeText;

    internal async Task LoadBookAsync( BookSide side, Book book )
    {
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheFileWriteBeforeReplacingABook );
        }

        CaptureWorkspaceReading();
        using var input = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        _fileWrites.ClearFailure( FileWrite.Project );
        _fileWrites.ClearFailure( FileWrite.Revision );
        Session.SetBook( side, book );
        _bookRevealReads.Remove( side );
        PdfFocused = false;
        if ( side == BookSide.Revision )
        {
            SelectSideForRebuild( BookSide.Revision );
        }

        SetWorkMode( State.Mode );
        await RefreshAfterStructureChangeAsync();
    }

    /// <summary>
    /// Detaches one book after confirmation. Pending drafts of that book refuse; its views, reading positions and the
    /// comparison decisions go with it, and the workspace switches to the layout the remaining sources support. The file
    /// the book was loaded from is not touched.
    /// </summary>
    private async Task RemoveBookAsync( BookSide side )
    {
        if ( Session.BookFor( side ) is not { } book )
            return;
        var session = Session;
        // Only revision drafts may be discarded by the removal itself; the confirmation names how many.
        var drafts = side == BookSide.Revision ? Session.Buffers.Where( buffer => buffer.Side == side && buffer.Modified ).ToArray() : [];
        var consequence = side == BookSide.Original ? UiText.RemoveOriginalConsequence
            : drafts.Length == 0 ? UiText.RemoveRevisionConsequence
            : UiText.RemoveRevisionConsequence + " " + UiText.Format( UiText.RemoveRevisionDiscardsDrafts, drafts.Length );
        if ( await Choices.RemoveSourceAsync( this, book.Title, consequence ) != ConfirmationChoice.Discard
            || !ReferenceEquals( session, Session ) || !ReferenceEquals( Session.BookFor( side ), book )
            || Session.Buffers.Count( buffer => buffer.Side == side && buffer.Modified ) != drafts.Length )
            return;
        if ( FileWriteInProgress )
        {
            throw new BookOperationRefusedException( UiText.WaitForTheFileWriteBeforeReplacingABook );
        }

        CaptureWorkspaceReading();
        foreach ( var draft in drafts )
        {
            draft.Discard();
        }

        Session.RemoveBook( side );
        _bookRevealReads.Remove( side );
        PdfFocused = false;
        if ( Session.Project.Before is null || Session.Project.After is null )
        {
            State.ThreeWay = false;
        }

        SetWorkMode( State.Mode );
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.BookSourceRemoved, SideCaption( side ) );
    }

    // Session: kept, the replacement shows its workspace through RefreshAfterStructureChangeAsync on this slot, which supersedes an earlier refresh or validation.
    private readonly LatestOperation _reviewRefresh = new();

    /// <summary>
    /// Rebuilds the workspace after a change to the book's structure, content or files, the default reaction to an edit (TD-86,
    /// #639). The reading position of every pane is captured first and restored after the rebuild, as AGENTS.md requires, and
    /// the rebuild cancels a source-changing command workflow that is still running. A newer refresh supersedes this one.
    /// </summary>
    internal Task RefreshAfterStructureChangeAsync() => RefreshLiveAsync( captureLocations: true );

    /// <summary>
    /// Rebuilds the workspace after an edit the panes already show, such as a draft typed in Code or Design, without
    /// capturing reading positions again, so the position the editing pane holds now is not replaced by an earlier capture
    /// (TD-86, #639). Like any refresh, it cancels a running source-changing command workflow and is superseded by a newer one.
    /// </summary>
    internal Task RefreshAfterDraftEditAsync() => RefreshLiveAsync( captureLocations: false );

    /// <summary>The refresh both intents share; callers name their intent with the members above (tests/ci/test_refresh_intent.py).</summary>
    internal Task RefreshLiveAsync( bool captureLocations = true )
        => _closed ? Task.CompletedTask : _reviewRefresh.RunAsync( async work =>
        {
            using var report = Work.Begin( WorkKind.Refreshing, UiText.WorkRefreshing, _reviewRefresh.Cancel );
            await RefreshWorkspaceAsync( captureLocations, work );
        } );

    private async Task RefreshWorkspaceAsync( bool captureLocations, LatestOperation.Ticket work )
    {
        CancelPositionStatus();
        CancelSynchronization();
        var session = Session;
        var previousComparison = LiveComparison;
        var previousChange = _liveChange;
        var previousOriginal = _analysis.ComparedOriginal;
        if ( !await PrepareAnalysisAsync( session, false, work.Token ) || !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) )
            return;
        _analysis.ReconcileReviewDecisions( session );
        if ( captureLocations )
        {
            CaptureWorkspaceReading();
        }

        using ( var restoring = _restoringLocations.Enter() )
        {
            using ( _rendering.Enter() )
            {
                RebuildWorkspace( previousComparison, previousChange, previousOriginal );
            }
            RestoreRefreshedReading( restoring );
        }
        QueuePositionStatus();
        await FollowLivePdfAsync();
    }

    /// <summary>Rebuilds panes, changes, explorer, tabs, status and commands for the prepared comparison.</summary>
    private void RebuildWorkspace( Comparison? previousComparison, TextChange? previousChange, Book? previousOriginal )
    {
        UpdateWorkModeControls();
        CleanupLiveViews();
        var triple = State is { ThreeWay: true, Mode: WorkMode.Compare };
        PdfFocused &= triple;
        ApplyResponsiveWorkspace();
        if ( !triple )
        {
            ReleaseLivePdfControls();
        }

        var after = Session.Project.After;
        var before = Session.Project.Before;
        ProjectLabel.Text = after?.Title ?? before?.Title ?? UiText.StartOpenBook;
        _liveBaselinePages = _analysis.OriginalPages;
        var selectionLost = RetainSelectedChange( previousComparison, previousChange, previousOriginal, before );
        FilterLiveChanges( !selectionLost );
        UpdateCompareScopeControls();
        RenderValidationState();
        RefreshBookExplorer();
        ReconcileActiveDocument( before, after );
        UpdateActiveDocumentTabs();
        var panes = WorkspacePanes( triple, after is not null );
        EditorHost.Content = panes.Count == 0 ? EmptyWorkspace() : ComparisonColumns( panes );
        UpdateDocumentStatus();
        UpdateLiveCorrection();
        UpdateEditorContext();
        UpdateStyleCatalog();
        GlobalStatus.Text = RefreshStatus( selectionLost, after );
        UpdateLivePdfControls();
        UpdateFileCommands();
        AttachLiveBooks( before, after );
    }

    /// <summary>Forgets the PDF pane controls of a layout without the scan column.</summary>
    private void ReleaseLivePdfControls()
    {
        _livePdfImage = null;
        _livePdfPageInput = null;
        _livePdfViewport = null;
        _livePdfZoomLabel = null;
    }

    /// <summary>Keeps the selected change in the new comparison; true when an unchanged comparison lost its unique original.</summary>
    private bool RetainSelectedChange( Comparison? previousComparison, TextChange? previousChange, Book? previousOriginal, Book? before )
    {
        _liveChange = LiveComparison is null ? null
            : previousComparison is not null ? ComparisonEngine.RetainSelection( previousComparison, previousChange, LiveComparison )
            : LiveComparison.Changes is [ var first, .. ] ? first : null;
        return previousChange is not null && _liveChange is null && previousComparison?.Options == Session.Project.Options && ReferenceEquals( previousOriginal, before );
    }

    private string RefreshStatus( bool selectionLost, Book? after ) => selectionLost ? UiText.TheSelectedChangeNoLongerHasAUniqueOriginal
        : State.Mode == WorkMode.Edit ? after is null ? UiText.LocalProcessing : UiText.EditingEpubLocalProcessing
        : UiText.Format( UiText.ChangesLocalProcessing, LiveComparison?.Changes.Count ?? 0 );

    /// <summary>Restores reading positions, ends the <paramref name="restoring"/> scope the rebuild began, then restores linked selections.</summary>
    private void RestoreRefreshedReading( IDisposable restoring )
    {
        try
        {
            RestoreWorkspaceReading();
        }
        finally
        {
            restoring.Dispose();
            _focusRestoredDocument = false;
        }
        foreach ( var buffer in Session.Buffers )
        {
            RestoreLinkedSelection( buffer );
        }
    }

    /// <summary>The PDF in three-way Compare, then each book side the mode shows; Edit shows only an open revision.</summary>
    private List<Control> WorkspacePanes( bool triple, bool hasRevision )
    {
        var panes = new List<Control>();
        if ( triple )
        {
            panes.Add( LivePdfPane() );
        }
        BookSide[] order = State is { Mode: WorkMode.Compare, TextPanesSwapped: true } ? [ BookSide.Revision, BookSide.Original ] : [ BookSide.Original, BookSide.Revision ];
        panes.AddRange( order
            .Where( side => State.Mode != WorkMode.Edit || side != BookSide.Original && hasRevision )
            // A reference out of view stays attached and compared; only its pane is left out.
            .Where( side => side != BookSide.Original || !triple || State.OriginalPaneShown )
            .Select( LivePane ) );

        // The Print workspace shows the print of the revision beside it.
        _printPreviewPaneShown = PrintPreviewOffered && panes.Count == 1;
        if ( _printPreviewPaneShown )
        {
            panes.Add( PrintPreviewPane() );
        }
        else
        {
            // Outside the Print workspace nobody looks at the print: work on it stops.
            QueuePrintPreview();
        }

        return panes;
    }

    private StackPanel EmptyWorkspace() => new()
    {
        Classes = { StudioClasses.EmptyWorkspace },
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
        Children =
        {
            Heading( UiText.EpubEditor ),
            Row( Cmd( "open-revision", UiText.OpenEpub, "open", true ), OutlineCommand( "open-project", UiText.OpenProject, "folder" ) )
        }
    };

    private void AttachLiveBooks( Book? before, Book? after )
    {
        if ( before is not null )
        {
            Views[ BookSide.Original ].Book = before;
        }

        if ( after is not null )
        {
            Views[ BookSide.Revision ].Book = after;
        }
    }

    private Control LivePane( BookSide side )
    {
        var book = Session.BookFor( side );
        // A pane is named by its role in the comparison, never by where it stands.
        var title = State.Mode == WorkMode.Edit ? UiText.CurrentEpubTitle
            : side == BookSide.Revision ? UiText.CurrentEpubSourceHeader
            : book?.IsEpub != false ? UiText.OriginalEpubSourceHeader : UiText.OriginalOcrSourceHeader;
        if ( book is not null )
            return Views.Render( side, () => BuildBookPane( side, title ) );
        var original = side == BookSide.Original;
        var source = original ? UiText.OriginalSourceName : UiText.RevisionSourceName;
        return SourcePane( BookSourceKind( side ), title, UiText.Format( UiText.NoLoaded, source ),
            Cmd( original ? "open-original" : "open-revision", UiText.Format( UiText.Open, source ), "document" ) );
    }

    private Control BuildBookPane( BookSide side, string title )
    {
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book );
        if ( path is null )
        {
            return SourcePane( BookSourceKind( side ),
                title,
                book.Name,
                SourcePlaceholder( UiText.NoDocumentOpenChooseAResourceFromBook, Cmd( "focus-book", UiText.ChooseADocument, "outline" ) ),
                role: side == BookSide.Original ? UiText.ReadOnly : UiText.Editable );
        }

        var buffers = State.ScopeFor( side, book ) == BookViewScope.EntireEpub
            ? book.Documents
                .Concat( book.AuxiliaryDocuments.Where( d => d.Path == path || State.OpenDocuments.GetValueOrDefault( side )?.Contains( d.Path ) == true ) )
                .Select( d => Session.Open( side, d.Path ) )
                .ToArray()
            : [ Session.Open( side, path ) ];
        var presentation = State.ViewFor( side, path ).Editor ?? EditorView.Design;
        var view = WithFloatingDocument( buffers, () => presentation switch
        {
            EditorView.Code => LiveCodeDocuments( buffers ),
            EditorView.Split => LiveSplit( buffers ),
            _ => LiveDesignDocuments( buffers )
        } );
        var pane = SourcePane( BookSourceKind( side ), title, path, view, bookSide: side );
        pane.AddHandler( PointerPressedEvent,
            ( _, _ ) =>
        {
            CancelChangeNavigation();
            _bookRevealReads.Remove( side );
            ActivateBookSource( side, State.ActiveResources.GetValueOrDefault( side, path ) );
        },
            Avalonia.Interactivity.RoutingStrategies.Bubble,
            true );
        pane.AddHandler( PointerWheelChangedEvent, ( _, _ ) =>
        {
            _bookRevealReads.Remove( side );
            CancelChangeNavigation();
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        pane.AddHandler( KeyDownEvent, ( _, _ ) => _bookRevealReads.Remove( side ), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        return pane;
    }

    private void RebuildBookPane( BookSide side )
    {
        foreach ( var key in _pendingViewportReads.Keys.Where( k => k.Side == side ).ToArray() )
        {
            _pendingViewportReads.Remove( key );
        }

        if ( Views[ side ].Host is null )
            return;
        LivePane( side );
        UpdateLayout();
    }

    private NativeCodeEditor LiveCode( SourceBuffer buffer )
    {
        var state = State.ViewFor( buffer.Side, buffer.Path );
        var resource = Session.BookFor( buffer.Side )!.GetResource( buffer.Path );
        var syntax = SourceSyntax.GrammarFor( resource );
        var source = new NativeCodeEditor
        {
            Text = buffer.Draft,
            IsReadOnly = buffer.ReadOnly,
            ShowLineNumbers = true,
            FontFamily = Mono,
            FontSize = state.SourceFontSize * state.SourceZoom * state.Zoom,
            Classes = { StudioClasses.CodeSurface },
            WordWrap = false
        };
        ApplySourceTheme( source, syntax );
        ApplyCodeGuides( source );
        AttachSourceFeatures( source, buffer, syntax );
        source.Document.UndoStack.SizeLimit = 0;
        AttachDraftHistory( source, buffer, EditorView.Code );
        source.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        source.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        AttachTouchZoom( source );
        DescribeCodeInput( source );
        AttachSourceContextMenu( source, buffer, syntax );
        AttachSourceCompletion( source, buffer );
        AttachSourceNavigation( source, buffer );
        source.Tag = new DocumentLocation( buffer.Side, buffer.Path );
        DescribeCodeEditor( source, buffer );
        RestoreCodeSelection( buffer, source, state );
        Views[ buffer.Side ].Editors[ buffer.Path ] = source;
        AttachCodeActivation( source, buffer );
        AttachCodeDraftSync( source, buffer, state );
        if ( Session.BookFor( buffer.Side )?.FindDocument( buffer.Path ) is not null )
        {
            AttachCodeAutocorrect( source, buffer );
        }
        return source;
    }

    private static void DescribeCodeEditor( NativeCodeEditor source, SourceBuffer buffer )
    {
        var sourceName = UiText.Format( UiText.SourceEditorIdentity, SideCaption( buffer.Side ), buffer.Path, buffer.ReadOnly ? UiText.ReadOnly : UiText.EditableDraft );
        Avalonia.Automation.AutomationProperties.SetName( source, sourceName );
        Avalonia.Automation.AutomationProperties.SetName( source.TextArea, sourceName );
        Avalonia.Automation.AutomationProperties.SetHelpText( source, ( buffer.ReadOnly ? UiText.ReadOnlyCodeHelpPrefix : "" ) + UiText.ResourceEditingHelp );
    }

    /// <summary>Focusing a Code surface activates its subview and paragraph; scrolling queues a viewport reading.</summary>
    private void AttachCodeActivation( NativeCodeEditor source, SourceBuffer buffer )
    {
        source.TextArea.GotFocus += ( _, _ ) =>
        {
            if ( _rendering.Suppressed || !Views.IsCurrent( buffer, source ) )
                return;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SelectCodeParagraph( buffer, source.CaretOffset );
        };
        source.TextArea.TextView.ScrollOffsetChanged += ( _, _ ) => QueueViewportReading( buffer.Side, EditorView.Code );
        source.AddHandler( RequestBringIntoViewEvent, ( _, e ) => ReplaceCaretLineRequest( source, e ) );
    }

    /// <summary>
    /// Requests to show an editor's text area stop at the editor. AvaloniaEdit asks for the caret's line with the line number as
    /// a pixel offset, and focus asks for the whole text area; an outer viewport that stacks a book's editors would scroll to
    /// the wrong place for either and record it as a reading. A focused editor's caret request becomes a request for its
    /// actual caret rectangle; focus itself and editors placed by synchronization or a restored reading keep the viewport.
    /// </summary>
    private static void ReplaceCaretLineRequest( NativeCodeEditor source, RequestBringIntoViewEventArgs e )
    {
        if ( !ReferenceEquals( e.TargetObject, source.TextArea ) )
            return;
        e.Handled = true;
        var caretLineRequest = e.TargetRect is { Width: 0, Height: 1 };
        if ( !caretLineRequest || !source.TextArea.IsKeyboardFocusWithin )
            return;
        var textView = source.TextArea.TextView;
        var caret = textView.GetVisualPosition( source.TextArea.Caret.Position, AvaloniaEdit.Rendering.VisualYPosition.LineTop ) - textView.ScrollOffset;
        textView.BringIntoView( new Rect( caret.X, caret.Y, 1, textView.DefaultLineHeight ) );
    }

    /// <summary>Keeps the Code surface and its draft equal in both directions and publishes the selection after either changes.</summary>
    private void AttachCodeDraftSync( NativeCodeEditor source, SourceBuffer buffer, DocumentViewState state )
    {
        var syncing = false;
        source.TextArea.SelectionChanged += SelectionChanged;
        source.TextArea.Caret.PositionChanged += SelectionChanged;
        buffer.Changed += SyncSource;
        Views.Register( () => buffer.Changed -= SyncSource );
        source.TextChanged += ( _, _ ) =>
        {
            if ( _rendering.Suppressed || !Views.IsCurrent( buffer, source ) || buffer.ReadOnly || source.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, source.Text );
            PublishSourceSelection();
        };
        return;

        void SelectionChanged( object? sender, EventArgs args )
        {
            if ( syncing || _rendering.Suppressed || _restoringLocations.Suppressed || !Views.IsCurrent( buffer, source ) || source.Text != buffer.Draft )
                return;
            PublishSourceSelection();
        }

        void SyncSource( object? sender, EventArgs args )
        {
            if ( source.Text == buffer.Draft )
                return;
            var selection = SourceSelection.Capture( source );
            var transformation = buffer.CurrentTransformation is { } mapping && mapping.Before == source.Text ? mapping : null;
            var anchor = transformation?.MapOffset( selection.Anchor ) ?? selection.Anchor;
            var caret = transformation?.MapOffset( selection.Active ) ?? selection.Active;
            syncing = true;
            try
            {
                source.Text = buffer.Draft;
                new SourceSelection( Math.Min( anchor, source.Text.Length ), Math.Min( caret, source.Text.Length ) ).Restore( source );
                if ( transformation is not null )
                {
                    RestoreCodeViewport( buffer.Side, transformation.MapReading( state.CodeReading ) );
                }
            }
            finally
            {
                syncing = false;
            }
        }

        void PublishSourceSelection()
        {
            CaptureCodeSelection( buffer, source, state );
            if ( source.IsKeyboardFocusWithin )
            {
                SelectCodeParagraph( buffer, source.CaretOffset );
            }

            if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
            {
                UpdateDocumentStatus();
            }
        }
    }

    private Control LiveCodeDocuments( SourceBuffer[] buffers )
    {
        if ( buffers.Length == 1 )
            return LiveCodeSurface( buffers[ 0 ] );
        var stack = new StackPanel
        {
            Classes = { StudioClasses.ResourceStack }
        };
        foreach ( var buffer in buffers )
        {
            stack.Children.Add( ResourceBoundary( buffer ) );
            stack.Children.Add( LiveCodeSurface( buffer ) );
        }
        var scroll = new ScrollViewer
        {
            Content = stack
        };
        Views[ buffers[ 0 ].Side ].CodeScroll = scroll;
        scroll.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateCode(), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateCode(), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        AttachTouchZoom( scroll );
        scroll.ScrollChanged += ( _, _ ) => QueueViewportReading( buffers[ 0 ].Side, EditorView.Code );
        return scroll;

        void ActivateCode()
        {
            ActivateRenderedSubview( buffers[ 0 ].Side, State.ActiveResources.GetValueOrDefault( buffers[ 0 ].Side, buffers[ 0 ].Path ), EditorView.Code );
        }
    }

    private Grid LiveSplit( SourceBuffer[] buffers )
    {
        var code = LiveCodeDocuments( buffers );
        var preview = new ContentControl
        {
            Content = LiveDesignDocuments( buffers, split: true )
        };
        var validity = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.PreviewState }
        };
        var design = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        design.Children.Add( validity );
        Place( design, preview, 1 );
        UpdateSplitPreviewStatus( buffers, preview, validity );
        AttachSplitPreviewRefresh( buffers, preview, validity );
        return LinkedSplitLayout( buffers, code, design );
    }

    /// <summary>Names invalid or stale drafts above the Design preview and keeps their paragraphs read-only.</summary>
    private void UpdateSplitPreviewStatus( SourceBuffer[] buffers, ContentControl preview, TextBlock validity )
    {
        var invalid = buffers.Where( b => b.Error is not null ).ToArray();
        var stale = buffers.Any( b => !Views[ b.Side ].HasCurrentDesign( b ) );
        validity.Text = invalid.Length > 0 ? UiText.Format( UiText.DesignShowsLastValidXHTMLInvalidCode, string.Join( ", ", invalid.Select( b => b.Path ) ) ) : stale ? UiText.UpdatingDesignPreview : "";
        validity.IsVisible = invalid.Length > 0 || stale;
        var disabledPaths = buffers
            .Where( buffer => buffer.Error is not null || !Views[ buffer.Side ].HasCurrentDesign( buffer ) )
            .Select( buffer => buffer.Path )
            .ToHashSet( StringComparer.Ordinal );
        foreach ( var paragraph in preview.GetVisualDescendants().OfType<EditableDesignParagraph>() )
        {
            if ( paragraph.Tag is DocumentLocation location && disabledPaths.Contains( location.Path ) )
            {
                paragraph.Editor.IsReadOnly = true;
            }
        }

        var help = invalid.Length > 0 ? string.Join( "\n", invalid.Select( b => b.Path + ": " + b.Error ) ) + "\n" + UiText.InvalidDraftDesignHelp : validity.Text;
        Describe( validity, validity.Text, help );
    }

    /// <summary>Rebuilds the Design preview after the draft preview delay whenever a draft changes outside Design.</summary>
    private void AttachSplitPreviewRefresh( SourceBuffer[] buffers, ContentControl preview, TextBlock validity )
    {
        var work = new LatestOperation();
        Views.Own( work );
        foreach ( var buffer in buffers )
        {
            buffer.Changed += RefreshPreview;
        }

        Views.Register( () =>
        {
            foreach ( var buffer in buffers )
            {
                buffer.Changed -= RefreshPreview;
            }
        } );
        return;

        void RefreshPreview( object? sender, EventArgs args )
        {
            if ( ReferenceEquals( sender, _designChanging ) )
                return;
            UpdateSplitPreviewStatus( buffers, preview, validity );
            PreviewUpdateTask = RefreshSplitPreviewAsync( buffers, preview, validity, work );
        }
    }

    private async Task RefreshSplitPreviewAsync( SourceBuffer[] buffers, ContentControl preview, TextBlock validity, LatestOperation work )
    {
        using var operation = work.Begin();
        try
        {
            await Task.Delay( Options.Timing.DraftPreviewMilliseconds, operation.Token );
            if ( !operation.IsCurrent )
                return;
            preview.Content = LiveDesignDocuments( buffers, split: true );
            UpdateSplitPreviewStatus( buffers, preview, validity );
            UpdateLayout();
            foreach ( var buffer in buffers )
            {
                RestoreLinkedSelection( buffer, true );
            }
        }
        catch ( OperationCanceledException )
        {
        }
    }

    private void CleanupLiveViews()
    {
        _syncScroll.StopAll();
        _sourceEdits.Cancel();
        _sourceCompletion.Cancel();
        _pendingViewportReads.Clear();
        Views.Clear();
    }
}
