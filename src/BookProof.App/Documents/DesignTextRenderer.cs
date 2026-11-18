using AngleSharp.Dom;
using Avalonia.Controls.Documents;

namespace BookProof.App.Documents;

internal sealed class DesignTextRenderer( Control theme, BookSide side, bool darkPaper, Comparison? comparison )
{
    private readonly TextProjection? _projection = side == BookSide.Original ? comparison?.Before : comparison?.After;
    private readonly ( int Start, int End )[] _changes = comparison?.Changes.Select( change => side == BookSide.Original
        ? ( change.BeforeStart, change.BeforeStart + change.BeforeLength )
        : ( change.AfterStart, change.AfterStart + change.AfterLength ) ).ToArray() ?? [];

    internal IBrush Ink => PaperBrush( "Ink" );

    internal IBrush Edge => PaperBrush( "Edge" );

    internal IBrush Paper => PaperBrush( "Paper" );

    private IBrush PaperBrush( string role ) => ( IBrush ) theme.FindResource( $"Studio.Document.{( darkPaper ? "Dark" : "Light" )}{role}" )!;

    internal SelectableTextBlock? CreateBlock( DesignDocument model, IElement element, double zoom )
    {
        var css = model.Formatting( element );
        string? Value( string property ) => css.GetValueOrDefault( property );
        if ( CssProperties.HidesContent( Value( CssProperties.Display ), Value( CssProperties.Visibility ) ) )
            return null;

        var fontSize = StylePresentation.Length( Value( CssProperties.FontSize ), StylePresentation.DefaultFontSize );
        return new SelectableTextBlock
        {
            FontFamily = StylePresentation.Font( Value( CssProperties.FontFamily ) ),
            FontSize = Math.Max( 1, fontSize * zoom ),
            LineHeight = StylePresentation.LineHeight( Value( CssProperties.LineHeight ), fontSize ) * zoom,
            TextWrapping = TextWrapping.Wrap,
            Foreground = darkPaper ? Ink : StylePresentation.Brush( Value( CssProperties.Color ) ) ?? Ink,
            Background = darkPaper ? Brushes.Transparent : StylePresentation.Brush( Value( CssProperties.BackgroundColor ) ),
            TextAlignment = StylePresentation.Alignment( Value( CssProperties.TextAlign ) ),
            TextDecorations = StylePresentation.Decorations( Value( CssProperties.TextDecoration ) ),
            FontWeight = StylePresentation.Weight( Value( CssProperties.FontWeight ) ),
            FontStyle = StylePresentation.Slant( Value( CssProperties.FontStyle ) )
        };
    }

    internal IReadOnlyDictionary<IText, int>? MapPositions( SourceBuffer buffer, DesignDocument model )
    {
        if ( buffer.Modified || _projection is null || _changes.Length == 0 )
            return null;
        var original = _projection.Book.AllDocuments.FirstOrDefault( document => document.Path == buffer.Path )?.Dom.Body;
        var copy = model.Blocks.FirstOrDefault()?.Owner?.Body;
        if ( original is null || copy is null )
            return null;

        var segments = _projection.Segments.Where( segment => segment.Document.Path == buffer.Path ).ToDictionary( segment => segment.Node, segment => segment.Start );
        var positions = new Dictionary<IText, int>();
        void Map( INode left, INode right )
        {
            if ( left is IText originalText && right is IText previewText && originalText.Data == previewText.Data && segments.TryGetValue( originalText, out var position ) )
            {
                positions.Add( previewText, position );
            }

            if ( left.ChildNodes.Length != right.ChildNodes.Length )
                return;
            for ( var index = 0; index < left.ChildNodes.Length; index ++ )
            {
                Map( left.ChildNodes[ index ], right.ChildNodes[ index ] );
            }
        }
        Map( original, copy );
        return positions;
    }

    internal void Fill( SelectableTextBlock display, IElement element, IReadOnlyDictionary<IText, int>? positions )
    {
        var target = display.Inlines!;
        target.Clear();
        Append( element, false, false );

        void Append( INode node, bool bold, bool italic )
        {
            if ( node is IText text )
            {
                AddText( target, text, bold, italic, positions );
                return;
            }
            if ( node is IElement el )
            {
                if ( HtmlGrammar.DesignExcludedContainers.Contains( el.LocalName ) )
                    return;
                bold |= HtmlGrammar.BoldElements.Contains( el.LocalName );
                italic |= HtmlGrammar.ItalicElements.Contains( el.LocalName );
                if ( el.LocalName == HtmlTags.LineBreak )
                {
                    target.Add( new LineBreak() );
                }
            }
            foreach ( var child in node.ChildNodes )
            {
                Append( child, bold, italic );
            }
        }
    }

    private void AddText( InlineCollection target, IText node, bool bold, bool italic, IReadOnlyDictionary<IText, int>? positions )
    {
        var text = node.Data;
        if ( text.Length == 0 )
            return;
        void Add( string content, bool changed = false )
        {
            var run = new Run( content );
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
                var original = side == BookSide.Original;
                var role = original ? "Delete" : "Insert";
                run.Bind( Run.BackgroundProperty, theme.GetResourceObservable( $"Studio.Diff.{role}Background" ) );
                run.Bind( Run.ForegroundProperty, theme.GetResourceObservable( $"Studio.Diff.{role}Text" ) );
                run.TextDecorations = original ? TextDecorations.Strikethrough : TextDecorations.Underline;
            }
            target.Add( run );
        }

        if ( positions?.TryGetValue( node, out var start ) != true )
        {
            Add( text );
            return;
        }

        var end = start + text.Length;
        var changes = _changes.Where( change => change.End > start && change.Start < end ).ToArray();
        if ( changes.Length == 0 )
        {
            Add( text );
            return;
        }

        var cuts = new SortedSet<int> { start, end };
        foreach ( var change in changes )
        {
            cuts.Add( Math.Max( change.Start, start ) );
            cuts.Add( Math.Min( change.End, end ) );
        }
        var previous = start;
        foreach ( var cut in cuts.Skip( 1 ) )
        {
            Add( text[ ( previous - start ) .. ( cut - start ) ], changes.Any( change => change.Start < cut && change.End > previous ) );
            previous = cut;
        }
    }
}
