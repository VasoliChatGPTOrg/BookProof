using AngleSharp.Dom;
using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The renderer of a side's Design blocks in the window's paper, reading scheme and fonts.</summary>
    private DesignTextRenderer NewDesignRenderer( BookSide side, DocumentPresentation presentation, UniformComparison? uniform ) => new( this,
        side,
        State.DarkPaper,
        State.Mode == WorkMode.Compare && ( State.ShowOcrDifferences || uniform is not null ) ? LiveComparison : null,
        presentation,
        State,
        BookFontFaces.For( Session.BookFor( side ) ),
        _runtime.Reading.Current,
        uniform );

    private Control LiveDesignDocuments( SourceBuffer[] buffers, bool split = false )
    {
        var ( side, firstPath ) = ( buffers[ 0 ].Side, buffers[ 0 ].Path );
        var pane = Views[ side ];
        var reading = _runtime.Reading.Current;
        var uniform = ActiveUniformComparison;
        var presentation = uniform is null ? reading.ApplyTo( State.PresentationFor( side ) ) : UniformPaper( uniform );
        var renderer = NewDesignRenderer( side, presentation, uniform );
        var flow = new DocumentFlowPanel
        {
            Flow = State.Flow,
            ShowBlockBoundaries = State.ShowBlockBoundaries,
            PageBreaks = State.PageBreaks,
            Presentation = presentation,
            PagesProgressRightToLeft = TextDirection.PagesProgressRightToLeft( Session.BookFor( side ) ),
            ComparisonAlignment = uniform is null ? null : new( QueueUniformComparisonWidth ),
            Paper = renderer.Paper,
            Edge = renderer.Edge,
            Ink = renderer.Ink
        };
        flow.Bind( DocumentFlowPanel.ChangeAccentProperty, this.GetResourceObservable( "Studio.Accent" ) );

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
        var virtualize = documents.Sum( document => document.Model.Blocks.Count ) >= Options.Design.VirtualizationThreshold;
        foreach ( var document in documents )
        {
            PopulateDesignDocument( flow, renderer, document, split, virtualize );
        }

        var scroll = new ScrollViewer
        {
            Content = flow,
            HorizontalScrollBarVisibility = flow.Presentation.FitToPane ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        // A reading scheme colors the canvas (#434); without one the theme's own, hit-testable background stays, so the wheel
        // over the margin beside the paper still reaches this pane.
        if ( renderer.Canvas is { } canvas )
        {
            scroll.Background = canvas;
        }

        if ( uniform is not null )
        {
            scroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Visible;
            scroll.AttachedToVisualTree += ( _, _ ) => QueueUniformComparisonWidth();
            scroll.DetachedFromVisualTree += ( _, _ ) => QueueUniformComparisonWidth();
        }
        scroll.ScrollChanged += ( _, args ) =>
        {
            if ( uniform is not null && args.ViewportDelta.X != 0 )
            {
                QueueUniformComparisonWidth();
                return;
            }
            QueueViewportReading( side, EditorView.Design );
        };
        scroll.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        AttachTouchZoom( scroll );
        pane.DesignScroll = scroll;
        AttachDesignRange( scroll, side );
        if ( flow.DeferredBlocks.Count > 0 )
        {
            var viewport = new DesignViewport( flow, scroll, Options.Design.OverscanViewports );
            Views.Own( viewport );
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

        void InvalidateAlignment( object? sender, EventArgs args ) => QueueUniformComparisonWidth();

        void ActivateDesign() => ActivateRenderedSubview( side,
            State.DesignReadingResources.GetValueOrDefault( side, firstPath ), EditorView.Design );
    }

    private void PopulateDesignDocument( DocumentFlowPanel flow, DesignTextRenderer renderer, RenderedDesignDocument document, bool split, bool virtualize )
    {
        var buffer = document.Buffer;
        if ( buffer.Error is not null && !split )
        {
            flow.Children.Add( new TextBlock
            {
                Text = UiText.Format( UiText.LastValidDesignPreview, buffer.Path ),
                TextWrapping = TextWrapping.Wrap,
                Classes = { StudioClasses.Muted }
            } );
        }
        if ( Session.BookFor( buffer.Side ) is { } book && State.ScopeFor( buffer.Side, book ) == BookViewScope.EntireEpub )
        {
            flow.Children.Add( ResourceBoundary( buffer, design: true ) );
        }

        var positions = renderer.MapPositions( buffer, document.Model );
        var zoom = ActiveUniformComparison?.Zoom ?? State.ViewFor( buffer.Side, buffer.Path ).Zoom;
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
        var structure = new DesignStructureRenderer( document, renderer, presented, zoom, Events,
            element => Events.Start( () => OpenDesignSourceAsync( document, element ) ),
            element => SelectDesignImage( document, element ) );
        var items = structure.Children( body ).ToList();
        if ( positions is not null && flow.ComparisonAlignment is { } alignment )
        {
            RegisterAlignmentAnchors( alignment, flow.FlowItemCount, document, items, positions );
        }
        flow.Children.AddRange( items );
        AddPrintedPageMarks( flow, document, items );
        AddAnnotationNotes( flow, document );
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
        ApplyAnnotationMarks( document, index, display );
        AttachInk( document, index, display, zoom );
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
        if ( !document.IsOpen || _closed )
            return;
        var buffer = document.Buffer;
        var session = Session;
        var offset = document.IsCurrent ? document.Model.CurrentSourceOffset( element ) : null;
        var location = new DocumentLocation( buffer.Side, buffer.Path, element.Id )
        {
            SourceOffset = offset
        };
        ActivateBookSource( buffer.Side, buffer.Path );
        await SetActiveEditorAsync( EditorView.Code );
        if ( _closed || !ReferenceEquals( session, Session ) )
            return;
        NavigateToBookLocation( location, buffer );
    }

    private void SelectDesignImage( RenderedDesignDocument document, IElement element )
    {
        if ( !document.IsCurrent || _closed || document.Model.CurrentSourceOffset( element ) is not { } offset )
            return;
        var buffer = document.Buffer;
        ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
        var location = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id )
        {
            SourceOffset = offset
        };
        var view = State.ViewFor( buffer.Side, buffer.Path );
        view.Position = location;
        view.Selection = new( location, location );
        view.SelectionStart = view.SelectionEnd = offset;
        UpdateDocumentStatus();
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

    private bool CanRememberDesignSelection( RenderedDesignDocument document, int block, Control control ) =>
        document.IsCurrent && document.OwnsControl( block, control ) && !_rendering.Suppressed && !_restoringLocations.Suppressed;

    private void ActivateDesignParagraph( SourceBuffer buffer, int blockIndex )
    {
        ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
        SelectParagraph( buffer, blockIndex );
    }

    /// <summary>Focus and pointer input activate the paragraph; selection changes are remembered unless the display is being refilled.</summary>
    private void BindDesignDisplay( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display, StrongBox<bool> refreshingDisplay )
    {
        var buffer = document.Buffer;
        display.GotFocus += ( _, _ ) =>
        {
            if ( document.IsOpen && document.OwnsControl( blockIndex, display ) && !_rendering.Suppressed && !_restoringLocations.Suppressed )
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
            CaptureDesignSelection( buffer, blockIndex, element.Id, anchor, caret, element.TextContent.Length );
        };
        display.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateDesignParagraph( buffer, blockIndex ), RoutingStrategies.Tunnel, true );
        AttachDraftHistory( display, buffer, EditorView.Design );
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
        AttachDraftHistory( edit, buffer, EditorView.Design );
        if ( element.LocalName != HtmlTags.Preformatted )
        {
            AttachDesignAutocorrect( edit, buffer, () => EffectiveLanguage( element ) );
        }
        AttachDesignDraftMenu( edit, buffer );
        var cell = new EditableDesignParagraph( display,
            edit,
            () => ActiveInkMode is null && buffer.Error is null && document.IsCurrent && document.OwnsControl( blockIndex, edit ) && !edit.IsReadOnly,
            ( text, source ) => document.Model.EditingOffset( element, text, source ) );
        AttachDesignParagraphKeys( edit, document, element );

        edit.PropertyChanged += ( _, args ) =>
        {
            if ( args.Property == TextBox.CaretIndexProperty || args.Property == TextBox.SelectionStartProperty || args.Property == TextBox.SelectionEndProperty )
            {
                RememberEditorSelection();
            }
        };
        edit.GotFocus += ( _, _ ) =>
        {
            _activeText = edit;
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
            CaptureDesignSelection( buffer, blockIndex, element.Id, first.TextOffset, last.TextOffset, element.TextContent.Length, first.SourceOffset, last.SourceOffset );
        }
    }

    private void UpdateDesignDraft( RenderedDesignDocument document, IElement element, DesignParagraphTextBox edit, int blockIndex, Action rememberSelection )
    {
        var text = edit.Text ?? "";
        if ( !document.IsOpen || !document.OwnsControl( blockIndex, edit ) || _rendering.Suppressed || text == DesignDocument.EditingText( element ) )
            return;
        if ( !document.IsCurrent )
        {
            edit.IsReadOnly = true;
            DocumentStatus.Text = UiText.DocumentChangedInAnotherViewReopenThisParagraphBefore;
            return;
        }

        document.Model.ReplaceEditingText( element, text );
        edit.RefreshInlineStyles( element );
        _designChanging = document.Buffer;
        try
        {
            Session.UpdateDraft( document.Buffer, document.Model.Source );
            document.AcceptRevision();
            SelectParagraph( document.Buffer, blockIndex );
            rememberSelection();
        }
        finally
        {
            _designChanging = null;
        }
    }
}
