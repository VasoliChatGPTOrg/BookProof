namespace BookProof.Core;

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
        var folds = new List<SourceFoldRange>();
        var pairs = new List<SourceBracketPair>();
        var truncated = false;
        if ( css )
        {
            Css();
        }
        else
        {
            Xml();
        }

        return new( folds.OrderBy( fold => fold.Offset ).ToArray(), pairs.OrderBy( pair => pair.Opening.Offset ).ToArray(), truncated );
        void Pair( int open, int openLength, int close, int closeLength, SourceBracketKind kind )
        {
            if ( pairs.Count < MaximumRegions )
            {
                pairs.Add( new( new( open, openLength ), new( close, closeLength ), kind ) );
            }
            else
            {
                truncated = true;
            }
        }
        void Fold( int start, int end, string label, int header )
        {
            if ( end <= start || source.AsSpan( start, end - start ).IndexOfAny( '\r', '\n' ) < 0 )
                return;
            if ( folds.Count < MaximumRegions )
            {
                folds.Add( new( start, end - start, label, header ) );
            }
            else
            {
                truncated = true;
            }
        }
        void Xml()
        {
            foreach ( var element in SourceXml.Read( source, ct ).Where( element => !element.Empty ) )
            {
                Pair( element.NameStart, element.Name.Length, element.CloseStart + 2, element.Name.Length, SourceBracketKind.XmlTag );
                Fold( element.OpenEnd, element.CloseStart, element.Name, element.Start );
            }
        }
        void Css()
        {
            var stack = new Stack<( char Value, int Offset )>();
            for ( var index = 0; index < source.Length; index ++ )
            {
                ct.ThrowIfCancellationRequested();
                var value = source[ index ];
                if ( value == '/' && index + 1 < source.Length && source[ index + 1 ] == '*' )
                {
                    var end = source.IndexOf( "*/", index + 2, StringComparison.Ordinal );
                    if ( end < 0 )
                        break;
                    index = end + 1;
                    continue;
                }
                if ( value is '\'' or '"' )
                {
                    var quote = value;
                    for ( index ++; index < source.Length; index ++ )
                    {
                        if ( source[ index ] == '\\' )
                        {
                            index ++;
                        }
                        else if ( source[ index ] == quote )
                            break;
                    }
                    continue;
                }
                if ( value == '\\' )
                {
                    index ++;
                    continue;
                }
                if ( value == '(' && index >= 3 && source.AsSpan( index - 3, 3 ).Equals( "url", StringComparison.OrdinalIgnoreCase ) && ( index == 3 || !char.IsLetterOrDigit( source[ index - 4 ] ) && source[ index - 4 ] is not ( '_' or '-' ) ) )
                {
                    var urlStart = index;
                    var quote = '\0';
                    var closed = false;
                    for ( index ++; index < source.Length; index ++ )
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
                            if ( item == quote )
                            {
                                quote = '\0';
                            }

                            continue;
                        }
                        if ( item is '\'' or '"' )
                        {
                            quote = item;
                            continue;
                        }
                        if ( item == ')' )
                        {
                            closed = true;
                            break;
                        }
                    }
                    if ( closed )
                    {
                        Pair( urlStart, 1, index, 1, SourceBracketKind.CssDelimiter );
                    }

                    continue;
                }
                if ( value is '(' or '[' or '{' )
                {
                    stack.Push( ( value, index ) );
                    continue;
                }
                if ( value is not ( ')' or ']' or '}' ) )
                    continue;
                var opening = value switch
                {
                    ')' => '(',
                    ']' => '[',
                    _ => '{'
                };
                // A mismatched closer invalidates its enclosing candidates; never invent a pair.
                if ( stack.Count == 0 || stack.Peek().Value != opening )
                {
                    stack.Clear();
                    continue;
                }
                var start = stack.Pop().Offset;
                Pair( start, 1, index, 1, SourceBracketKind.CssDelimiter );
                if ( opening == '{' )
                {
                    Fold( start + 1, index, ErrorText.CssBlockFold, start );
                }
            }
        }
    }
}
