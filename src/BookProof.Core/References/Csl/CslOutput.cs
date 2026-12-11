using System.Collections.Frozen;
using System.Text;
using System.Xml;

namespace Vipl.BookProof.Core;

/// <summary>Inline formatting a CSL element or CSL JSON rich text applies to rendered text.</summary>
[ Flags ]
internal enum CslFormat
{
    None = 0,
    Italic = 1,
    Bold = 2,
    SmallCaps = 4,
    Underline = 8,
    Superscript = 16,
    Subscript = 32,
    Upright = 64,
    NormalWeight = 128,

    /// <summary>Text that CSL JSON marks with <c>&lt;span class="nocase"&gt;</c>; text case changes leave it as written.</summary>
    NoCase = 256
}

/// <summary>The CSL display attribute; rendered as a span class so that a fragment stays phrasing content.</summary>
internal enum CslDisplay
{
    Inline, Block, LeftMargin, RightInline, Indent
}

internal readonly record struct CslSegment( string Text, CslFormat Format = CslFormat.None, CslDisplay Display = CslDisplay.Inline,
    string? WebLink = null );

/// <summary>
/// Builds and serializes rendered text. Text from styles and data is always escaped; the XHTML output contains only the fixed
/// phrasing elements below and validated HTTP(S) bibliography links.
/// </summary>
internal static class CslOutput
{
    private const string PeriodsAndTerminals = ".?!";
    private const string NormalWeightStyle = "font-weight:normal";
    private const string UprightStyle = "font-style:normal";
    private const string SmallCapsStyle = "font-variant:small-caps";
    private const string UnderlineStyle = "text-decoration:underline";

    /// <summary>The CSL JSON rich-text tags, as written in the data, and the formatting each applies.</summary>
    private static readonly FrozenDictionary<string, CslFormat> RichTextTags = new Dictionary<string, CslFormat>
    {
        [ "<i>" ] = CslFormat.Italic,
        [ "<b>" ] = CslFormat.Bold,
        [ "<sup>" ] = CslFormat.Superscript,
        [ "<sub>" ] = CslFormat.Subscript,
        [ "<span class=\"nocase\">" ] = CslFormat.NoCase,
        [ "<span style=\"" + SmallCapsStyle + ";\">" ] = CslFormat.SmallCaps,
        [ "<span style=\"font-variant: small-caps;\">" ] = CslFormat.SmallCaps
    }.ToFrozenDictionary( StringComparer.Ordinal );

    private static readonly FrozenDictionary<CslFormat, string> ClosingTags = new Dictionary<CslFormat, string>
    {
        [ CslFormat.Italic ] = "</i>",
        [ CslFormat.Bold ] = "</b>",
        [ CslFormat.Superscript ] = "</sup>",
        [ CslFormat.Subscript ] = "</sub>",
        [ CslFormat.NoCase ] = "</span>",
        [ CslFormat.SmallCaps ] = "</span>"
    }.ToFrozenDictionary();

    /// <summary>The XHTML each formatting flag writes, outermost first.</summary>
    private static readonly ( CslFormat Format, string Open, string Close )[] Markup =
    [
        ( CslFormat.Bold, "<b>", "</b>" ),
        ( CslFormat.NormalWeight, "<span style=\"" + NormalWeightStyle + "\">", "</span>" ),
        ( CslFormat.Italic, "<i>", "</i>" ),
        ( CslFormat.Upright, "<span style=\"" + UprightStyle + "\">", "</span>" ),
        ( CslFormat.SmallCaps, "<span style=\"" + SmallCapsStyle + "\">", "</span>" ),
        ( CslFormat.Underline, "<span style=\"" + UnderlineStyle + "\">", "</span>" ),
        ( CslFormat.Superscript, "<sup>", "</sup>" ),
        ( CslFormat.Subscript, "<sub>", "</sub>" )
    ];

