using Avalonia.VisualTree;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    internal EditingSession Session = null!;

    private Comparison? _liveComparison => _analysis.Comparison;

    private TextChange? _liveChange;
    private IReadOnlyList<PageMarker> _liveBaselinePages = [];
    private bool _rendering;
    internal readonly DocumentViews Views = new();
    private SourceBuffer? _designChanging;

    internal Task PreviewUpdateTask { get; private set; } = Task.CompletedTask;

    private TextBox? _activeText;

    internal async Task LoadBookAsync( BookSide side, Book book )
    {
        if ( FileWriteInProgress )
        {
            throw new InvalidOperationException( UiText.WaitForTheFileWriteBeforeReplacingABook );
        }

        CaptureWorkspaceReading();
        using var input = _inputGate.Lock( DocumentHost, LeftHost, InspectorHost );
        _writeFailures.Remove( FileWrite.Project );
        _writeFailures.Remove( FileWrite.Revision );
        Session.SetBook( side, book );
        _bookRevealReads.Remove( side );
        _pdfFocused = false;
        if ( side == BookSide.Revision )
        {
            State.ActiveSide = BookSide.Revision;
        }

        SetWorkMode( State.Mode );
        await RefreshLiveAsync();
    }

    private readonly LatestOperation _reviewRefresh = new();

    internal Task RefreshLiveAsync( bool captureLocations = true )
        => _closed ? Task.CompletedTask : _reviewRefresh.RunAsync( work => RefreshWorkspaceAsync( captureLocations, work ) );

    private async Task RefreshWorkspaceAsync( bool captureLocations, LatestOperation.Ticket work )
    {
        CancelPositionStatus();
        CancelSynchronization();
        var session = Session;
        var previousComparison = _liveComparison;
        var previousChange = _liveChange;
        var previousOriginal = _analysis.ComparedOriginal;
        if ( !await _analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: work.Token ) || !work.IsCurrent || _closed || !ReferenceEquals( session, Session ) )
            return;
        if ( captureLocations )
        {
            CaptureWorkspaceReading();
        }

        _restoringLocations = true;
        var built = false;
        _rendering = true;
        try
        {
            UpdateWorkModeControls();
            CleanupLiveViews();
            var triple = State.ThreeWay && State.Mode == WorkMode.Compare;
            _pdfFocused &= triple;
            ApplyResponsiveWorkspace();
            if ( !triple )
            {
                _livePdfImage = null;
                _livePdfPageInput = null;
                _livePdfViewport = null;
                _livePdfZoomLabel = null;
            }
            var after = Session.Project.After;
            var before = Session.Project.Before;
            SetChromeText( ProjectLabel, after?.Title ?? before?.Title ?? UiText.StartOpenBook );
            _liveBaselinePages = _analysis.OriginalPages;
            _liveChange = _liveComparison is null ? null : previousComparison is null ? _liveComparison.Changes.FirstOrDefault() : ComparisonEngine.RetainSelection( previousComparison, previousChange, _liveComparison );
            var selectionLost = previousChange is not null && _liveChange is null && previousComparison?.Options == Session.Project.Options && ReferenceEquals( previousOriginal, before );
            FilterLiveChanges( !selectionLost );
            UpdateCompareScopeControls();
            RenderValidationState();
            RefreshBookExplorer();
            DocumentTabs.Items.Clear();
            var activeBook = Session.BookFor( State.ActiveSide ) ?? after ?? before;
            if ( activeBook == after )
            {
                State.ActiveSide = BookSide.Revision;
            }

            if ( activeBook == before )
            {
                State.ActiveSide = BookSide.Original;
            }

            State.ActivePath = activeBook is null ? null : State.ResourceFor( State.ActiveSide, activeBook );
            State.Editor = State.ActivePath is null ? EditorView.Design : State.ViewFor( State.ActiveSide, State.ActivePath ).Editor ?? EditorView.Design;
            foreach ( var path in activeBook is null ? [] : State.OpenDocumentPathsFor( State.ActiveSide, activeBook ) )
            {
                DocumentTabs.Items.Add( DocumentTab( State.ActiveSide, path ) );
            }

            DocumentTabs.SelectedItem = DocumentTabs.Items.OfType<TabItem>().FirstOrDefault( t => ( ( DocumentLocation ) t.Tag! ).Path == State.ActivePath );
            var panes = new List<Control>();
            if ( triple )
            {
                panes.Add( LivePdfPane() );
            }
            foreach ( var side in Enum.GetValues<BookSide>() )
            {
                if ( !triple && ( Session.BookFor( side ) is null || side == BookSide.Original && State.Mode == WorkMode.Edit && after is not null ) )
                    continue;
                panes.Add( LivePane( side ) );
            }
            EditorHost.Content = panes.Count == 0 ? new TextBlock
            {
                Text = UiText.OpenARevisionEPUBToEditOrLoadAn,
                Margin = new Thickness( 30 ),
                TextWrapping = TextWrapping.Wrap
            } : ComparisonColumns( panes );
            UpdateDocumentStatus();
            UpdateLiveCorrection();
            UpdateEditorContext();
            UpdateStyleCatalog();
            GlobalStatus.Text = State.Mode == WorkMode.Edit ? UiText.EditingRevisionLocalProcessing : UiText.Format( UiText.ChangesLocalProcessing, _liveComparison?.Changes.Count ?? 0 );
            if ( selectionLost )
            {
                GlobalStatus.Text = UiText.TheSelectedChangeNoLongerHasAUniqueOriginal;
            }

            UpdateLivePdfControls();
            UpdateFileCommands();
            if ( before is not null )
            {
                Views[ BookSide.Original ].Book = before;
            }

            if ( after is not null )
            {
                Views[ BookSide.Revision ].Book = after;
            }

            built = true;
        }
        finally
        {
            _rendering = false;
            if ( !built )
            {
                _restoringLocations = false;
            }
        }
        try
        {
            RestoreWorkspaceReading();
        }
        finally
        {
            _restoringLocations = false;
            _focusRestoredDocument = false;
        }
        foreach ( var buffer in Session.Buffers )
        {
            RestoreLinkedSelection( buffer );
        }

        QueuePositionStatus();
        await FollowLivePdfAsync();
    }

    private Control LivePane( BookSide side )
    {
        var book = Session.BookFor( side );
        var title = State.ThreeWay && State.Mode == WorkMode.Compare
            ? side == BookSide.Revision ? UiText.RevisedEpubSourceHeader : book?.IsEpub != false ? UiText.OriginalEpubSourceHeader : UiText.OriginalHtmlSourceHeader
            : SideCaption( side ).ToUpper( System.Globalization.CultureInfo.CurrentUICulture );
        if ( book is null )
        {
            var original = side == BookSide.Original;
            var source = original ? UiText.OriginalSourceName : UiText.RevisionSourceName;
            return SourcePane( title, UiText.Format( UiText.NoLoaded, source ),
                Cmd( original ? "open-original" : "open-revision", UiText.Format( UiText.Open, source ), "document" ) );
        }
        return Views.Render( side, () => BuildBookPane( side, title ) );
    }

    private Control BuildBookPane( BookSide side, string title )
    {
        var book = Session.BookFor( side )!;
        var path = State.ResourceFor( side, book );
        if ( path is null )
            return SourcePane( title,
                book.Name,
                new StackPanel
                {
                    Margin = new Thickness( 20 ),
                    Spacing = 12,
                    Children =
                    {
                        new TextBlock
                {
                    Text = UiText.NoDocumentOpenChooseAResourceFromBook,
                    TextWrapping = TextWrapping.Wrap
                },
                        Cmd( "focus-book", UiText.ChooseADocument, "outline" )
                    }
                },
                role: side == BookSide.Original ? "Read-only" : "Editable" );
        var buffers = State.Scope == BookViewScope.EntireEpub
            ? book.Documents.Concat( book.AuxiliaryDocuments.Where( d => State.OpenDocuments.GetValueOrDefault( side )?.Contains( d.Path ) == true ) )
                .Select( d => Session.Open( side, d.Path ) ).ToArray()
            : [ Session.Open( side, path ) ];
        var presentation = State.ViewFor( side, path ).Editor ?? EditorView.Design;
        Control view = presentation switch
        {
            EditorView.Code => LiveCodeDocuments( buffers ),
            EditorView.Split => LiveSplit( buffers ),
            _ => LiveDesignDocuments( buffers )
        };
        var pane = SourcePane( title, path, view, bookSide: side );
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
        var resource = Session.BookFor( buffer.Side )!.GetResourceCatalog().First( r => r.Path == buffer.Path );
        var syntax = resource.Group == ResourceGroup.Styles ? "CSS" : resource.IsContent || resource.MediaType.EndsWith( "xml", StringComparison.OrdinalIgnoreCase ) ? "XML" : null;
        var source = new NativeCodeEditor
        {
            Text = buffer.Draft,
            IsReadOnly = buffer.ReadOnly,
            ShowLineNumbers = true,
            FontFamily = Mono,
            FontSize = state.SourceFontSize * state.SourceZoom * state.Zoom,
            Padding = new Thickness( 8 ),
            WordWrap = false
        };
        ApplySourceTheme( source, syntax );
        AttachSourceFeatures( source, buffer, syntax );
        source.Document.UndoStack.SizeLimit = 0;
        AttachDraftHistory( source, buffer, EditorView.Code );
        source.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        source.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code ), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        AttachSourceContextMenu( source, buffer );
        AttachSourceCompletion( source, buffer );
        AttachSourceNavigation( source, buffer );
        source.Tag = new DocumentLocation( buffer.Side, buffer.Path );
        var sourceName = $"{buffer.Side} source code · {buffer.Path} · {( buffer.ReadOnly ? "Read-only" : "Editable draft" )}";
        Avalonia.Automation.AutomationProperties.SetName( source, sourceName );
        Avalonia.Automation.AutomationProperties.SetName( source.TextArea, sourceName );
        Avalonia.Automation.AutomationProperties.SetHelpText( source, ( buffer.ReadOnly ? "Read-only source. Select and copy text; book content cannot be edited here. " : "" ) + ResourceEditingHelp );
        RestoreCodeSelection( buffer, source, state );
        Views[ buffer.Side ].Editors[ buffer.Path ] = source;
        var syncing = false;
        source.TextArea.GotFocus += ( _, _ ) =>
        {
            if ( _rendering || !Views.IsCurrent( buffer, source ) )
                return;
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Code );
            SelectCodeParagraph( buffer, source.CaretOffset );
        };
        source.TextArea.TextView.ScrollOffsetChanged += ( _, _ ) => QueueViewportReading( buffer.Side, EditorView.Code );
        void SelectionChanged( object? sender, EventArgs args )
        {
            if ( syncing || _rendering || _restoringLocations || !Views.IsCurrent( buffer, source ) || source.Text != buffer.Draft )
                return;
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
        source.TextArea.SelectionChanged += SelectionChanged;
        source.TextArea.Caret.PositionChanged += SelectionChanged;
        void SyncSource( object? sender, EventArgs args )
        {
            if ( source.Text == buffer.Draft )
                return;
            var selection = SourceSelection.Capture( source );
            var anchor = selection.Anchor;
            var caret = selection.Active;
            syncing = true;
            try
            {
                source.Text = buffer.Draft;
                new SourceSelection( Math.Min( anchor, source.Text.Length ), Math.Min( caret, source.Text.Length ) ).Restore( source );
            }
            finally
            {
                syncing = false;
            }
        }
        buffer.Changed += SyncSource;
        Views.Register( () => buffer.Changed -= SyncSource );
        source.TextChanged += ( _, _ ) =>
        {
            if ( _rendering || !Views.IsCurrent( buffer, source ) || buffer.ReadOnly || source.Text == buffer.Draft )
                return;
            Session.UpdateDraft( buffer, source.Text );
            CaptureCodeSelection( buffer, source, state );
            if ( source.IsKeyboardFocusWithin )
            {
                SelectCodeParagraph( buffer, source.CaretOffset );
            }

            if ( State.ActiveSide == buffer.Side && State.ActivePath == buffer.Path )
            {
                UpdateDocumentStatus();
            }
        };
        return source;
    }

    private Control LiveCodeDocuments( SourceBuffer[] buffers )
    {
        if ( buffers.Length == 1 )
            return LiveCodeSurface( buffers[ 0 ] );
        var stack = new StackPanel
        {
            Spacing = 10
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
        void ActivateCode()
        {
            ActivateRenderedSubview( buffers[ 0 ].Side, State.ActiveResources.GetValueOrDefault( buffers[ 0 ].Side, buffers[ 0 ].Path ), EditorView.Code );
        }
        scroll.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateCode(), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateCode(), Avalonia.Interactivity.RoutingStrategies.Tunnel, true );
        scroll.ScrollChanged += ( _, _ ) => QueueViewportReading( buffers[ 0 ].Side, EditorView.Code );
        return scroll;
    }

    private Control LiveSplit( SourceBuffer[] buffers )
    {
        var code = LiveCodeDocuments( buffers );
        var preview = new ContentControl
        {
            Content = LiveDesignDocuments( buffers, split: true )
        };
        var validity = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness( 8, 4 ),
            Classes = { "studio-preview-state" }
        };
        var design = new Grid
        {
            RowDefinitions = new( "Auto,*" )
        };
        design.Children.Add( validity );
        Place( design, preview, 1 );
        void UpdatePreviewStatus()
        {
            var invalid = buffers.Where( b => b.Error is not null ).ToArray();
            var stale = buffers.Any( b => !Views[ b.Side ].HasCurrentDesign( b ) );
            validity.Text = invalid.Length > 0 ? UiText.Format( UiText.DesignShowsLastValidXHTMLInvalidCode, string.Join( ", ", invalid.Select( b => b.Path ) ) ) : stale ? UiText.UpdatingDesignPreview : "";
            validity.IsVisible = invalid.Length > 0 || stale;
            foreach ( var buffer in buffers.Where( b => b.Error is not null || !Views[ b.Side ].HasCurrentDesign( b ) ) )
            {
                foreach ( var editor in preview.GetVisualDescendants().OfType<TextBox>().Where( e => e.Parent is Grid { Tag: DocumentLocation location } && location.Path == buffer.Path ) )
                {
                    editor.IsReadOnly = true;
                }
            }

            var help = invalid.Length > 0 ? string.Join( "\n", invalid.Select( b => b.Path + ": " + b.Error ) ) + "\n" + UiText.InvalidDraftDesignHelp : validity.Text;
            Describe( validity, validity.Text, help );
        }
        UpdatePreviewStatus();
        var work = new LatestOperation();
        async Task RefreshPreviewAsync()
        {
            using var operation = work.Begin();
            try
            {
                await Task.Delay( Options.Timing.DraftPreviewMilliseconds, operation.Token );
                if ( !operation.IsCurrent )
                    return;
                preview.Content = LiveDesignDocuments( buffers, split: true );
                UpdatePreviewStatus();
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
        void RefreshPreview( object? sender, EventArgs args )
        {
            if ( ReferenceEquals( sender, _designChanging ) )
                return;
            UpdatePreviewStatus();
            PreviewUpdateTask = RefreshPreviewAsync();
        }
        foreach ( var buffer in buffers )
        {
            buffer.Changed += RefreshPreview;
        }

        Views.Register( () =>
        {
            work.Dispose();
            foreach ( var buffer in buffers )
            {
                buffer.Changed -= RefreshPreview;
            }
        } );
        return LinkedSplitLayout( buffers, code, design );
    }

    private void CleanupLiveViews()
    {
        _sourceEdits.Cancel();
        _pendingViewportReads.Clear();
        Views.Clear();
    }
}
