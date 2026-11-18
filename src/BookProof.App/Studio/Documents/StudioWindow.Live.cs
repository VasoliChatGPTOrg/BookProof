using Avalonia.Controls.Documents;
using Avalonia.VisualTree;
using AngleSharp.Dom;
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
        _saveFailure = _exportFailure = null;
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
            SetChromeText( ProjectLabel, after?.Title ?? before?.Title ?? "Open an EPUB to begin" );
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
            ? side == BookSide.Revision ? "REVISED EPUB" : book?.IsEpub != false ? "ORIGINAL EPUB" : "ORIGINAL HTML"
            : side.ToString().ToUpperInvariant();
        if ( book is null )
        {
            var source = side == BookSide.Original ? "original" : "revision";
            return SourcePane( title, "No " + source + " loaded", Cmd( "open-" + source, "Open " + source, "document" ) );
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

    private Control LiveDesignDocuments( SourceBuffer[] buffers, bool split = false )
    {
        var paneViews = Views[ buffers[ 0 ].Side ];
        var paperVariant = State.DarkPaper ? "Dark" : "Light";
        var paperInk = ( IBrush ) this.FindResource( "Studio.Document." + paperVariant + "Ink" )!;
        var flow = new DocumentFlowPanel
        {
            Flow = State.Flow,
            Presentation = State.PresentationFor( buffers[ 0 ].Side ),
            Paper = ( IBrush ) this.FindResource( "Studio.Document." + paperVariant + "Paper" )!,
            Edge = ( IBrush ) this.FindResource( "Studio.Document." + paperVariant + "Edge" )!,
            Ink = paperInk
        };
        flow.Bind( DocumentFlowPanel.ChangeAccentProperty, this.GetResourceObservable( "Studio.Accent" ) );
        var ownedModels = new List<DesignDocument>();
        flow.DetachedFromVisualTree += ( _, _ ) =>
        {
            foreach ( var model in ownedModels )
            {
                paneViews.ReleaseDesign( model );
            }
        };
        foreach ( var buffer in buffers )
        {
            foreach ( var key in paneViews.DesignBlocks.Keys.Where( k => k.Path == buffer.Path ).ToArray() )
            {
                paneViews.DesignBlocks.Remove( key );
            }

            var model = new DesignDocument( buffer.ValidPreview, Session.BookFor( buffer.Side ), buffer.Path );
            paneViews.OwnDesign( model );
            ownedModels.Add( model );
            var renderedRevision = buffer.Revision;
            paneViews.DesignRevisions[ buffer.Path ] = buffer.Revision;
            if ( buffer.Error is not null && !split )
            {
                flow.Children.Add( new TextBlock
                {
                    Text = buffer.Path + " · Preview shows last valid XHTML. Fix source errors to resume Design editing.",
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                } );
            }

            var positions = MapProjectionPositions( buffer, model );
            if ( State.Scope == BookViewScope.EntireEpub )
            {
                flow.Children.Add( ResourceBoundary( buffer, design: true ) );
            }

            for ( var index = 0; index < model.Blocks.Count; index ++ )
            {
                var blockIndex = index;
                var element = model.Blocks[ index ];
                var formatting = model.Formatting( element );
                if ( formatting.GetValueOrDefault( "display" ) == "none" || formatting.GetValueOrDefault( "visibility" ) is "hidden" or "collapse" )
                    continue;
                var fontSize = StylePresentation.Length( formatting.GetValueOrDefault( "font-size" ), 16 );
                var zoom = State.ViewFor( buffer.Side, buffer.Path ).Zoom;
                var display = new SelectableTextBlock
                {
                    FontFamily = StylePresentation.Font( formatting.GetValueOrDefault( "font-family" ) ),
                    FontSize = Math.Max( 1, fontSize * zoom ),
                    LineHeight = StylePresentation.LineHeight( formatting.GetValueOrDefault( "line-height" ), fontSize ) * zoom,
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = State.DarkPaper ? paperInk : StylePresentation.Brush( formatting.GetValueOrDefault( "color" ) ) ?? paperInk,
                    Background = State.DarkPaper ? Brushes.Transparent : StylePresentation.Brush( formatting.GetValueOrDefault( "background-color" ) ),
                    TextAlignment = StylePresentation.Alignment( formatting.GetValueOrDefault( "text-align" ) ),
                    TextDecorations = StylePresentation.Decorations( formatting.GetValueOrDefault( "text-decoration" ) ),
                    FontWeight = formatting.GetValueOrDefault( "font-weight" ) is "bold" or "600" or "700" or "800" or "900" ? FontWeight.Bold : FontWeight.Normal,
                    FontStyle = formatting.GetValueOrDefault( "font-style" ) is "italic" or "oblique" ? FontStyle.Italic : FontStyle.Normal
                };
                AddInlines( display.Inlines!, element, positions: positions, side: buffer.Side );
                display.Tag = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id )
                {
                    SourceOffset = element.SourceReference?.Position.Index
                };
                display.GotFocus += ( _, _ ) =>
                {
                    if ( paneViews.Owns( model ) && !_rendering && !_restoringLocations )
                    {
                        ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
                        SelectParagraph( buffer, blockIndex );
                    }
                };
                var updatingDisplay = false;
                display.PropertyChanged += ( _, e ) =>
                {
                    if ( !updatingDisplay && paneViews.Owns( model ) && !_rendering && !_restoringLocations && renderedRevision == buffer.Revision && ( e.Property == SelectableTextBlock.SelectionStartProperty || e.Property == SelectableTextBlock.SelectionEndProperty ) )
                    {
                        CaptureDesignSelection( buffer, blockIndex, element.Id, display.SelectionStart, display.SelectionEnd, element.TextContent.Length );
                    }
                };
                display.AddHandler( Avalonia.Input.InputElement.PointerPressedEvent,
                    ( _, _ ) =>
                {
                    ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
                    SelectParagraph( buffer, blockIndex );
                },
                    Avalonia.Interactivity.RoutingStrategies.Tunnel,
                    true );
                AttachDraftHistory( display, buffer, EditorView.Design );
                if ( buffer.ReadOnly )
                {
                    AttachOriginalReading( display, buffer );
                }

                if ( buffer.ReadOnly || buffer.Error is not null )
                {
                    flow.Children.Add( display );
                    paneViews.DesignBlocks[ ( buffer.Path, index ) ] = display;
                    continue;
                }
                var edit = new TextBox
                {
                    IsUndoEnabled = false,
                    Text = element.TextContent,
                    FontFamily = display.FontFamily,
                    FontSize = display.FontSize,
                    FontWeight = display.FontWeight,
                    FontStyle = display.FontStyle,
                    Foreground = display.Foreground,
                    CaretBrush = display.Foreground,
                    TextAlignment = display.TextAlignment,
                    TextWrapping = TextWrapping.Wrap,
                    AcceptsReturn = true,
                    BorderThickness = new Thickness( 0 ),
                    Background = Brushes.Transparent,
                    Padding = new Thickness( 0 ),
                    IsVisible = false
                };
                AttachDraftHistory( edit, buffer, EditorView.Design );
                AttachDesignDraftMenu( edit, buffer );
                var cell = new Grid
                {
                    Tag = display.Tag,
                    Children = { display, edit }
                };
                paneViews.DesignBlocks[ ( buffer.Path, index ) ] = cell;
                display.AddHandler( Avalonia.Input.InputElement.PointerPressedEvent,
                    ( _, e ) =>
                {
                    if ( e.ClickCount == 2 && paneViews.Owns( model ) )
                    {
                        display.IsVisible = false;
                        edit.IsVisible = true;
                        edit.Focus();
                        edit.CaretIndex = edit.Text?.Length ?? 0;
                        e.Handled = true;
                    }
                },
                    Avalonia.Interactivity.RoutingStrategies.Tunnel,
                    true );
                void RememberDesignSelection()
                {
                    if ( !paneViews.Owns( model ) || _rendering || _restoringLocations || renderedRevision != buffer.Revision )
                        return;
                    var start = Math.Min( edit.SelectionStart, edit.SelectionEnd );
                    var end = Math.Max( edit.SelectionStart, edit.SelectionEnd );
                    var anchor = start == end ? edit.CaretIndex : edit.CaretIndex <= start ? end : start;
                    CaptureDesignSelection( buffer, blockIndex, element.Id, anchor, edit.CaretIndex, element.TextContent.Length );
                }
                edit.PropertyChanged += ( _, e ) =>
                {
                    if ( e.Property == TextBox.CaretIndexProperty || e.Property == TextBox.SelectionStartProperty || e.Property == TextBox.SelectionEndProperty )
                    {
                        RememberDesignSelection();
                    }
                };
                edit.GotFocus += ( _, _ ) =>
                {
                    _activeText = edit;
                    ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
                    SelectParagraph( buffer, blockIndex );
                    RememberDesignSelection();
                };
                edit.TextChanged += ( _, _ ) =>
                {
                    if ( !paneViews.Owns( model ) || _rendering || ( edit.Text ?? "" ) == element.TextContent )
                        return;
                    if ( renderedRevision != buffer.Revision )
                    {
                        edit.IsReadOnly = true;
                        DocumentStatus.Text = UiText.DocumentChangedInAnotherViewReopenThisParagraphBefore;
                        return;
                    }
                    model.ReplaceBlockText( element, edit.Text ?? "" );
                    _designChanging = buffer;
                    try
                    {
                        Session.UpdateDraft( buffer, model.Source );
                        renderedRevision = buffer.Revision;
                        paneViews.DesignRevisions[ buffer.Path ] = buffer.Revision;
                        SelectParagraph( buffer, blockIndex );
                        RememberDesignSelection();
                    }
                    finally
                    {
                        _designChanging = null;
                    }
                };
                edit.LostFocus += ( _, _ ) =>
                {
                    if ( !paneViews.Owns( model ) )
                        return;
                    RememberDesignSelection();
                    updatingDisplay = true;
                    try
                    {
                        display.Inlines!.Clear();
                        AddInlines( display.Inlines, element, positions: buffer.Modified ? null : positions, side: buffer.Side );
                        display.IsVisible = true;
                        edit.IsVisible = false;
                    }
                    finally
                    {
                        updatingDisplay = false;
                    }
                };
                ToolTip.SetTip( cell, UiText.DoubleClickToEditThisParagraph );
                flow.Children.Add( cell );
            }
        }
        var scroll = new ScrollViewer
        {
            Content = flow,
            HorizontalScrollBarVisibility = State.PresentationFor( buffers[ 0 ].Side ).FitToPane ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        scroll.ScrollChanged += ( _, _ ) => QueueViewportReading( buffers[ 0 ].Side, EditorView.Design );
        scroll.AddHandler( PointerWheelChangedEvent,
            ( _, _ ) =>
        {
            var path = State.DesignReadingResources.GetValueOrDefault( buffers[ 0 ].Side, buffers[ 0 ].Path );
            ActivateRenderedSubview( buffers[ 0 ].Side, path, EditorView.Design );
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
        scroll.AddHandler( PointerPressedEvent,
            ( _, _ ) => ActivateRenderedSubview( buffers[ 0 ].Side, State.DesignReadingResources.GetValueOrDefault( buffers[ 0 ].Side, buffers[ 0 ].Path ), EditorView.Design ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel,
            true );
        foreach ( var buffer in buffers )
        {
            paneViews.DesignScrolls[ buffer.Path ] = scroll;
        }

        if ( !State.ShowRuler )
            return scroll;
        var ruled = new Grid
        {
            RowDefinitions = new( "20,*" )
        };
        ruled.Children.Add( new DocumentRuler( flow )
        {
            Height = 20,
            IsHitTestVisible = false,
            ClipToBounds = true
        } );
        Place( ruled, scroll, 1 );
        return ruled;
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
            validity.Text = invalid.Length > 0 ? "Design shows last valid XHTML · invalid Code: " + string.Join( ", ", invalid.Select( b => b.Path ) ) : stale ? "Updating Design preview…" : "";
            validity.IsVisible = invalid.Length > 0 || stale;
            foreach ( var buffer in buffers.Where( b => b.Error is not null || !Views[ b.Side ].HasCurrentDesign( b ) ) )
            {
                foreach ( var editor in preview.GetVisualDescendants().OfType<TextBox>().Where( e => e.Parent is Grid { Tag: DocumentLocation location } && location.Path == buffer.Path ) )
                {
                    editor.IsReadOnly = true;
                }
            }

            var help = invalid.Length > 0 ? string.Join( "\n", invalid.Select( b => b.Path + ": " + b.Error ) ) + "\nThe invalid draft is retained. Design cannot replace it; fix Code or explicitly discard the draft." : validity.Text;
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

    private Dictionary<IText, int> MapProjectionPositions( SourceBuffer buffer, DesignDocument model )
    {
        var result = new Dictionary<IText, int>();
        if ( State.Mode != WorkMode.Compare || buffer.Modified || _liveComparison is null )
            return result;
        var projection = buffer.Side == BookSide.Original ? _liveComparison.Before : _liveComparison.After;
        var segments = projection.Segments.Where( s => s.Document.Path == buffer.Path ).ToDictionary( s => s.Node, s => s.Start );
        var original = projection.Book.AllDocuments.FirstOrDefault( document => document.Path == buffer.Path )?.Dom.Body;
        var copy = model.Blocks.FirstOrDefault()?.Owner?.Body;
        if ( original is null || copy is null )
            return result;
        void Map( INode left, INode right )
        {
            if ( left is IText lt && right is IText rt && lt.Data == rt.Data && segments.TryGetValue( lt, out var position ) )
            {
                result[ rt ] = position;
            }

            if ( left.ChildNodes.Length != right.ChildNodes.Length )
                return;
            for ( var i = 0; i < left.ChildNodes.Length; i ++ )
            {
                Map( left.ChildNodes[ i ], right.ChildNodes[ i ] );
            }
        }
        Map( original, copy );
        return result;
    }

    private void AddInlines( InlineCollection target, INode node, bool bold = false, bool italic = false, Dictionary<IText, int>? positions = null, BookSide side = BookSide.Revision )
    {
        if ( node is IText text )
        {
            var start = 0;
            var mapped = positions?.TryGetValue( text, out start ) == true;
            var changes = mapped ? _liveComparison!.Changes.Where( c => start < ( side == BookSide.Original ? c.BeforeStart + c.BeforeLength : c.AfterStart + c.AfterLength ) && start + text.Data.Length > ( side == BookSide.Original ? c.BeforeStart : c.AfterStart ) ).ToArray() : [];
            var cuts = new SortedSet<int> { 0, text.Data.Length };
            foreach ( var change in changes )
            {
                var a = ( side == BookSide.Original ? change.BeforeStart : change.AfterStart ) - start;
                var b = a + ( side == BookSide.Original ? change.BeforeLength : change.AfterLength );
                cuts.Add( Math.Clamp( a, 0, text.Data.Length ) );
                cuts.Add( Math.Clamp( b, 0, text.Data.Length ) );
            }
            var points = cuts.ToArray();
            for ( var i = 0; i < points.Length - 1; i ++ )
            {
                var a = points[ i ];
                var b = points[ i + 1 ];
                var changed = changes.Any( c => start + a < ( side == BookSide.Original ? c.BeforeStart + c.BeforeLength : c.AfterStart + c.AfterLength ) && start + b > ( side == BookSide.Original ? c.BeforeStart : c.AfterStart ) );
                var run = new Run( text.Data[ a .. b ] );
                if ( bold )
                {
                    run.FontWeight = FontWeight.Bold;
                }

                if ( italic )
                {
                    run.FontStyle = FontStyle.Italic;
                }

                if ( changed )
                {
                    var token = side == BookSide.Original ? "Delete" : "Insert";
                    run.Bind( Run.BackgroundProperty, this.GetResourceObservable( "Studio.Diff." + token + "Background" ) );
                    run.Bind( Run.ForegroundProperty, this.GetResourceObservable( "Studio.Diff." + token + "Text" ) );
                    run.TextDecorations = side == BookSide.Original ? TextDecorations.Strikethrough : TextDecorations.Underline;
                }
                target.Add( run );
            }
            return;
        }
        if ( node is IElement el )
        {
            if ( el.LocalName is HtmlTags.Script or HtmlTags.Style or HtmlTags.Template )
                return;
            bold |= el.LocalName is HtmlTags.Bold or HtmlTags.Strong;
            italic |= el.LocalName is HtmlTags.Italic or HtmlTags.Emphasis or HtmlTags.Cite;
            if ( el.LocalName == HtmlTags.LineBreak )
            {
                target.Add( new LineBreak() );
            }
        }
        foreach ( var child in node.ChildNodes )
        {
            AddInlines( target, child, bold, italic, positions, side );
        }
    }
}
