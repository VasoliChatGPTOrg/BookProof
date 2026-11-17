
namespace BookProof.Core;

public sealed record SourceFoldRange( int Offset, int Length, string Label, int HeaderOffset );
public sealed record SourceBracketPair( SourceSpan Opening, SourceSpan Closing, string Kind );
public sealed record SourceLayoutAnalysis( IReadOnlyList<SourceFoldRange> Folds, IReadOnlyList<SourceBracketPair> Pairs, bool Truncated )
{
    public SourceSpan? MatchAt( int caret )
    {
        foreach ( var position in caret > 0 ? new[ ]
        {
            caret,
            caret - 1
        }:new[ ]
        {
            caret
        } )
        {
            foreach ( var pair in Pairs )
            {
                if ( position >= pair.Opening.Offset && position < pair.Opening.Offset + pair.Opening.Length )
                    return pair.Closing;
                if ( position >= pair.Closing.Offset && position < pair.Closing.Offset + pair.Closing.Length )
                    return pair.Opening;
            }
        }

        return null;
    }
    public SourceBracketPair? PairAt( int caret )
    {
        foreach ( var position in caret > 0 ? new[ ]
        {
            caret,
            caret - 1
        }:new[ ]
        {
            caret
        } )
        {
            foreach ( var pair in Pairs )
            {
                if ( position >= pair.Opening.Offset && position < pair.Opening.Offset + pair.Opening.Length || position >= pair.Closing.Offset && position < pair.Closing.Offset + pair.Closing.Length )
                    return pair;
            }
        }

        return null;
    }
}

/// <summary>Bounded view-only folding and matching ranges in exact UTF-16 source.</summary>
public static class SourceLayout
{
    public const int MaximumRegions = 6000;
    public static SourceLayoutAnalysis Analyze( string source, bool css = false, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested( );
        var folds = new List<SourceFoldRange>( );
        var pairs = new List<SourceBracketPair>( );
        var truncated = false;
        if ( css )
        {
            Css( );
        }
        else
        {
            Xml( );
        }

        return new( folds.OrderBy( fold=>fold.Offset ).ToArray( ), pairs.OrderBy( pair=>pair.Opening.Offset ).ToArray( ), truncated );
        void Pair( int open, int openLength, int close, int closeLength, string kind )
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
        void Xml( )
        {
            foreach ( var element in SourceXml.Read( source, ct ).Where( element=>! element.Empty ) )
            {
                Pair( element.NameStart, element.Name.Length, element.CloseStart + 2, element.Name.Length, "XML tag" );
                Fold( element.OpenEnd, element.CloseStart, element.Name, element.Start );
            }
        }
        void Css( )
        {
            var stack = new Stack<( char Value, int Offset )>( );
            for ( var index = 0; index < source.Length; index ++ )
            {
                ct.ThrowIfCancellationRequested( );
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
                if ( value == '(' && index >= 3 && source.AsSpan( index - 3, 3 ).Equals( "url", StringComparison.OrdinalIgnoreCase ) && ( index == 3 || ! char.IsLetterOrDigit( source[ index - 4 ] ) && source[ index - 4 ] is not ( '_' or '-' ) ) )
                {
                    var urlStart = index;
                    var quote = '\0';
                    var closed = false;
                    for ( index ++; index < source.Length; index ++ )
                    {
                        ct.ThrowIfCancellationRequested( );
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
                        Pair( urlStart, 1, index, 1, "CSS delimiter" );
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
                    ')'=>'(',
                    ']'=>'[',
                    _=>'{'
                };
                // A mismatched closer invalidates its enclosing candidates; never invent a pair.
                if ( stack.Count == 0 || stack.Peek( ).Value != opening )
                {
                    stack.Clear( );
                    continue;
                }
                var start = stack.Pop( ).Offset;
                Pair( start, 1, index, 1, "CSS delimiter" );
                if ( opening == '{' )
                {
                    Fold( start + 1, index, "CSS block", start );
                }
            }
        }
    }
}