    /// <summary>Whether the value is a complete style attribute produced by the CSL formatter.</summary>
    internal static bool WritesInlineStyle( string value ) => value is NormalWeightStyle or UprightStyle or SmallCapsStyle or UnderlineStyle;

    private static readonly FrozenDictionary<CslDisplay, string> DisplayClasses = new Dictionary<CslDisplay, string>
    {
        [ CslDisplay.Block ] = BibliographySemantics.BlockClass,
        [ CslDisplay.LeftMargin ] = BibliographySemantics.LeftMarginClass,
        [ CslDisplay.RightInline ] = BibliographySemantics.RightInlineClass,
        [ CslDisplay.Indent ] = BibliographySemantics.IndentClass
    }.ToFrozenDictionary();

    /// <summary>Words that title case leaves in lowercase inside a title, from the CSL 1.0.2 specification.</summary>
    private static readonly FrozenSet<string> TitleStopWords = new[]
    {
        "a",
        "an",
        "and",
        "as",
        "at",
        "but",
        "by",
        "down",
        "for",
        "from",
        "in",
        "into",
        "nor",
        "of",
        "on",
        "onto",
        "or",
        "over",
        "so",
        "the",
        "till",
        "to",
        "up",
        "via",
        "with",
        "yet"
    }.ToFrozenSet( StringComparer.Ordinal );

    internal static bool IsEmpty( IReadOnlyList<CslSegment> segments ) => segments.All( segment => segment.Text.Length == 0 );

    internal static string PlainText( IEnumerable<CslSegment> segments ) => string.Concat( segments.Select( segment => segment.Text ) );

    /// <summary>
    /// Segments of a data value. The CSL JSON formatting tags apply their formatting; any other markup is text and is escaped
    /// when serialized, so data never adds elements or attributes to the output.
    /// </summary>
    internal static List<CslSegment> RichText( string value )
    {
        var segments = new List<CslSegment>();
        var open = new Stack<CslFormat>();
        var text = new StringBuilder();
        var index = 0;
        while ( index < value.Length )
        {
            if ( value[ index ] == '<' && Tag( value, index ) is { } tag )
            {
                Flush();
                if ( tag.Opening )
                {
                    open.Push( tag.Format );
                }
                else
                {
                    open.Pop();
                }
                index += tag.Length;
                continue;
            }
            text.Append( value[ index ] );
            index ++;
        }
        Flush();
        return segments;

        void Flush()
        {
            if ( text.Length == 0 )
                return;
            segments.Add( new( text.ToString(), open.Aggregate( CslFormat.None, ( format, item ) => format | item ) ) );
            text.Clear();
        }

        ( bool Opening, CslFormat Format, int Length )? Tag( string source, int start )
        {
            foreach ( var ( markup, format ) in RichTextTags )
            {
                if ( string.CompareOrdinal( source, start, markup, 0, markup.Length ) == 0 )
                    return ( true, format, markup.Length );
            }
            if ( open.TryPeek( out var current ) && ClosingTags[ current ] is var closing &&
                string.CompareOrdinal( source, start, closing, 0, closing.Length ) == 0 )
                return ( false, current, closing.Length );
            return null;
        }
    }

    internal static void Format( List<CslSegment> segments, CslElement element )
    {
        var format = CslFormat.None;
        format |= element[ "font-style" ] switch
        {
            "italic" or "oblique" => CslFormat.Italic,
            "normal" => CslFormat.Upright,
            _ => CslFormat.None
        };
        format |= element[ "font-weight" ] switch
        {
            "bold" => CslFormat.Bold,
            "normal" or "light" => CslFormat.NormalWeight,
            _ => CslFormat.None
        };
        format |= element[ "font-variant" ] == "small-caps" ? CslFormat.SmallCaps : CslFormat.None;
        format |= element[ "text-decoration" ] == "underline" ? CslFormat.Underline : CslFormat.None;
        format |= element[ "vertical-align" ] switch
        {
            "sup" => CslFormat.Superscript,
            "sub" => CslFormat.Subscript,
            _ => CslFormat.None
        };
        if ( format == CslFormat.None )
            return;
        for ( var index = 0; index < segments.Count; index ++ )
        {
            var current = segments[ index ].Format;
            var combined = current | format;
            if ( format.HasFlag( CslFormat.Upright ) )
            {
                combined &= ~ CslFormat.Italic;
            }
            if ( format.HasFlag( CslFormat.Italic ) )
            {
                combined &= ~ CslFormat.Upright;
            }
            segments[ index ] = segments[ index ] with
            {
                Format = combined
            };
        }
    }

