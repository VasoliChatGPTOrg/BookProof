using System.Runtime.CompilerServices;
using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Vipl.BookProof.DocumentModel.Localization;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Builds the Design viewport and owns its deferred blocks, editing controls and selection lifetime.</summary>
public sealed class DesignSurface( IDesignSurfaceHost host )
{
    /// <summary>The theme brush the hosts' source marks are drawn with in Design, the same as in Code.</summary>
    private const string SourceMarkInk = "Studio.Accent";

    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;

    /// <summary>The buffer whose own synchronous notification should not rebuild the paragraph being typed into.</summary>
    public SourceBuffer? Changing { get; private set; }

    /// <summary>
    /// The pages of a document for reading and copying in the second view of its split (#623), with the paper, fonts and zoom of the pane. They take no part in the selection, the
    /// synchronization and the comparison of the pane. The caller owns the document and the viewport of its deferred paragraphs.
    /// </summary>
    public ( ScrollViewer Design, IDisposable? Viewport ) RenderForReading( RenderedDesignDocument document )
    {
        var buffer = document.Buffer;
        var presentation = host.Reading.ApplyTo( State.PresentationFor( buffer.Side ) );
        var renderer = NewDesignRenderer( buffer.Side, presentation, null );
        var flow = DocumentFlowRenderer.CreatePanel( State, Session.BookFor( buffer.Side ), presentation, renderer );
        DocumentFlowRenderer pages = new( flow, renderer, host.Events );
        pages.Append( document, State.ViewFor( buffer.Side, buffer.Path ).Zoom, document.Model.Blocks.Count >= host.Options.VirtualizationThreshold );
        var scroll = pages.CreateScrollViewer();
        return ( scroll, flow.DeferredBlocks.Count > 0 ? new DesignViewport( flow, scroll, host.Options.OverscanViewports ) : null );
    }

    /// <summary>The renderer of a side's Design blocks in the window's paper, reading scheme and fonts.</summary>
    private DesignTextRenderer NewDesignRenderer( BookSide side, DocumentPresentation presentation, UniformComparison? uniform ) => new( host.Theme,
        side,
        State.DarkPaper,
        ShownComparison( uniform ),
        presentation,
        State,
        BookFontFaces.For( Session.BookFor( side ) ),
        host.Reading,
        uniform );

    private Comparison? ShownComparison( UniformComparison? uniform ) =>
        State.Mode == WorkMode.Compare && ( State.ShowOcrDifferences || uniform is not null ) ? host.LiveComparison : null;

