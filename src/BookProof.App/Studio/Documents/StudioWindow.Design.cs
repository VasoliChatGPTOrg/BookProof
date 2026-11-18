using AngleSharp.Dom;
using Avalonia.Interactivity;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Control LiveDesignDocuments( SourceBuffer[] buffers, bool split = false )
    {
        var ( side, firstPath ) = ( buffers[ 0 ].Side, buffers[ 0 ].Path );
        var pane = Views[ side ];
        var renderer = new DesignTextRenderer( this, side, State.DarkPaper, State.Mode == WorkMode.Compare ? _liveComparison : null );
        var flow = new DocumentFlowPanel
        {
            Flow = State.Flow,
            Presentation = State.PresentationFor( side ),
            Paper = renderer.Paper,
            Edge = renderer.Edge,
            Ink = renderer.Ink
        };
        flow.Bind( DocumentFlowPanel.ChangeAccentProperty, this.GetResourceObservable( "Studio.Accent" ) );

        var documents = buffers.Select( buffer => pane.OpenDesign( buffer, Session.BookFor( side ) ) ).ToArray();
        flow.DetachedFromVisualTree += ( _, _ ) =>
        {
            foreach ( var document in documents )
            {
                pane.ReleaseDesign( document );
            }
        };
        foreach ( var document in documents )
        {
            PopulateDesignDocument( flow, renderer, document, split );
        }

        var scroll = new ScrollViewer
        {
            Content = flow,
            HorizontalScrollBarVisibility = flow.Presentation.FitToPane ? Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled : Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        scroll.ScrollChanged += ( _, _ ) => QueueViewportReading( side, EditorView.Design );
        void ActivateDesign() => ActivateRenderedSubview( side,
            State.DesignReadingResources.GetValueOrDefault( side, firstPath ), EditorView.Design );
        scroll.AddHandler( PointerWheelChangedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        scroll.AddHandler( PointerPressedEvent, ( _, _ ) => ActivateDesign(), RoutingStrategies.Tunnel, true );
        foreach ( var buffer in buffers )
        {
            pane.DesignScrolls[ buffer.Path ] = scroll;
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
    }

    private void PopulateDesignDocument( DocumentFlowPanel flow, DesignTextRenderer renderer, RenderedDesignDocument document, bool split )
    {
        var buffer = document.Buffer;
        if ( buffer.Error is not null && !split )
        {
            flow.Children.Add( new TextBlock
            {
                Text = UiText.Format( UiText.LastValidDesignPreview, buffer.Path ),
                TextWrapping = TextWrapping.Wrap,
                Classes = { "studio-muted" }
            } );
        }
        if ( State.Scope == BookViewScope.EntireEpub )
        {
            flow.Children.Add( ResourceBoundary( buffer, design: true ) );
        }

        var positions = renderer.MapPositions( buffer, document.Model );
        var zoom = State.ViewFor( buffer.Side, buffer.Path ).Zoom;
        for ( var index = 0; index < document.Model.Blocks.Count; index ++ )
        {
            var element = document.Model.Blocks[ index ];
            var display = renderer.CreateBlock( document.Model, element, zoom );
            if ( display is null )
                continue;
            renderer.Fill( display, element, positions );
            display.Tag = new DocumentLocation( buffer.Side, buffer.Path, string.IsNullOrEmpty( element.Id ) ? null : element.Id )
            {
                SourceOffset = element.SourceReference?.Position.Index
            };

            var block = BindDesignParagraph( document, index, element, display, renderer, positions );
            document.Blocks.Add( index, block );
            flow.Children.Add( block );
        }
    }

    private Control BindDesignParagraph( RenderedDesignDocument document, int blockIndex, IElement element, SelectableTextBlock display,
        DesignTextRenderer renderer, IReadOnlyDictionary<IText, int>? positions )
    {
        var buffer = document.Buffer;
        var updatingDisplay = false;
        bool CanRememberSelection() => document.IsCurrent && !_rendering && !_restoringLocations;
        void Activate()
        {
            ActivateRenderedSubview( buffer.Side, buffer.Path, EditorView.Design );
            SelectParagraph( buffer, blockIndex );
        }
        void RememberSelection( int anchor, int caret ) => CaptureDesignSelection( buffer, blockIndex, element.Id, anchor, caret, element.TextContent.Length );

        display.GotFocus += ( _, _ ) =>
        {
            if ( document.IsOpen && !_rendering && !_restoringLocations )
            {
                Activate();
            }
        };
        display.PropertyChanged += ( _, args ) =>
        {
            if ( !updatingDisplay && CanRememberSelection() && ( args.Property == SelectableTextBlock.SelectionStartProperty || args.Property == SelectableTextBlock.SelectionEndProperty ) )
            {
                RememberSelection( display.SelectionStart, display.SelectionEnd );
            }
        };
        display.AddHandler( PointerPressedEvent, ( _, _ ) => Activate(), RoutingStrategies.Tunnel, true );
        AttachDraftHistory( display, buffer, EditorView.Design );
        if ( buffer.ReadOnly )
        {
            AttachOriginalReading( display, buffer );
        }
        if ( buffer.ReadOnly || buffer.Error is not null )
            return display;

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
        display.AddHandler( PointerPressedEvent,
            ( _, args ) =>
        {
            if ( args.ClickCount != 2 || !document.IsOpen )
                return;
            display.IsVisible = false;
            edit.IsVisible = true;
            edit.Focus();
            edit.CaretIndex = edit.Text?.Length ?? 0;
            args.Handled = true;
        },
            RoutingStrategies.Tunnel,
            true );

        void RememberEditorSelection()
        {
            if ( !CanRememberSelection() )
                return;
            var start = Math.Min( edit.SelectionStart, edit.SelectionEnd );
            var end = Math.Max( edit.SelectionStart, edit.SelectionEnd );
            var anchor = start == end ? edit.CaretIndex : edit.CaretIndex <= start ? end : start;
            RememberSelection( anchor, edit.CaretIndex );
        }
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
            Activate();
            RememberEditorSelection();
        };
        edit.TextChanged += ( _, _ ) => UpdateDesignDraft( document, element, edit, blockIndex, RememberEditorSelection );
        edit.LostFocus += ( _, _ ) =>
        {
            if ( !document.IsOpen )
                return;
            RememberEditorSelection();
            updatingDisplay = true;
            try
            {
                renderer.Fill( display, element, buffer.Modified ? null : positions );
                display.IsVisible = true;
                edit.IsVisible = false;
            }
            finally
            {
                updatingDisplay = false;
            }
        };
        ToolTip.SetTip( cell, UiText.DoubleClickToEditThisParagraph );
        return cell;
    }

    private void UpdateDesignDraft( RenderedDesignDocument document, IElement element, TextBox edit, int blockIndex, Action rememberSelection )
    {
        var text = edit.Text ?? "";
        if ( !document.IsOpen || _rendering || text == element.TextContent )
            return;
        if ( !document.IsCurrent )
        {
            edit.IsReadOnly = true;
            DocumentStatus.Text = UiText.DocumentChangedInAnotherViewReopenThisParagraphBefore;
            return;
        }

        document.Model.ReplaceBlockText( element, text );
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