    internal static void Display( List<CslSegment> segments, string? display )
    {
        var value = display switch
        {
            "block" => CslDisplay.Block,
            "left-margin" => CslDisplay.LeftMargin,
            "right-inline" => CslDisplay.RightInline,
            "indent" => CslDisplay.Indent,
            _ => CslDisplay.Inline
        };
        if ( value == CslDisplay.Inline )
            return;
        for ( var index = 0; index < segments.Count; index ++ )
        {
            segments[ index ] = segments[ index ] with
            {
                Display = value
            };
        }
    }

    internal static void Affix( List<CslSegment> segments, string? prefix, string? suffix )
    {
        var display = segments.Count > 0 ? segments[ 0 ].Display : CslDisplay.Inline;
        if ( !string.IsNullOrEmpty( prefix ) )
        {
            segments.Insert( 0, new( prefix, Display: display ) );
        }
        if ( !string.IsNullOrEmpty( suffix ) )
        {
            segments.Add( new( suffix, Display: segments[ ^ 1 ].Display ) );
        }
    }

    internal static void StripPeriods( List<CslSegment> segments )
    {
        for ( var index = 0; index < segments.Count; index ++ )
        {
            if ( !segments[ index ].Format.HasFlag( CslFormat.NoCase ) )
            {
                segments[ index ] = segments[ index ] with
                {
                    Text = segments[ index ].Text.Replace( ".", "", StringComparison.Ordinal )
                };
            }
        }
    }

    internal static List<CslSegment> Join( IEnumerable<List<CslSegment>> parts, string? delimiter )
    {
        var joined = new List<CslSegment>();
        foreach ( var part in parts.Where( part => !IsEmpty( part ) ) )
        {
            if ( joined.Count > 0 && !string.IsNullOrEmpty( delimiter ) )
            {
                joined.Add( new( delimiter ) );
            }
            joined.AddRange( part );
        }
        return joined;
    }

