using System.Runtime.CompilerServices;
using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Builds the Design viewport and owns its deferred blocks, editing controls and selection lifetime.</summary>
public sealed class DesignSurface( IDesignSurfaceHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>The buffer whose own synchronous notification should not rebuild the paragraph being typed into.</summary>
    public SourceBuffer? Changing { get; private set; }

    /// <summary>The renderer of a side's Design blocks in the window's paper, reading scheme and fonts.</summary>
    private DesignTextRenderer NewDesignRenderer( BookSide side, DocumentPresentation presentation, UniformComparison? uniform ) => new( host.Theme,
        side,
        State.DarkPaper,
        State.Mode == WorkMode.Compare && ( State.ShowOcrDifferences || uniform is not null ) ? host.LiveComparison : null,
        presentation,
        State,
        BookFontFaces.For( Session.BookFor( side ) ),
        host.Reading,
        uniform );

    public Control Render( SourceBuffer[] buffers, bool split = false )
    {
        var ( side, firstPath ) = ( buffers[ 0 ].Side, buffers[ 0 ].Path );
        var pane = host.Views[ side ];
        var reading = host.Reading;
        var uniform = host.ActiveUniformComparison;
        var presentation = uniform is null ? reading.ApplyTo( State.PresentationFor( side ) ) : UniformComparisonLayout.Paper( uniform );
        var renderer = NewDesignRenderer( side, presentation, uniform );
        var flow = new DocumentFlowPanel
        {
            Flow = State.Flow,
            ShowBlockBoundaries = State.ShowBlockBoundaries,
            PageBreaks = State.PageBreaks,
            Presentation = presentation,
            PagesProgressRightToLeft = TextDirection.PagesProgressRightToLeft( Session.BookFor( side ) ),
            ComparisonAlignment = uniform is null ? null : new( host.QueueUniformComparisonWidth ),
            Paper = renderer.Paper,
            Edge = renderer.Edge,
            Ink = renderer.Ink
        };
        flow.Bind( DocumentFlowPanel.ChangeAccentProperty, host.Theme.GetResourceObservable( "Studio.Accent" ) );

        var documents = buffers.Select( buffer => pane.OpenDesign( buffer, Session.BookFor( side ) ) ).ToArray();
        if ( flow.ComparisonAlignment is not null )
        {
            foreach ( var buffer in buffers )
            {
                buffer.Changed += InvalidateAlignment;
            }
        }
        flow.DetachedFromVisualTree += ( _, _ ) =>
        {
            foreach ( var document in documents )
            {
                document.Buffer.Changed -= InvalidateAlignment;
                pane.ReleaseDesign( document );
            }
        };
        var virtualize = documents.Sum( document => document.Model.Blocks.Count ) >= host.VirtualizationThreshold;
        foreach ( var document in documents )
        {
            PopulateDesignDocument( flow, renderer, document, split, virtualize );
        }

        var scroll = new ScrollViewer
        {
            Content = flow,
            HorizontalScrollBarVisibility = flow.Presentation.FitToPane ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto
        };
        // A reading scheme colors the canvas (#434); without one the theme's own, hit-testable background stays, so the wheel
        // over the margin beside the paper still reaches this pane.
        if ( renderer.Canvas is { } canvas )
        {
            scroll.Background = canvas;
        }

        if ( uniform is not null )
        {
            scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Visible;
            scroll.AttachedToVisualTree += ( _, _ ) => host.QueueUniformComparisonWidth();
            scroll.DetachedFromVisualTree += ( _, _ ) => host.QueueUniformComparisonWidth();
        }
        scroll.ScrollChanged += ( _, args ) =>
        {
            if ( uniform is not null && args.ViewportDelta.X != 0 )
            {
                host.QueueUniformComparisonWidth();
                return;
            }
            host.QueueViewportReading( side, EditorView.Design );
        };
        scroll.AddHandler( InputElement.PointerWheelChangedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        host.AttachTouchZoom( scroll );
        pane.DesignScroll = scroll;
        host.DesignRanges.Attach( scroll, side );
        if ( flow.DeferredBlocks.Count > 0 )
        {
            var viewport = new DesignViewport( flow, scroll, host.OverscanViewports );
            host.Views.Own( viewport );
        }

        if ( !State.ShowRuler )
            return scroll;
        var ruled = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Ruler.Rows" )
        };
        ruled.Children.Add( new DocumentRuler( flow )
        {
            IsHitTestVisible = false,
            ClipToBounds = true
        } );
        Place( ruled, scroll, 1 );
        return ruled;

        void InvalidateAlignment( object? sender, EventArgs args ) => host.QueueUniformComparisonWidth();

        void ActivateDesign() => host.ActivateRenderedSubview( side,
            State.DesignReadingResources.GetValueOrDefault( side, firstPath ), EditorView.Design );
    }

    private void PopulateDesignDocument( DocumentFlowPanel flow, DesignTextRenderer renderer, RenderedDesignDocument document, bool split, bool virtualize )
    {
        var buffer = document.Buffer;
        if ( buffer.Error is not null && !split )
        {
            flow.Children.Add( new TextBlock
            {
                Text = ControlsText.Format( DocumentSurfacesText.LastValidDesignPreview, buffer.Path ),
                TextWrapping = TextWrapping.Wrap,
                Classes = { StudioClasses.Muted }
            } );
        }
        if ( Session.BookFor( buffer.Side ) is { } book && State.ScopeFor( buffer.Side, book ) == BookViewScope.EntireEpub )
        {
            flow.Children.Add( host.ResourceBoundary( buffer ) );
        }

        var positions = renderer.MapPositions( buffer, document.Model );
        var zoom = host.ActiveUniformComparison?.Zoom ?? State.ViewFor( buffer.Side, buffer.Path ).Zoom;
        var presented = new Dictionary<IElement, Control?>( ReferenceEqualityComparer.Instance );
        for ( var index = 0; index < document.Model.Blocks.Count; index ++ )
        {
            var element = document.Model.Blocks[ index ];
            var formatting = DesignDocument.Formatting( element );
            if ( CssProperties.HidesContent( formatting.GetValueOrDefault( CssProperties.Display ), formatting.GetValueOrDefault( CssProperties.Visibility ) ) )
            {
                presented.Add( element, null );
                continue;
            }
            var blockIndex = index;
            var location = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id )
            {
                SourceOffset = DesignDocument.SourceStart( element ),
                BlockIndex = blockIndex
            };
            Control block;
            if ( virtualize )
            {
                var deferred = new DeferredDesignParagraph( element.TextContent.Length, zoom, Build )
                {
                    Tag = location
                };
                flow.DeferredBlocks.Add( deferred );
                block = deferred;
            }
            else
            {
                block = Build();
            }
            block.Classes.Add( StudioClasses.Markers.DesignBlockBoundary );
            document.Blocks.Add( index, block );
            presented.Add( element, block );
            continue;
            Control Build() => CreateDesignParagraph( document, blockIndex, renderer, positions, zoom, formatting, location );
        }
        if ( document.Model.Body is not { } body )
            return;
        var structure = new DesignStructureRenderer( document, renderer, presented, zoom, host.Events,
            element => host.Events.Start( () => OpenDesignSourceAsync( document, element ) ),
            element => SelectDesignImage( document, element ) );
        var items = structure.Children( body ).ToList();
        if ( positions is not null && flow.ComparisonAlignment is { } alignment )
        {
            RegisterAlignmentAnchors( alignment, flow.FlowItemCount, document, items, positions );
        }
        flow.Children.AddRange( items );
        AddPrintedPageMarks( flow, document, items );
        host.AddAnnotationNotes( flow, document );
    }

    private static void RegisterAlignmentAnchors( DesignAlignment alignment, int startIndex, RenderedDesignDocument document, IReadOnlyList<Control> items,
        IReadOnlyDictionary<IText, int> positions )
    {
        for ( var index = 0; index < items.Count; index ++ )
        {
            if ( items[ index ].Tag is not DocumentLocation { BlockIndex: { } block } )
                continue;
            var element = document.Model.Blocks[ block ];
            var text = DesignDocument.TextNodes( element ).Where( node => node.Data.Length > 0 ).ToArray();
            if ( text.Length == 0 || !text.All( positions.ContainsKey ) )
                continue;
            var start = positions[ text[ 0 ] ];
            var last = text[ ^ 1 ];
            alignment.Register( startIndex + index, document.Buffer, start, positions[ last ] + last.Data.Length - start, element.LocalName );
        }
    }

    /// <summary>
    /// Places the document's own printed page markers on the flow items that show their blocks; a document without markers has
    /// none. A marker in a hidden block opens the next shown block.
    /// </summary>
    private static void AddPrintedPageMarks( DocumentFlowPanel flow, RenderedDesignDocument document, IReadOnlyList<Control> items )
    {
        var breaks = PrintedPageBreaks.Of( document.Model );
        if ( breaks.Count == 0 )
            return;
        var shown = new Dictionary<int, List<PrintedBreak>>();
        foreach ( var mark in breaks )
        {
            var index = mark.BlockIndex;
            while ( index < document.Model.Blocks.Count && !document.Blocks.ContainsKey( index ) )
            {
                index ++;
            }

            if ( index == document.Model.Blocks.Count )
                continue;
            var placed = index == mark.BlockIndex ? mark : mark with
            {
                BlockIndex = index,
                TextOffset = 0
            };
            if ( !shown.TryGetValue( index, out var marks ) )
            {
                shown[ index ] = marks = [];
            }

            marks.Add( placed );
        }

        var indexes = new Dictionary<Control, int>( ReferenceEqualityComparer.Instance );
        foreach ( var ( index, block ) in document.Blocks )
        {
            indexes[ block ] = index;
        }

        foreach ( var item in items )
        {
            var first = true;
            foreach ( var block in item.GetLogicalDescendants().Prepend( item ).OfType<Control>().Where( indexes.ContainsKey ) )
            {
                var index = indexes[ block ];
                foreach ( var mark in shown.GetValueOrDefault( index ) ?? [] )
                {
                    flow.PrintedMarks.Add( new( item, block, mark, document.Model.Blocks[ index ].TextContent.Length, first && mark.TextOffset == 0 ) );
                }

                first = false;
            }
        }
    }

    private Control CreateDesignParagraph( RenderedDesignDocument document, int index, DesignTextRenderer renderer,
        IReadOnlyDictionary<IText, int>? positions, double zoom, IReadOnlyDictionary<string, string> formatting, DocumentLocation location )
    {
        var element = document.Model.Blocks[ index ];
        var display = renderer.CreateBlock( formatting, element.LocalName, zoom );
        renderer.ApplyDirection( display, TextDirection.IsRightToLeft( element ), formatting );
        renderer.Fill( display, element, positions );
        host.ApplyAnnotationMarks( document, index, display );
        host.InkInput.Attach( document, index, display, zoom );
        display.Tag = location;
        var paragraph = BindDesignParagraph( document, index, element, display, renderer, positions );
        RestoreDesignSelection( document.Buffer, index, display );
        return paragraph;
    }

    private void RestoreDesignSelection( SourceBuffer buffer, int index, SelectableTextBlock display )
    {
        var selection = State.ViewFor( buffer.Side, buffer.Path ).Selection;
        if ( selection?.Anchor.BlockIndex is not { } anchor || selection.Active.BlockIndex is not { } active ||
            index < Math.Min( anchor, active ) || index > Math.Max( anchor, active ) )
            return;
        var reverse = selection.Direction == SelectionDirection.Backward;
        var first = index == Math.Min( anchor, active ) ? ( reverse ? selection.Active : selection.Anchor ).TextOffset : 0;
        var last = index == Math.Max( anchor, active ) ? ( reverse ? selection.Anchor : selection.Active ).TextOffset : DesignTextSelection.Length( display );
        DesignTextSelection.Select( display, reverse ? last : first, reverse ? first : last );
    }

    private async Task OpenDesignSourceAsync( RenderedDesignDocument document, IElement element )
    {
        if ( !document.IsOpen || host.Closed )
            return;
        var buffer = document.Buffer;
        var session = Session;
        var offset = document.IsCurrent ? document.Model.CurrentSourceOffset( element ) : null;
        var location = new DocumentLocation( buffer.Side, buffer.Path, element.Id )
        {
            SourceOffset = offset
        };
        host.ActivateBookSource( buffer.Side, buffer.Path );
        await host.SetActiveEditorAsync( EditorView.Code );
        if ( host.Closed || !ReferenceEquals( session, Session ) )
            return;
        host.NavigateToBookLocation( location, buffer );
    }

    private void SelectDesignImage( RenderedDesignDocument document, IElement element )
    {
        if ( !document.IsCurrent || host.Closed || document.Model.CurrentSourceOffset( element ) is not { } offset )
            return;
        var buffer = document.Buffer;
        host.ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
        var location = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id )
        {
            SourceOffset = offset
        };
        var view = State.ViewFor( buffer.Side, buffer.Path );
        view.Position = location;
        view.Selection = new( location, location );
        view.SelectionStart = view.SelectionEnd = offset;
        host.UpdateDocumentStatus();
    }

    private Control BindDesignParagraph( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display,
        DesignTextRenderer renderer, IReadOnlyDictionary<IText, int>? positions )
    {
        var buffer = document.Buffer;
        var refreshingDisplay = new StrongBox<bool>();
        BindDesignDisplay( document, blockIndex, element, display, refreshingDisplay );
        if ( buffer.ReadOnly || buffer.Error is not null )
            return display;
        if ( !DesignTextRenderer.HasUnrenderedText( element ) && document.Model.CanEditBlock( element ) )
            return DesignParagraphEditor( document, blockIndex, element, display, renderer, positions, refreshingDisplay );
        var help = ErrorText.DesignMarkupRequiresCodeEditing;
        ToolTip.SetTip( display, help );
        AutomationProperties.SetHelpText( display, help );
        return display;
    }

    private void AttachOriginalReading( SelectableTextBlock display, SourceBuffer buffer )
    {
        AutomationProperties.SetHelpText( display, ControlsText.Format( DocumentSurfacesText.ReadOnlyOriginalSelectTextToCopy, buffer.Path, host.CopyShortcut ) );
        var copy = new MenuItem
        {
            Header = DocumentSurfacesText.CopySelectedText
        };
        var all = new MenuItem
        {
            Header = DocumentSurfacesText.SelectParagraph
        };
        copy.Click += ( _, _ ) => display.Copy();
        all.Click += ( _, _ ) => display.SelectAll();
        var menu = new ContextMenu
        {
            Items = { copy, all }
        };
        menu.Opening += ( _, _ ) => copy.IsEnabled = display.CanCopy;
        display.ContextMenu = menu;
    }

    private bool CanRememberDesignSelection( RenderedDesignDocument document, int block, Control control ) =>
        document.IsCurrent && document.OwnsControl( block, control ) && !host.Rendering && !host.RestoringLocations;

    private void ActivateDesignParagraph( SourceBuffer buffer, int blockIndex )
    {
        host.ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
        host.SelectParagraph( buffer, blockIndex );
    }

    /// <summary>Focus and pointer input activate the paragraph; selection changes are remembered unless the display is being refilled.</summary>
    private void BindDesignDisplay( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display, StrongBox<bool> refreshingDisplay )
    {
        var buffer = document.Buffer;
        display.GotFocus += ( _, _ ) =>
        {
            if ( document.IsOpen && document.OwnsControl( blockIndex, display ) && !host.Rendering && !host.RestoringLocations )
            {
                ActivateDesignParagraph( buffer, blockIndex );
            }
        };
        display.PropertyChanged += ( _, args ) =>
        {
            if ( display is DesignTextBlock { ReleasingFocus: true } || refreshingDisplay.Value || !CanRememberDesignSelection( document, blockIndex, display ) || args.Property != SelectableTextBlock.SelectionStartProperty && args.Property != SelectableTextBlock.SelectionEndProperty )
                return;
            var anchor = DesignTextSelection.TextOffset( display, display.SelectionStart );
            var caret = DesignTextSelection.TextOffset( display, display.SelectionEnd );
            host.Linked.CaptureDesignSelection( buffer, blockIndex, element.Id, anchor, caret, element.TextContent.Length );
        };
        display.AddHandler( InputElement.PointerPressedEvent, ( _, _ ) => ActivateDesignParagraph( buffer, blockIndex ), RoutingStrategies.Tunnel, true );
        host.AttachDraftHistory( display, buffer, EditorView.Design );
        if ( buffer.ReadOnly )
        {
            AttachOriginalReading( display, buffer );
        }
    }

    /// <summary>An editable paragraph opens the native text editor on a click and refills the rendered display when it closes.</summary>
    private EditableDesignParagraph DesignParagraphEditor( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display,
        DesignTextRenderer renderer, IReadOnlyDictionary<IText, int>? positions, StrongBox<bool> refreshingDisplay )
    {
        var buffer = document.Buffer;
        var edit = new DesignParagraphTextBox( element, display, renderer.UsesUniformTypography );
        host.AttachDraftHistory( edit, buffer, EditorView.Design );
        if ( element.LocalName != HtmlTags.Preformatted )
        {
            host.AttachAutocorrect( edit, buffer, element );
        }
        host.AttachDesignDraftMenu( edit, buffer );
        var cell = new EditableDesignParagraph( display,
            edit,
            () => host.InkInput.ActiveInkMode is null && buffer.Error is null && document.IsCurrent && document.OwnsControl( blockIndex, edit ) && !edit.IsReadOnly,
            ( text, source ) => document.Model.EditingOffset( element, text, source ) );
        host.AttachDesignParagraphKeys( edit, document, element );

        edit.PropertyChanged += ( _, args ) =>
        {
            if ( args.Property == TextBox.CaretIndexProperty || args.Property == TextBox.SelectionStartProperty || args.Property == TextBox.SelectionEndProperty )
            {
                RememberEditorSelection();
            }
        };
        edit.GotFocus += ( _, _ ) =>
        {
            host.ActivateEditor( edit );
            ActivateDesignParagraph( buffer, blockIndex );
            RememberEditorSelection();
        };
        edit.TextChanging += ( _, _ ) => UpdateDesignDraft( document, element, edit, blockIndex, RememberEditorSelection );
        edit.LostFocus += ( _, _ ) =>
        {
            if ( !document.IsOpen )
                return;
            RememberEditorSelection();
            refreshingDisplay.Value = true;
            try
            {
                renderer.Fill( display, element, buffer.Modified ? null : positions );
                RestoreDesignSelection( buffer, blockIndex, display );
                display.IsVisible = true;
                edit.IsVisible = false;
            }
            finally
            {
                refreshingDisplay.Value = false;
            }
        };
        return cell;

        void RememberEditorSelection()
        {
            if ( !CanRememberDesignSelection( document, blockIndex, edit ) )
                return;
            var start = Math.Min( edit.SelectionStart, edit.SelectionEnd );
            var end = Math.Max( edit.SelectionStart, edit.SelectionEnd );
            var anchor = start == end ? edit.CaretIndex : edit.CaretIndex <= start ? end : start;
            var first = document.Model.EditingPosition( element, anchor );
            var last = document.Model.EditingPosition( element, edit.CaretIndex );
            host.Linked.CaptureDesignSelection( buffer, blockIndex, element.Id, first.TextOffset, last.TextOffset, element.TextContent.Length, first.SourceOffset, last.SourceOffset );
        }
    }

    private void UpdateDesignDraft( RenderedDesignDocument document, IElement element, DesignParagraphTextBox edit, int blockIndex, Action rememberSelection )
    {
        var text = edit.Text ?? "";
        if ( !document.IsOpen || !document.OwnsControl( blockIndex, edit ) || host.Rendering || text == DesignDocument.EditingText( element ) )
            return;
        if ( !document.IsCurrent )
        {
            edit.IsReadOnly = true;
            host.ShowStatus( DocumentSurfacesText.DocumentChangedInAnotherViewReopenThisParagraphBefore );
            return;
        }

        document.Model.ReplaceEditingText( element, text );
        edit.RefreshInlineStyles( element );
        Changing = document.Buffer;
        try
        {
            Session.UpdateDraft( document.Buffer, document.Model.Source );
            document.AcceptRevision();
            host.SelectParagraph( document.Buffer, blockIndex );
            rememberSelection();
        }
        finally
        {
            Changing = null;
        }
    }
}
