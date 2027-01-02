using AngleSharp.Dom;
using Avalonia.Automation;
using Avalonia.Controls.Documents;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed class DesignTextRenderer( Control theme,
    BookSide side,
    bool darkPaper,
    Comparison? comparison,
    DocumentPresentation presentation,
    WorkspaceState? workspace = null,
    IReadOnlyDictionary<string, FontFamily>? bookFaces = null,
    ReadingPreferences? reading = null,
    UniformComparison? uniform = null )
{
    private const double UniformLeading = 1.5;

    public bool UsesUniformTypography => uniform is not null;

    /// <summary>How much larger than in the book's own size the reader sees the text at a zoom. The ink on the text follows it.</summary>
    public double TextScale( double zoom ) => uniform is null ? zoom * ( reading?.Scale ?? 1 ) : zoom;

    /// <summary>What the comparison says about the text of this side.</summary>
    public ComparedText Compared { get; private set; } = new( comparison, side, workspace?.ShowOcrDifferences != false );

    /// <summary>Marks the paragraphs that are filled from now on by another comparison of the same books.</summary>
    public void Compare( Comparison? comparison ) => Compared = new( comparison, side, workspace?.ShowOcrDifferences != false );

    public BookSide Side => side;

    public IBrush Ink => PaperBrush( "Ink" );

    public IBrush Edge => PaperBrush( "Edge" );

    public IBrush Paper => PaperBrush( "Paper" );

    /// <summary>The canvas around the paper when the reader chose a reading scheme; otherwise the workspace's own background stays.</summary>
    public IBrush? Canvas => reading?.Scheme is ReadingScheme.Light or ReadingScheme.Sepia or ReadingScheme.Dark ? PaperBrush( "Canvas" ) : null;

    private bool ReaderColors => reading?.Scheme is ReadingScheme.Light or ReadingScheme.Sepia or ReadingScheme.Dark || darkPaper;

    private IBrush PaperBrush( string role )
    {
        var scheme = reading?.Scheme switch
        {
            ReadingScheme.Light => "Light",
            ReadingScheme.Sepia => "Sepia",
            ReadingScheme.Dark => "Dark",
            _ => darkPaper ? "Dark" : "Light"
        };
        return ( IBrush ) theme.FindResource( $"Studio.Document.{scheme}{role}" )!;
    }

    public SelectableTextBlock CreateBlock( IReadOnlyDictionary<string, string> css, string tag, double zoom )
    {
        zoom *= reading?.Scale ?? 1;
        var proofing = presentation.Typography == DocumentTypography.Proofing;
        var fontSize = StylePresentation.Length( Value( CssProperties.FontSize ), StylePresentation.DefaultFontSize );
        var block = new DesignTextBlock
        {
            Guides = new( workspace?.ShowWhitespace == true, workspace?.ShowFormattingMarks == true, Ink ),
            FontFamily = presentation.Font switch
            {
                ReadingFont.Serif => Serif,
                ReadingFont.SansSerif => FontFamily.Default,
                ReadingFont.Monospace => Mono,
                _ => StylePresentation.Font( Value( CssProperties.FontFamily ), bookFaces )
            },
            FontSize = Math.Max( 1, fontSize * zoom ),
            LineHeight = ( reading?.Leading is { } leading ? leading * fontSize : StylePresentation.LineHeight( Value( CssProperties.LineHeight ), fontSize ) ) * zoom,
            TextWrapping = TextWrapping.Wrap,
            Foreground = ReaderColors ? Ink : StylePresentation.Brush( Value( CssProperties.Color ) ) ?? Ink,
            Background = ReaderColors ? Brushes.Transparent : StylePresentation.Brush( Value( CssProperties.BackgroundColor ) ),
            TextAlignment = reading?.Alignment ?? StylePresentation.Alignment( Value( CssProperties.TextAlign ) ),
            TextDecorations = StylePresentation.Decorations( Value( CssProperties.TextDecoration ) ),
            FontWeight = proofing && HtmlGrammar.Headings.Contains( tag ) ? FontWeight.Bold : StylePresentation.Weight( Value( CssProperties.FontWeight ) ),
            FontStyle = StylePresentation.Slant( Value( CssProperties.FontStyle ) )
        };
        if ( Value( CssProperties.FontVariantCaps ) == SmallCapsValue )
        {
            block.FontFeatures = SmallCapsFeatures;
        }

        // A screen reader goes from heading to heading of the book (#709). A block that is no heading gets level 0, which means none.
        AutomationProperties.SetHeadingLevel( block, HtmlGrammar.Headings.IndexOf( tag ) + 1 );
        ApplyUniformTypography( block );
        return block;
        string? Value( string property ) => proofing ? null : css.GetValueOrDefault( property );
    }

    /// <summary>
    /// Lays a block out in its base direction (#618); a right-to-left block without a stated alignment starts at its right edge,
    /// as its text does. A reading alignment or the book's own <c>text-align</c> stays as stated.
    /// </summary>
    public void ApplyDirection( TextBlock block, bool rightToLeft, IReadOnlyDictionary<string, string> css )
    {
        block.FlowDirection = rightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        if ( rightToLeft && reading?.Alignment is null && ( presentation.Typography == DocumentTypography.Proofing || !css.ContainsKey( CssProperties.TextAlign ) ) )
        {
            block.TextAlignment = TextAlignment.Start;
        }
    }

    public void ApplyUniformTypography( TextBlock block )
    {
        if ( uniform is null )
            return;
        block.FontFamily = uniform.Font switch
        {
            ReadingFont.SansSerif => FontFamily.Default,
            ReadingFont.Monospace => Mono,
            _ => Serif
        };
        block.FontSize = uniform.FontPixels();
        block.LineHeight = block.FontSize * UniformLeading;
        block.FontWeight = FontWeight.Normal;
        block.FontStyle = FontStyle.Normal;
        block.TextAlignment = TextAlignment.Left;
    }

    /// <summary>Where the texts of a document stand in the compared text, when something of it is shown.</summary>
    public IReadOnlyDictionary<IText, TextSegment>? PlacesIn( RenderedDesignDocument document ) =>
        Compared.HasDifferences || UsesUniformTypography ? Compared.PlacesIn( document.Buffer.Path, document.Model ) : null;

    public void Fill( SelectableTextBlock display, IElement element, IReadOnlyDictionary<IText, TextSegment>? places )
    {
        var target = display.Inlines!;
        target.Clear();
        var fonts = uniform is null ? new InlineFonts( presentation, bookFaces, ReaderColors, display, element ) : null;
        var markDirect = workspace?.ShowDirectFormatting == true;
        var directRanges = 0;
        Append( element );
        // Direct formatting marks are a view decoration: they describe the paragraph to assistive technology and never reach the book.
        AutomationProperties.SetItemStatus( display, directRanges > 0 ? ControlsText.Format( DocumentSurfacesText.DirectFormattingRanges, directRanges ) : null );
        return;

        void Append( INode node )
        {
            switch ( node )
            {
                case IText text:
                    var direct = markDirect && text.Data.Length > 0 && DirectFormattingMarks.IsDirect( text, element );
                    directRanges += direct ? 1 : 0;
                    AddText( target,
                        text,
                        InlineTypography( text, element, UsesUniformTypography ),
                        fonts?.Of( text ) ?? default,
                        places,
                        direct ? StylePresentation.MergeDecorations( display.TextDecorations, DirectFormattingMark() ) : display.TextDecorations );
                    return;
                case IElement el when SkipsInlineContent( el ):
                    return;
                case IElement { LocalName: HtmlTags.LineBreak }:
                    target.Add( new LineBreak() );
                    break;
            }
            foreach ( var child in node.ChildNodes )
            {
                Append( child );
            }
        }
    }

    /// <summary>
    /// Fills a display again when its paragraph has other words or other differences than it shows. A selection keeps its place. A paragraph that is
    /// shown as it is now stays untouched, so another comparison costs no layout where it changes nothing (#739).
    /// </summary>
    public void Refresh( SelectableTextBlock display, IElement element, IReadOnlyDictionary<IText, TextSegment>? places )
    {
        var parts = element.Descendants<IText>()
            .Where( text => !text.Ancestors<IElement>().TakeWhile( ancestor => ancestor != element ).Any( SkipsInlineContent ) )
            .SelectMany( text => Compared.PartsOf( text, places ) );
        if ( display.Inlines!.OfType<PartRun>().Select( run => ( run.Text!, run.Changed ) ).SequenceEqual( parts ) )
            return;
        var ( start, end ) = ( display.SelectionStart, display.SelectionEnd );
        Fill( display, element, places );
        ( display.SelectionStart, display.SelectionEnd ) = ( start, end );
    }

    /// <summary>A part of a text that differs from the other side, or one that does not.</summary>
    private sealed class PartRun( string text, bool changed ) : Run( text )
    {
        public bool Changed => changed;
    }

    /// <summary>A dotted accent underline under text that carries direct formatting instead of only named styles.</summary>
    private TextDecorationCollection DirectFormattingMark() =>
    [
        new TextDecoration
        {
            Location = TextDecorationLocation.Underline,
            Stroke = theme.FindResource( "Studio.Accent" ) as IBrush ?? Ink,
            StrokeThickness = StudioLayout.Number( "DirectFormatting.MarkThickness", theme ),
            StrokeDashArray = [ 1, 2 ],
            StrokeOffset = StudioLayout.Number( "DirectFormatting.MarkOffset", theme ),
            StrokeOffsetUnit = TextDecorationUnit.Pixel
        }
    ];

    public static bool IsHidden( IElement element ) => element.HasAttribute( MarkupAttributes.Hidden ) || HtmlGrammar.DesignExcludedContainers.Contains( element.LocalName );

    public static bool IsUnsupported( IElement element ) => element.NamespaceUri != XmlNamespaces.Xhtml || !HtmlGrammar.DesignSupportedElements.Contains( element.LocalName );

    private static bool SkipsInlineContent( IElement element ) => IsHidden( element ) || IsUnsupported( element );

    public static bool HasUnrenderedText( IElement block ) => block.QuerySelectorAll( "*" )
        .Any( element => SkipsInlineContent( element ) && element.TextContent.Length > 0 );

    public static ( FontWeight? Weight, FontStyle? Slant, TextDecorationCollection? Decorations, BaselineAlignment Baseline ) InlineTypography( IText text,
        IElement block, bool uniform = false )
    {
        var bold = false;
        var italic = false;
        var marks = InlineFormat.None;
        var baseline = BaselineAlignment.Baseline;
        for ( var ancestor = text.ParentElement; ancestor is not null; ancestor = ancestor.ParentElement )
        {
            bold |= HtmlGrammar.BoldElements.Contains( ancestor.LocalName );
            italic |= HtmlGrammar.ItalicElements.Contains( ancestor.LocalName );
            marks |= InlineFormats.ForTag( ancestor.LocalName );
            if ( baseline == BaselineAlignment.Baseline )
            {
                baseline = ancestor.LocalName switch
                {
                    HtmlTags.Superscript => BaselineAlignment.Superscript,
                    HtmlTags.Subscript => BaselineAlignment.Subscript,
                    _ => BaselineAlignment.Baseline
                };
            }
            if ( ReferenceEquals( ancestor, block ) )
                break;
        }

        var decorations = StylePresentation.MergeDecorations(
            marks.HasFlag( InlineFormat.Underline ) ? TextDecorations.Underline : null,
            marks.HasFlag( InlineFormat.Strikethrough ) ? TextDecorations.Strikethrough : null );
        return uniform ? ( null, null, decorations, BaselineAlignment.Baseline ) :
            ( bold ? FontWeight.Bold : null, italic ? FontStyle.Italic : null, decorations, baseline );
    }

    /// <summary>The family, size, color and highlight an inline element gives its text where they differ from its paragraph's.</summary>
    private readonly record struct InlineFont( FontFamily? Family, double? Size, IBrush? Foreground, IBrush? Background, bool SmallCaps = false );

    private const string SmallCapsValue = "small-caps";

    // The OpenType feature a reading system uses for font-variant-caps: small-caps.
    private static readonly FontFeatureCollection SmallCapsFeatures = FontFeatureCollection.Parse( "smcp" );

    private static bool UsesSmallCaps( IElement element ) => DesignDocument.ComputedValue( element, CssProperties.FontVariantCaps ) == SmallCapsValue;

    /// <summary>
    /// The family, size, color and highlight that inline elements give their text where they differ from the paragraph's. Proofing
    /// typography overrides them all and a reading font the family, as they override the paragraph's own; dark paper keeps its ink
    /// and paper; sizes scale with the paragraph's displayed size. Colors apply only below an authored element, one with a class
    /// or style other than a link, so the user agent's link color never replaces the paper's ink.
    /// </summary>
    private sealed class InlineFonts( DocumentPresentation presentation, IReadOnlyDictionary<string, FontFamily>? bookFaces, bool darkPaper, SelectableTextBlock display, IElement block )
    {
        private readonly Dictionary<IElement, InlineFont> _elements = [];
        private readonly string? _blockFamily = DesignDocument.ComputedValue( block, CssProperties.FontFamily );
        private readonly double _blockSize = StylePresentation.Length( DesignDocument.ComputedValue( block, CssProperties.FontSize ), StylePresentation.DefaultFontSize );
        private readonly string? _blockColor = DesignDocument.ComputedValue( block, CssProperties.Color );
        private readonly string? _blockBackground = DesignDocument.ComputedValue( block, CssProperties.BackgroundColor );

        public InlineFont Of( IText text )
        {
            if ( presentation.Typography == DocumentTypography.Proofing || text.ParentElement is not { } parent || ReferenceEquals( parent, block ) )
                return default;
            if ( _elements.TryGetValue( parent, out var font ) )
                return font;
            var family = DesignDocument.ComputedValue( parent, CssProperties.FontFamily );
            var size = StylePresentation.Length( DesignDocument.ComputedValue( parent, CssProperties.FontSize ), _blockSize );
            font = new( presentation.Font == ReadingFont.Book && family is not null && family != _blockFamily ? StylePresentation.Font( family, bookFaces ) : null,
                !LayoutValue.Unchanged( _blockSize, size ) && _blockSize > 0 ? display.FontSize * size / _blockSize : null,
                Authored( parent ) ? Differing( DesignDocument.ComputedValue( parent, CssProperties.Color ), _blockColor ) : null,
                Authored( parent ) ? Differing( DesignDocument.ComputedValue( parent, CssProperties.BackgroundColor ), _blockBackground ) : null,
                UsesSmallCaps( parent ) );
            _elements[ parent ] = font;
            return font;
        }

        /// <summary>Whether a class or style on a non-link element between the text and its paragraph can author the text's colors.</summary>
        private bool Authored( IElement element )
        {
            for ( var current = element; current is not null && !ReferenceEquals( current, block ); current = current.ParentElement )
            {
                if ( current.LocalName != HtmlTags.Anchor && ( current.HasAttribute( MarkupAttributes.Class ) || current.HasAttribute( MarkupAttributes.Style ) ) )
                    return true;
            }
            return false;
        }

        private IBrush? Differing( string? value, string? paragraph ) => darkPaper || value is null || value == paragraph ? null : StylePresentation.ComputedBrush( value );
    }

    private void AddText( InlineCollection target,
        IText node,
        ( FontWeight? Weight, FontStyle? Slant, TextDecorationCollection? Decorations, BaselineAlignment Baseline ) typography,
        InlineFont font,
        IReadOnlyDictionary<IText, TextSegment>? places,
        TextDecorationCollection? inheritedDecorations )
    {
        foreach ( var ( text, changed ) in Compared.PartsOf( node, places ) )
        {
            Add( text, changed );
        }

        return;

        void Add( string content, bool changed )
        {
            var run = new PartRun( content, changed )
            {
                BaselineAlignment = typography.Baseline,
                TextDecorations = StylePresentation.MergeDecorations( inheritedDecorations, typography.Decorations )
            };
            if ( typography.Weight is { } weight )
            {
                run.FontWeight = weight;
            }
            if ( typography.Slant is { } slant )
            {
                run.FontStyle = slant;
            }
            if ( font.Family is { } family )
            {
                run.FontFamily = family;
            }
            if ( font.Size is { } size )
            {
                run.FontSize = size;
            }
            if ( font.Foreground is { } foreground )
            {
                run.Foreground = foreground;
            }
            if ( font.Background is { } background )
            {
                run.Background = background;
            }
            if ( font.SmallCaps )
            {
                run.FontFeatures = SmallCapsFeatures;
            }
            if ( changed )
            {
                var original = side == BookSide.Original;
                var role = original ? "Delete" : "Insert";
                // The run looks its colors up itself. The window would hold every run, and with it the page and the book, until it closes (#63).
                run.Bind( TextElement.BackgroundProperty, run.GetResourceObservable( $"Studio.Diff.{role}Background" ) );
                run.Bind( TextElement.ForegroundProperty, run.GetResourceObservable( $"Studio.Diff.{role}Text" ) );
                run.TextDecorations = StylePresentation.MergeDecorations( run.TextDecorations, original ? TextDecorations.Strikethrough : TextDecorations.Underline );
            }
            target.Add( run );
        }
    }
}