    /// <summary>
    /// Applies a CSL text-case to the segments. Case mapping is culture-invariant and maps one UTF-16 unit to one, so segment
    /// boundaries stay; text marked nocase keeps its case. Title case applies only to English or untagged items, as CSL specifies.
    /// </summary>
    internal static void TextCase( List<CslSegment> segments, string? textCase, string? language )
    {
        if ( textCase is null || segments.Count == 0 )
            return;
        if ( textCase == "title" && language is { Length: > 0 } && !language.StartsWith( "en", StringComparison.OrdinalIgnoreCase ) )
            return;
        var characters = PlainText( segments ).ToCharArray();
        var locked = new bool[ characters.Length ];
        var position = 0;
        foreach ( var segment in segments )
        {
            Array.Fill( locked, segment.Format.HasFlag( CslFormat.NoCase ), position, segment.Text.Length );
            position += segment.Text.Length;
        }

        switch ( textCase )
        {
            case "lowercase":
                Map( 0, characters.Length, char.ToLowerInvariant );
                break;
            case "uppercase":
                Map( 0, characters.Length, char.ToUpperInvariant );
                break;
            case "capitalize-first":
                CapitalizeWord( FirstLetter( 0 ) );
                break;
            case "capitalize-all":
                foreach ( var ( start, _ ) in Words() )
                {
                    CapitalizeWord( start );
                }
                break;
            case "sentence":
                if ( characters.Where( ( character, index ) => !locked[ index ] && char.IsLetter( character ) ).All( char.IsUpper ) )
                {
                    Map( 0, characters.Length, char.ToLowerInvariant );
                }
                CapitalizeWord( FirstLetter( 0 ) );
                break;
            case "title":
                TitleCase();
                break;
        }

        position = 0;
        for ( var index = 0; index < segments.Count; index ++ )
        {
            var length = segments[ index ].Text.Length;
            segments[ index ] = segments[ index ] with
            {
                Text = new string( characters, position, length )
            };
            position += length;
        }

        return;

        void Map( int start, int end, Func<char, char> map )
        {
            for ( var index = start; index < end; index ++ )
            {
                if ( !locked[ index ] )
                {
                    characters[ index ] = map( characters[ index ] );
                }
            }
        }

        int FirstLetter( int start )
        {
            for ( var index = start; index < characters.Length; index ++ )
            {
                if ( char.IsLetter( characters[ index ] ) )
                    return index;
            }
            return - 1;
        }

        void CapitalizeWord( int start )
        {
            if ( start >= 0 && !locked[ start ] )
            {
                characters[ start ] = char.ToUpperInvariant( characters[ start ] );
            }
        }

        List<( int Start, int End )> Words()
        {
            var words = new List<( int, int )>();
            var index = 0;
            while ( index < characters.Length )
            {
                while ( index < characters.Length && char.IsWhiteSpace( characters[ index ] ) )
                {
                    index ++;
                }
                var start = index;
                while ( index < characters.Length && !char.IsWhiteSpace( characters[ index ] ) )
                {
                    index ++;
                }
                if ( index > start )
                {
                    words.Add( ( start, index ) );
                }
            }
            return words;
        }

        void TitleCase()
        {
            var words = Words();
            for ( var number = 0; number < words.Count; number ++ )
            {
                var ( start, end ) = words[ number ];
                var word = new string( characters, start, end - start );
                if ( !word.Where( char.IsLetter ).All( char.IsLower ) )
                    continue;
                var afterColon = number > 0 && characters[ words[ number - 1 ].End - 1 ] == ':';
                var bare = word.Trim( '“', '"', '(', '‘', '\'', '[' ).TrimEnd( ',', '.', ';', ':', '”', '"', ')', '’', ']' );
                if ( number == 0 || number == words.Count - 1 || afterColon || !TitleStopWords.Contains( bare ) )
                {
                    CapitalizeWord( FirstLetter( start ) is var letter && letter < end ? letter : - 1 );
                }
            }
        }
    }

    /// <summary>
    /// The finished segments: collided periods and doubled spaces between segments are reduced, a period or comma after a closing
    /// quote moves inside it when the locale asks for that, and adjacent segments with the same formatting merge.
    /// </summary>
    internal static List<CslSegment> Finish( IReadOnlyList<CslSegment> segments, bool punctuationInQuote, string closeQuote )
    {
        var finished = new List<CslSegment>();
        var written = new StringBuilder();
        foreach ( var original in segments )
        {
            var segment = original;
            if ( segment.Text.Length == 0 )
                continue;
            if ( written.Length > 0 )
            {
                var last = written[ ^ 1 ];
                var first = segment.Text[ 0 ];
                if ( first == '.' && PeriodsAndTerminals.Contains( last ) || first == ' ' && last == ' ' )
                {
                    segment = segment with
                    {
                        Text = segment.Text[ 1 .. ]
                    };
                }
                else if ( punctuationInQuote && first is '.' or ',' && closeQuote.Length > 0 && finished.Count > 0 &&
                    finished[ ^ 1 ].Text.EndsWith( closeQuote, StringComparison.Ordinal ) )
                {
                    var quoted = finished[ ^ 1 ].Text;
                    var inside = quoted[ .. ^ closeQuote.Length ];
                    var moved = inside.Length > 0 && PeriodsAndTerminals.Contains( inside[ ^ 1 ] ) ? inside : inside + first;
                    finished[ ^ 1 ] = finished[ ^ 1 ] with
                    {
                        Text = moved + closeQuote
                    };
                    written.Clear().Append( PlainText( finished ) );
                    segment = segment with
                    {
                        Text = segment.Text[ 1 .. ]
                    };
                }
            }
            if ( segment.Text.Length == 0 )
                continue;
            if ( finished.Count > 0 && finished[ ^ 1 ].Format == segment.Format && finished[ ^ 1 ].Display == segment.Display &&
                finished[ ^ 1 ].WebLink == segment.WebLink )
            {
                finished[ ^ 1 ] = finished[ ^ 1 ] with
                {
                    Text = finished[ ^ 1 ].Text + segment.Text
                };
            }
            else
            {
                finished.Add( segment );
            }
            written.Append( segment.Text );
        }
        return finished;
    }

