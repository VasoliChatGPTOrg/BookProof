using AngleSharp.Dom;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Builds the same reflowable pages for reading and editing. Only the editor supplies an editable paragraph wrapper.</summary>
public sealed class DocumentFlowRenderer( DocumentFlowPanel flow, DesignTextRenderer renderer, EventWork events )
{
    public delegate Control DecorateParagraph( int index, SelectableTextBlock display, IReadOnlyDictionary<IText, int>? positions );

    public static DocumentFlowPanel CreatePanel( WorkspaceState state, Book? book, DocumentPresentation presentation,
        DesignTextRenderer renderer, DesignAlignment? alignment = null )
    {
        var flow = new DocumentFlowPanel
        {
            Flow = state.Flow,
            ShowBlockBoundaries = state.ShowBlockBoundaries,
            PageBreaks = state.PageBreaks,
            Presentation = presentation,
            PagesProgressRightToLeft = TextDirection.PagesProgressRightToLeft( book ),
            ComparisonAlignment = alignment,
            Compared = state.Mode == WorkMode.Compare,
            Paper = renderer.Paper,
            Edge = renderer.Edge,
            Ink = renderer.Ink
        };
        flow.Bind( DocumentFlowPanel.ChangeAccentProperty, flow.GetResourceObservable( "Studio.Accent" ) );
        // A gap has the color that its text has on the other side.
        flow.Bind( DocumentFlowPanel.GapInkProperty, flow.GetResourceObservable( renderer.Side == BookSide.Original ? "Studio.Diff.InsertText" : "Studio.Diff.DeleteText" ) );
        return flow;
    }

    /// <summary>Update already mounted flows without rebuilding a paragraph or moving its selection.</summary>
    public static void ApplyBoundaries( IEnumerable<DocumentFlowPanel> flows, WorkspaceState state )
    {
        foreach ( var panel in flows )
        {
            panel.ShowBlockBoundaries = state.ShowBlockBoundaries;
        }
    }

    public ScrollViewer CreateScrollViewer()
    {
        // The pages lie as the book's own directions state, in every direction of the interface (#521).
        var scroll = new ScrollViewer
        {
            FlowDirection = FlowDirection.LeftToRight,
            Content = flow,
            HorizontalScrollBarVisibility = flow.Presentation.FitToPane ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Auto
        };
        // A reading scheme colors the canvas (#434); without one the theme's own, hit-testable background stays, so the wheel
        // over the margin beside the paper still reaches this pane.
        if ( renderer.Canvas is { } canvas )
        {
            scroll.Background = canvas;
        }
        return scroll;
    }

    public bool Append( RenderedDesignDocument document, double zoom, bool virtualize, DecorateParagraph? decorate = null,
        Action<IElement>? openCode = null, Action<IElement>? selectImage = null )
    {
        var buffer = document.Buffer;
        var positions = renderer.MapPositions( buffer, document.Model );
        var presented = new Dictionary<IElement, Control?>( ReferenceEqualityComparer.Instance );
        StylePass styles = new();
        for ( var index = 0; index < document.Model.Blocks.Count; index ++ )
        {
            var element = document.Model.Blocks[ index ];
            var formatting = DesignDocument.Formatting( element, styles );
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
            Control Build() => Paragraph( document, blockIndex, positions, zoom, formatting, location, decorate );
        }
        if ( document.Model.Body is not { } body )
            return false;
        var structure = new DesignStructureRenderer( document, renderer, presented, zoom, events, openCode, selectImage );
        var items = structure.Children( body ).ToList();
        if ( positions is not null && flow.ComparisonAlignment is { } alignment )
        {
            RegisterAlignmentAnchors( alignment, flow.FlowItemCount, document, items, positions );
        }
        flow.Children.AddRange( items );
        document.Opening ??= items.FirstOrDefault();
        AddPrintedPageMarks( flow, document, items );
        if ( positions is not null )
        {
            AddComparisonGaps( document, positions );
        }

        return true;
    }

    /// <summary>Places the gaps of the comparison that fall in this document at the blocks that show them.</summary>
    private void AddComparisonGaps( RenderedDesignDocument document, IReadOnlyDictionary<IText, int> positions )
    {
        if ( renderer.Gaps.IsEmpty )
            return;
        // The comparison reads notes after the text, so its order is not always the order of the document.
        SortedList<int, ( int Block, int TextOffset, int End )> texts = [];
        foreach ( var index in document.Blocks.Keys )
        {
            var offset = 0;
            foreach ( var node in DocumentBlocks.TextNodes( document.Model.Blocks[ index ] ) )
            {
                if ( node.Data.Length > 0 && positions.TryGetValue( node, out var start ) )
                {
                    texts[ start ] = ( index, offset, start + node.Data.Length );
                }

                offset += node.Data.Length;
            }
        }

        int[] starts = [ .. texts.Keys ];
        foreach ( var gap in renderer.Gaps )
        {
            var beside = gap.Follows ? gap.Position - 1 : gap.Position;
            var found = Array.BinarySearch( starts, beside );
            var index = found < 0 ? ~ found - 1 : found;
            if ( index < 0 || texts.GetValueAtIndex( index ) is var place && place.End <= beside )
                continue;
            flow.ComparisonGaps.Add( new( document.Blocks[ place.Block ], place.TextOffset + gap.Position - starts[ index ], document.Model.Blocks[ place.Block ].TextContent.Length, gap ) );
        }
    }

    private static void RegisterAlignmentAnchors( DesignAlignment alignment, int startIndex, RenderedDesignDocument document, IReadOnlyList<Control> items,
        IReadOnlyDictionary<IText, int> positions )
    {
        for ( var index = 0; index < items.Count; index ++ )
        {
            if ( items[ index ].Tag is not DocumentLocation { BlockIndex: { } block } )
                continue;
            var element = document.Model.Blocks[ block ];
            var text = DocumentBlocks.TextNodes( element ).Where( node => node.Data.Length > 0 ).ToArray();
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

    private Control Paragraph( RenderedDesignDocument document, int index,
        IReadOnlyDictionary<IText, int>? positions, double zoom, IReadOnlyDictionary<string, string> formatting, DocumentLocation location, DecorateParagraph? decorate )
    {
        var element = document.Model.Blocks[ index ];
        var display = renderer.CreateBlock( formatting, element.LocalName, zoom );
        renderer.ApplyDirection( display, TextDirection.IsRightToLeft( element ), formatting );
        renderer.Fill( display, element, positions );
        display.Tag = location;
        return decorate?.Invoke( index, display, positions ) ?? display;
    }
}