    /// <summary>
    /// Shows the workspace's newest comparison in both texts while the reader works in them (#739): the marks, the gaps and the rows of uniform
    /// typography follow, and the controls, the caret and the place of the text in the window stay.
    /// </summary>
    public void ShowComparison()
    {
        var uniform = host.ActiveUniformComparison;
        var comparison = ShownComparison( uniform );
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            host.Views[ side ].Compare( comparison );
        }
        if ( uniform is not null )
        {
            host.QueueUniformComparisonWidth();
        }
    }

    public Control Render( SourceBuffer[] buffers, bool split = false )
    {
        var ( side, firstPath ) = ( buffers[ 0 ].Side, buffers[ 0 ].Path );
        var pane = host.Views[ side ];
        var reading = host.Reading;
        var uniform = host.ActiveUniformComparison;
        var presentation = uniform is null ? reading.ApplyTo( State.PresentationFor( side ) ) : UniformComparisonLayout.Paper( uniform );
        var renderer = NewDesignRenderer( side, presentation, uniform );
        var flow = DocumentFlowRenderer.CreatePanel( State, Session.BookFor( side ), presentation, renderer,
            uniform is null ? null : new( host.QueueUniformComparisonWidth ) );
        DocumentFlowRenderer pages = new( flow, renderer, host.Events );
        pane.AddDesignPages( pages );
        host.InkInput.Attach( flow.InkLayer );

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
        var virtualize = documents.Sum( document => document.Model.Blocks.Count ) >= host.Options.VirtualizationThreshold;
        foreach ( var document in documents )
        {
            PopulateDesignDocument( flow, pages, renderer, document, split, virtualize );
        }

        var scroll = pages.CreateScrollViewer();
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
            var viewport = new DesignViewport( flow, scroll, host.Options.OverscanViewports );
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

        void ActivateDesign()
        {
            // The last reading may have been in a chapter that this view does not show.
            var read = State.DesignReadingResources.GetValueOrDefault( side );
            host.ActivateRenderedSubview( side, documents.Any( document => document.Buffer.Path == read ) ? read! : firstPath, EditorView.Design );
        }
    }

    private void PopulateDesignDocument( DocumentFlowPanel flow, DocumentFlowRenderer pages, DesignTextRenderer renderer, RenderedDesignDocument document, bool split, bool virtualize )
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
            document.Opening = host.ResourceBoundary( buffer );
            flow.Children.Add( document.Opening );
        }

        var zoom = host.ActiveUniformComparison?.Zoom ?? State.ViewFor( buffer.Side, buffer.Path ).Zoom;
        host.InkInput.Show( flow.InkLayer, document, renderer.TextScale( zoom ) );
        if ( !pages.Append( document, zoom, virtualize, Decorate,
            element => host.Events.Start( () => OpenDesignSourceAsync( document, element ) ),
            element => SelectDesignImage( document, element ) ) )
        {
            return;
        }

        flow.AddNotes( document, document.AnnotationSpans( Session ), State.AnnotationDisplay, AnnotationBrush );
        flow.ShowSourceMarks( document, () => host.SourceMarks( buffer ), host.Theme.FindResource( host.Theme.ActualThemeVariant, SourceMarkInk ) as IBrush );
        return;

        IBrush AnnotationBrush( string color ) => DesignTextBlock.AnnotationBrush( host.Theme, color );

        Control Decorate( int index, SelectableTextBlock display )
        {
            if ( display is DesignTextBlock block )
            {
                block.ShowAnnotations( index, document.AnnotationSpans( Session ), AnnotationBrush );
            }
            flow.InkLayer.InvalidateVisual();
            var paragraph = BindDesignParagraph( document, index, document.Model.Blocks[ index ], display, renderer );
            RestoreDesignSelection( buffer, index, display );
            return paragraph;
        }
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
        // An image takes no keyboard, so the press alone says that the reader goes on here (#623).
        host.Linked.WorkInPane();
        host.UpdateDocumentStatus();
    }

    private Control BindDesignParagraph( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display,
        DesignTextRenderer renderer )
    {
        var buffer = document.Buffer;
        var refreshingDisplay = new StrongBox<bool>();
        BindDesignDisplay( document, blockIndex, element, display, refreshingDisplay );
        if ( buffer is { ReadOnly: false, Error: null } && !DesignTextRenderer.HasUnrenderedText( element ) && document.Model.CanEditBlock( element ) )
            return DesignParagraphEditor( document, blockIndex, element, display, renderer, refreshingDisplay );
        var help = buffer switch
        {
            { ReadOnly: true } => ControlsText.Format( DocumentSurfacesText.ReadOnlyOriginalSelectTextToCopy, buffer.Path, host.CopyShortcut ),
            { Error: not null } => ControlsText.Format( DocumentSurfacesText.LastValidDesignPreview, buffer.Path ),
            _ => DocumentModelErrors.DesignMarkupRequiresCodeEditing
        };
        ToolTip.SetTip( display, help );
        AutomationProperties.SetHelpText( display, help );
        return display;
    }

    private static void AttachOriginalReading( SelectableTextBlock display )
    {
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
        document.IsCurrent && document.OwnsControl( block, control ) && host is { Rendering: false, Restoring.Suppressed: false };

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
            if ( document.IsOpen && document.OwnsControl( blockIndex, display ) && host is { Rendering: false, Restoring.Suppressed: false } )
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
        // The press of a finger may begin a scroll, which changes no selection; its tap gives the paragraph the focus.
        display.AddHandler( InputElement.PointerPressedEvent, ( _, args ) =>
        {
            if ( args.Pointer.Type == PointerType.Mouse )
            {
                ActivateDesignParagraph( buffer, blockIndex );
            }
        }, RoutingStrategies.Tunnel, true );
        // Attached before the paragraph's own click, which then only gets what is left to it.
        DesignTextClick.Attach( display,
            () => host.WordClick is not null && host.InkInput.ActiveInkMode is null && buffer.Error is null && document.IsCurrent,
            point => AnswerWordClick( document, blockIndex, element, display, point ) );
        host.AttachDraftHistory( display, buffer, EditorView.Design );
        if ( buffer.ReadOnly )
        {
            AttachOriginalReading( display );
        }
    }

    /// <summary>
    /// Places the caret where the reader clicked and answers a click on a word (#440). A link keeps its ordinary click. A click beside the words
    /// has no answer and does not open the paragraph either, so a near miss while reading never starts an edit.
    /// </summary>
    private bool AnswerWordClick( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display, Point point )
    {
        var buffer = document.Buffer;
        var offset = DesignTextSelection.TextOffsetAt( display, point );
        var place = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id, offset )
        {
            BlockIndex = blockIndex
        };
        if ( document.Model.SourceOffsetAtLocation( place ) is { } source && document.Model.ElementAtSourceOffset( source )?.Closest( HtmlTags.Anchor )?.HasAttribute( MarkupAttributes.Href ) == true )
            return false;
        host.Linked.CaptureDesignSelection( buffer, blockIndex, element.Id, offset, offset, element.TextContent.Length );
        if ( DesignTextSelection.IsOnText( display, point ) )
        {
            host.WordClick?.Answer();
        }
        return true;
    }

    /// <summary>An editable paragraph opens the native text editor on a click and refills the rendered display when it closes.</summary>
    private EditableDesignParagraph DesignParagraphEditor( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display,
        DesignTextRenderer renderer, StrongBox<bool> refreshingDisplay )
    {
        var buffer = document.Buffer;
        var edit = new DesignParagraphTextBox( element, display, renderer.UsesUniformTypography );
        AutomationProperties.SetName( edit, DocumentSurfacesText.DesignParagraphText );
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
        host.DesignRanges.AttachParagraph( edit, document, element );
        ToolTip.AddToolTipOpeningHandler( cell, ( _, _ ) => DescribeClick() );
        display.GotFocus += ( _, _ ) => DescribeClick();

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
                renderer.Fill( display, element, document.MarkedPlaces );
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

        // A click on a word can have another meaning while the book is read, which the reader turns on and off.
        void DescribeClick()
        {
            var help = host.WordClick?.Help ?? DocumentSurfacesText.EditDesignParagraphHelp;
            ToolTip.SetTip( cell, help );
            AutomationProperties.SetHelpText( display, help );
        }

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
