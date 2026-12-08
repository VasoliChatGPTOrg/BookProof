namespace Vipl.BookProof.Core;

/// <summary>One declaration of a style attribute: its property as written, its value without the importance mark, and that mark.</summary>
internal sealed record InlineDeclaration( string Property, string Value, bool Important )
{
    /// <summary>The value as a reader sees it, with its importance mark.</summary>
    internal string Shown => Important ? Value + " " + InlineStyle.ImportantMark : Value;
}

/// <summary>
/// Reads and writes the declarations of a style attribute without a stylesheet parser, so that a declaration a rule
/// does not touch is written back with the value it had: custom properties, unknown properties and vendor values stay.
/// </summary>
internal static class InlineStyle
{
    internal const string ImportantMark = "!important";

    private const string CustomPropertyPrefix = "--";

    /// <summary>The declarations in the order written; a piece without a property or a colon is not a declaration and is left out.</summary>
    internal static ImmutableArray<InlineDeclaration> Parse( string? style )
    {
        var declarations = ImmutableArray.CreateBuilder<InlineDeclaration>();
        foreach ( var piece in SplitTopLevel( style ?? "", ';' ) )
        {
            var colon = piece.IndexOf( ':' );
            if ( colon <= 0 || piece[ .. colon ].Trim() is not { Length: > 0 } property )
                continue;
            var ( value, important ) = SplitImportance( piece[ ( colon + 1 ) .. ] );
            declarations.Add( new( property, value, important ) );
        }

        return declarations.ToImmutable();
    }

    internal static string Serialize( IEnumerable<InlineDeclaration> declarations ) =>
        string.Join( "; ", declarations.Select( declaration => declaration.Property + ": " + declaration.Shown ) );

    /// <summary>Whether two names are the same property: custom properties are case-sensitive, every other property is not.</summary>
    internal static bool SameProperty( string first, string second ) => first.StartsWith( CustomPropertyPrefix, StringComparison.Ordinal )
        ? string.Equals( first, second, StringComparison.Ordinal )
        : string.Equals( first, second, StringComparison.OrdinalIgnoreCase );

    /// <summary>
    /// Takes the named properties out of the declarations and then declares one, where the element first declared that
    /// property, else where the first removed one stood, else at the end. A dry run and the writing of accepted changes both go through here, so they agree.
    /// </summary>
    internal static void Apply( List<InlineDeclaration> declarations, ImmutableArray<string> removes, InlineDeclaration? sets )
    {
        var place = sets is null ? - 1 : declarations.FindIndex( declaration => SameProperty( declaration.Property, sets.Property ) );
        if ( place < 0 && sets is not null )
        {
            place = declarations.FindIndex( declaration => removes.Any( removed => SameProperty( removed, declaration.Property ) ) );
        }

        var before = place < 0 ? 0 : declarations.Take( place ).Count( declaration => removes.Any( removed => SameProperty( removed, declaration.Property ) ) );
        declarations.RemoveAll( declaration => removes.Any( removed => SameProperty( removed, declaration.Property ) ) || ( sets is not null && SameProperty( sets.Property, declaration.Property ) ) );
        if ( sets is not null )
        {
            declarations.Insert( place < 0 ? declarations.Count : place - before, sets );
        }
    }

    /// <summary>A value and whether it ends with the importance mark, which is not part of the value.</summary>
    internal static ( string Value, bool Important ) SplitImportance( string text )
    {
        var value = text.Trim();
        return value.EndsWith( ImportantMark, StringComparison.OrdinalIgnoreCase )
            ? ( value[ .. ^ ImportantMark.Length ].TrimEnd(), true )
            : ( value, false );
    }

    /// <summary>
    /// The pieces between separators that stand outside quotes and parentheses, trimmed, without the empty ones; a
    /// backslash keeps the character after it. An unclosed quote or parenthesis keeps the rest in one piece.
    /// </summary>
    internal static IEnumerable<string> SplitTopLevel( string text, char separator )
    {
        var nesting = new Nesting();
        var start = 0;
        for ( var index = 0; index < text.Length; index ++ )
        {
            if ( !nesting.Splits( text[ index ], separator ) )
                continue;
            if ( text[ start .. index ].Trim() is { Length: > 0 } piece )
            {
                yield return piece;
            }

            start = index + 1;
        }

        if ( start < text.Length && text[ start .. ].Trim() is { Length: > 0 } last )
        {
            yield return last;
        }
    }

    /// <summary>Whether quotes and parentheses close in the text, so that it cannot run into the declaration after it.</summary>
    internal static bool IsBalanced( string text )
    {
        var nesting = new Nesting();
        foreach ( var character in text )
        {
            nesting.Read( character );
        }

        return nesting.Closed;
    }

    /// <summary>Where a scan stands among quotes, parentheses and backslash escapes.</summary>
    private struct Nesting
    {
        private int _depth;
        private char _quote;
        private bool _escaped;
        private bool _closedTooOften;

        /// <summary>Whether everything opened so far is closed and nothing was closed that was not open.</summary>
        internal readonly bool Closed => _depth == 0 && _quote == '\0' && !_escaped && !_closedTooOften;

        /// <summary>Reads a character and says whether it is the separator standing outside quotes and parentheses.</summary>
        internal bool Splits( char character, char separator )
        {
            var outside = _depth == 0 && _quote == '\0' && !_escaped;
            Read( character );
            return outside && character == separator;
        }

        internal void Read( char character )
        {
            if ( _escaped )
            {
                _escaped = false;
                return;
            }

            if ( character == '\\' )
            {
                _escaped = true;
                return;
            }

            if ( _quote != '\0' )
            {
                _quote = character == _quote ? '\0' : _quote;
                return;
            }

            switch ( character )
            {
                case '"' or '\'':
                    _quote = character;
                    break;

                case '(':
                    _depth ++;
                    break;

                case ')':
                    _closedTooOften |= _depth == 0;
                    _depth = Math.Max( 0, _depth - 1 );
                    break;
            }
        }
    }
}
