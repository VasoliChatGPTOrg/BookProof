
namespace Vipl.BookProof.SourceEditing;

public sealed record SourceFoldRange( int Offset, int Length, string Label, int HeaderOffset );

public enum SourceBracketKind
{
    XmlTag, CssDelimiter
}

public sealed record SourceBracketPair( SourceSpan Opening, SourceSpan Closing, SourceBracketKind Kind );

public sealed record SourceLayoutAnalysis( IReadOnlyList<SourceFoldRange> Folds, IReadOnlyList<SourceBracketPair> Pairs, bool Truncated )
{
    public SourceSpan? MatchAt( int caret ) => Hit( caret ) is { } match
        ? match.Opening ? match.Pair.Closing : match.Pair.Opening : null;

    public SourceBracketPair? PairAt( int caret ) => Hit( caret )?.Pair;

    private ( SourceBracketPair Pair, bool Opening )? Hit( int caret ) =>
        HitAt( caret ) ?? ( caret > 0 ? HitAt( caret - 1 ) : null );

    private ( SourceBracketPair Pair, bool Opening )? HitAt( int position )
    {
        foreach ( var pair in Pairs )
        {
            if ( Inside( pair.Opening ) )
                return ( pair, true );
            if ( Inside( pair.Closing ) )
                return ( pair, false );
        }
        return null;

        bool Inside( SourceSpan span ) => position >= span.Offset && position < span.Offset + span.Length;
    }
}

/// <summary>Bounded view-only folding and matching ranges in exact UTF-16 source.</summary>
public static class SourceLayout
{
    public const int MaximumRegions = 6000;

    public static SourceLayoutAnalysis Analyze( string source, bool css = false, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var layout = new LayoutBuilder( source, ct );
        if ( css )
        {
            layout.ReadCss();
        }
        else
        {
            layout.ReadXml();
        }

        return layout.Build();
    }

    /// <summary>Collects folds and pairs within the shared region budget and records when the budget truncates them.</summary>
    private sealed class LayoutBuilder( string source, CancellationToken ct )
    {
        private const string CssCommentStart = "/*";
        private const string CssCommentEnd = "*/";
        private const int ClosingTagNameOffset = 2;

        private readonly List<SourceFoldRange> _folds = [];
        private readonly List<SourceBracketPair> _pairs = [];
        private bool _truncated;

        internal SourceLayoutAnalysis Build() => new( _folds.OrderBy( fold => fold.Offset ).ToArray(), _pairs.OrderBy( pair => pair.Opening.Offset ).ToArray(), _truncated );

        internal void ReadXml()
        {
            foreach ( var element in SourceXml.Read( source, ct ).Where( element => !element.Empty ) )
            {
                Pair( element.NameStart, element.Name.Length, element.CloseStart + ClosingTagNameOffset, element.Name.Length, SourceBracketKind.XmlTag );
                Fold( element.OpenEnd, element.CloseStart, element.Name, element.Start );
            }
        }

        /// <summary>Pairs CSS delimiters outside comments, strings and escapes; a url() argument is one opaque pair.</summary>
        internal void ReadCss()
        {
            var open = new Stack<( char Value, int Offset )>();
            for ( var index = 0; index < source.Length; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                var value = source[ index ];
                if ( source.AsSpan( index ).StartsWith( CssCommentStart ) )
                {
                    var end = source.IndexOf( CssCommentEnd, index + CssCommentStart.Length, StringComparison.Ordinal );
                    if ( end < 0 )
                        break;
                    index = end + CssCommentEnd.Length - 1;
                    continue;
                }
                switch ( value )
                {
                    case '\'' or '"':
                        index = StringEnd( index );
                        break;
                    case '\\':
                        index ++;
                        break;
                    case '(' when StartsUrlFunction( index ):
                        index = ReadUrl( index );
                        break;
                    case '(' or '[' or '{':
                        open.Push( ( value, index ) );
                        break;
                    case ')' or ']' or '}':
                        Close( open, value, index );
                        break;
                }
            }
        }

        /// <summary>The closing quote of the string that starts at <paramref name="start"/>, or past the source end.</summary>
        private int StringEnd( int start )
        {
            var quote = source[ start ];
            var index = start + 1;
            while ( index < source.Length && source[ index ] != quote )
            {
                index += source[ index ] == '\\' ? 2 : 1;
            }

            return index;
        }

        /// <summary>Whether the parenthesis at <paramref name="index"/> follows a standalone url function name.</summary>
        private bool StartsUrlFunction( int index )
        {
            var nameStart = index - CssRules.UrlFunctionName.Length;
            if ( nameStart < 0 || !source.AsSpan( nameStart, CssRules.UrlFunctionName.Length ).Equals( CssRules.UrlFunctionName, StringComparison.OrdinalIgnoreCase ) )
                return false;
            return nameStart == 0 || !char.IsLetterOrDigit( source[ nameStart - 1 ] ) && source[ nameStart - 1 ] is not ( '_' or '-' );
        }

        /// <summary>Pairs a closed url() argument and returns where it ends; quotes and escapes inside it never close it.</summary>
        private int ReadUrl( int urlStart )
        {
            var quote = '\0';
            for ( var index = urlStart + 1; index < source.Length; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                var item = source[ index ];
                if ( item == '\\' )
                {
                    index ++;
                    continue;
                }
                if ( quote != '\0' )
                {
                    quote = item == quote ? '\0' : quote;
                    continue;
                }
                switch ( item )
                {
                    case '\'' or '"':
                        quote = item;
                        break;
                    case ')':
                        Pair( urlStart, 1, index, 1, SourceBracketKind.CssDelimiter );
                        return index;
                }
            }
            return source.Length;
        }

        /// <summary>A mismatched closer invalidates its enclosing candidates; a pair is never invented.</summary>
        private void Close( Stack<( char Value, int Offset )> open, char closer, int index )
        {
            var opening = closer switch
            {
                ')' => '(',
                ']' => '[',
                _ => '{'
            };
            if ( open.Count == 0 || open.Peek().Value != opening )
            {
                open.Clear();
                return;
            }
            var start = open.Pop().Offset;
            Pair( start, 1, index, 1, SourceBracketKind.CssDelimiter );
            if ( opening == '{' )
            {
                Fold( start + 1, index, SourceEditingText.CssBlockFold, start );
            }
        }

        private void Pair( int open, int openLength, int close, int closeLength, SourceBracketKind kind )
        {
            if ( _pairs.Count < MaximumRegions )
            {
                _pairs.Add( new( new( open, openLength ), new( close, closeLength ), kind ) );
            }
            else
            {
                _truncated = true;
            }
        }

        /// <summary>Only multi-line ranges fold.</summary>
        private void Fold( int start, int end, string label, int header )
        {
            if ( end <= start || source.AsSpan( start, end - start ).IndexOfAny( '\r', '\n' ) < 0 )
                return;
            if ( _folds.Count < MaximumRegions )
            {
                _folds.Add( new( start, end - start, label, header ) );
            }
            else
            {
                _truncated = true;
            }
        }
    }
}