    internal static string Text( IEnumerable<CslSegment> segments ) => XmlSafe( PlainText( segments ) );

    /// <summary>Serializes finished segments as an XHTML fragment of phrasing content with escaped text.</summary>
    internal static string Xhtml( IReadOnlyList<CslSegment> segments )
    {
        var output = new StringBuilder();
        var index = 0;
        while ( index < segments.Count )
        {
            var display = segments[ index ].Display;
            // In an EPUB without CSL layout CSS the label and the entry still need a word boundary.
            if ( index > 0 && display == CslDisplay.RightInline && segments[ index - 1 ].Display == CslDisplay.LeftMargin &&
                !char.IsWhiteSpace( segments[ index - 1 ].Text[ ^ 1 ] ) && !char.IsWhiteSpace( segments[ index ].Text[ 0 ] ) )
            {
                output.Append( ' ' );
            }
            if ( display != CslDisplay.Inline )
            {
                output.Append( "<span class=\"" ).Append( DisplayClasses[ display ] ).Append( "\">" );
            }
            while ( index < segments.Count && segments[ index ].Display == display )
            {
                var segment = segments[ index ];
                if ( segment.WebLink is { } link )
                {
                    output.Append( '<' ).Append( HtmlTags.Anchor ).Append( ' ' ).Append( MarkupAttributes.Href ).Append( "=\"" );
                    Escape( output, link );
                    output.Append( "\">" );
                }
                foreach ( var ( format, open, _ ) in Markup )
                {
                    if ( segment.Format.HasFlag( format ) )
                    {
                        output.Append( open );
                    }
                }
                Escape( output, XmlSafe( segment.Text ) );
                for ( var markup = Markup.Length - 1; markup >= 0; markup -- )
                {
                    if ( segment.Format.HasFlag( Markup[ markup ].Format ) )
                    {
                        output.Append( Markup[ markup ].Close );
                    }
                }
                if ( segment.WebLink is not null )
                {
                    output.Append( "</" ).Append( HtmlTags.Anchor ).Append( '>' );
                }
                index ++;
            }
            if ( display != CslDisplay.Inline )
            {
                output.Append( "</span>" );
            }
        }
        return output.ToString();
    }

    private static void Escape( StringBuilder output, string text )
    {
        foreach ( var character in text )
        {
            if ( character switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                _ => null
            } is { } entity )
            {
                output.Append( entity );
            }
            else
            {
                output.Append( character );
            }
        }
    }

    /// <summary>The text without characters that XML cannot contain, such as control characters and unpaired surrogates.</summary>
    private static string XmlSafe( string text )
    {
        if ( text.All( XmlConvert.IsXmlChar ) )
            return text;
        var safe = new StringBuilder( text.Length );
        for ( var index = 0; index < text.Length; index ++ )
        {
            if ( XmlConvert.IsXmlChar( text[ index ] ) )
            {
                safe.Append( text[ index ] );
            }
            else if ( index + 1 < text.Length && XmlConvert.IsXmlSurrogatePair( text[ index + 1 ], text[ index ] ) )
            {
                safe.Append( text, index, 2 );
                index ++;
            }
        }
        return safe.ToString();
    }
}
