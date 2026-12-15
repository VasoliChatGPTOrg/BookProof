using System.Text.RegularExpressions;

namespace Vipl.BookProof.SourceEditing;

/// <summary>
/// Local completion inside CSS: a stylesheet, a <c>style</c> element or a <c>style</c> attribute. It offers property
/// names, the keywords a property takes, custom properties, at-rules, the book's classes and IDs in selectors and local
/// resources in <c>url()</c>. It reads only the text before the caret and never parses or changes the stylesheet.
/// </summary>
internal static partial class CssCompletion
{
    [ GeneratedRegex( @"(?<![\w-])--[\p{L}_][\p{L}\p{N}_-]*(?=\s*:)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: SourceCompletion.MatchTimeoutMilliseconds ) ]
    private static partial Regex CustomProperty();

    private const string VariableFunction = "var(";
    private const string CommentStart = "/*";
    private const string CommentEnd = "*/";

    /// <summary>Where the caret is in the CSS grammar, found by scanning the region up to the caret.</summary>
    private sealed record Position( bool Declarations, int StatementStart, int FunctionStart, char Quote );

    /// <summary>
    /// Suggestions at <paramref name="caret"/> for the CSS that starts at <paramref name="regionStart"/>.
    /// <paramref name="declarationsOnly"/> is true for a <c>style</c> attribute, whose whole value is one declaration list.
    /// </summary>
    internal static SourceCompletionResult? Suggest( SourceCompletionCatalog catalog, string source, string path, int regionStart, int caret, bool declarationsOnly, CancellationToken cancellationToken )
    {
        if ( Locate( source, regionStart, caret, declarationsOnly, cancellationToken ) is not { } position )
            return null;
        var word = caret;
        while ( word > position.StatementStart && NameCharacter( source[ word - 1 ] ) )
        {
            word --;
        }

        var wordEnd = caret;
        while ( wordEnd < source.Length && NameCharacter( source[ wordEnd ] ) )
        {
            wordEnd ++;
        }

        var prefix = source[ word .. caret ];
        if ( position.FunctionStart >= 0 && source.AsSpan( position.FunctionStart ).StartsWith( CssRules.UrlFunction, StringComparison.OrdinalIgnoreCase ) )
            return SuggestResource( catalog, source, path, position, caret );
        if ( position.Quote != '\0' )
            return null;
        if ( position.FunctionStart >= 0 && source.AsSpan( position.FunctionStart ).StartsWith( VariableFunction, StringComparison.OrdinalIgnoreCase ) )
            return SourceCompletion.Result( word, wordEnd, SourceEditingText.CompletionCssVariable, prefix, CustomProperties( catalog, source ), SourceEditingText.CompletionCssVariableHelp );
        if ( !position.Declarations )
            return SuggestSelector( catalog, source, word, wordEnd, prefix );
        var colon = source.IndexOf( ':', position.StatementStart, caret - position.StatementStart );
        if ( colon < 0 )
            return SourceCompletion.Result( word, wordEnd, SourceEditingText.CompletionCssProperty, prefix, CssVocabulary.Properties.Concat( CustomProperties( catalog, source ) ), SourceEditingText.CompletionCssPropertyHelp );
        var property = source[ position.StatementStart .. colon ].Trim().ToLowerInvariant();
        return CssVocabulary.Keywords( property ) is { Length: > 0 } keywords
            ? SourceCompletion.Result( word, wordEnd, ErrorText.Format( SourceEditingText.CompletionAttributeValue, property ), prefix, keywords.Concat( CssVocabulary.GlobalKeywords ), SourceEditingText.CompletionCssValueHelp )
            : null;
    }

    /// <summary>
    /// Whether the character just typed at the end of <paramref name="before"/> starts a property name, a value or an
    /// at-rule in a stylesheet. <paramref name="before"/> is the stylesheet up to the caret, or its last characters.
    /// </summary>
    internal static bool TypingOffersCompletion( ReadOnlySpan<char> before )
    {
        if ( before.IsEmpty || before.LastIndexOf( CommentStart ) is >= 0 and var comment && before[ comment .. ].IndexOf( CommentEnd ) < 0 )
            return false;
        var typed = before[ ^ 1 ];
        if ( typed == '@' )
            return true;
        var statement = before[ ( before.LastIndexOfAny( '{', '}', ';' ) + 1 ) .. ];
        var block = before.LastIndexOfAny( '{', '}' );
        if ( block < 0 || before[ block ] == '}' )
            return false;
        if ( typed == ' ' )
            return statement.Length > 1 && statement[ ^ 2 ] == ':';
        return ( char.IsLetter( typed ) || typed == '-' ) && statement.TrimStart().Length == 1;
    }

    /// <summary>Walks comments, strings, blocks and functions from the region's start; null inside a comment.</summary>
    private static Position? Locate( string source, int regionStart, int caret, bool declarationsOnly, CancellationToken cancellationToken )
    {
        var blocks = new Stack<bool>();
        var functions = new Stack<int>();
        var declarations = declarationsOnly;
        var statement = regionStart;
        var quote = '\0';
        for ( var i = regionStart; i < caret; i ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var c = source[ i ];
            if ( quote != '\0' )
            {
                if ( c == '\\' )
                {
                    i ++;
                }
                else if ( c == quote )
                {
                    quote = '\0';
                }

                continue;
            }

            if ( c == '/' && source.AsSpan( i ).StartsWith( CommentStart ) )
            {
                var end = source.IndexOf( CommentEnd, i + CommentStart.Length, StringComparison.Ordinal );
                if ( end < 0 || end + CommentEnd.Length > caret )
                    return null;
                i = end + CommentEnd.Length - 1;
                continue;
            }

            switch ( c )
            {
                case '"' or '\'':
                    quote = c;
                    break;
                case '(':
                    functions.Push( FunctionNameStart( source, i, statement ) );
                    break;
                case ')' when functions.Count > 0:
                    functions.Pop();
                    break;
                case '{':
                    blocks.Push( declarations );
                    declarations = !CssVocabulary.GroupsRules( source.AsSpan( statement, i - statement ) );
                    statement = i + 1;
                    functions.Clear();
                    break;
                case '}':
                    declarations = blocks.Count > 0 ? blocks.Pop() : declarationsOnly;
                    statement = i + 1;
                    functions.Clear();
                    break;
                case ';':
                    statement = i + 1;
                    functions.Clear();
                    break;
            }
        }

        return new( declarations, statement, functions.Count > 0 ? functions.Peek() : - 1, quote );
    }

    private static int FunctionNameStart( string source, int parenthesis, int statement )
    {
        var start = parenthesis;
        while ( start > statement && NameCharacter( source[ start - 1 ] ) )
        {
            start --;
        }

        return start;
    }

    /// <summary>Classes after a dot, IDs after a hash, at-rules after an at sign, otherwise the profile's element names.</summary>
    private static SourceCompletionResult? SuggestSelector( SourceCompletionCatalog catalog, string source, int word, int wordEnd, string prefix )
    {
        var lead = word > 0 ? source[ word - 1 ] : '\0';
        return lead switch
        {
            '@' => SourceCompletion.Result( word - 1, wordEnd, SourceEditingText.CompletionCssAtRule, "@" + prefix, CssVocabulary.AtRules, SourceEditingText.CompletionCssAtRuleHelp ),
            '.' => SourceCompletion.Result( word, wordEnd, SourceEditingText.CompletionCssSelector, prefix, catalog.Classes, SourceEditingText.CompletionClassHelp ),
            '#' => SourceCompletion.Result( word, wordEnd, SourceEditingText.CompletionCssSelector, prefix, catalog.Targets.Select( target => target.Id ), SourceEditingText.CompletionCssIdHelp ),
            ':' => null,
            _ => SourceCompletion.Result( word, wordEnd, SourceEditingText.CompletionCssSelector, prefix, catalog.Elements, SourceEditingText.CompletionCssElementHelp )
        };
    }

    /// <summary>Local resources relative to the stylesheet, replacing what is typed inside <c>url(</c> up to its quote or parenthesis.</summary>
    private static SourceCompletionResult SuggestResource( SourceCompletionCatalog catalog, string source, string path, Position position, int caret )
    {
        var start = position.FunctionStart + CssRules.UrlFunction.Length;
        while ( start < caret && ( char.IsWhiteSpace( source[ start ] ) || source[ start ] is '"' or '\'' ) )
        {
            start ++;
        }

        var end = caret;
        while ( end < source.Length && source[ end ] is not ( ')' or '"' or '\'' or '\n' or '\r' ) )
        {
            end ++;
        }

        var targets = catalog.Paths
            .Where( target => target != path )
            .Select( target => SourceNavigation.Relative( path, target ) );
        return SourceCompletion.Result( start, end, SourceEditingText.CompletionCssResource, source[ start .. caret ], targets, SourceEditingText.CompletionPathHelp );
    }

    /// <summary>Custom properties declared in the book's stylesheets or in the text being edited.</summary>
    private static IEnumerable<string> CustomProperties( SourceCompletionCatalog catalog, string source ) => catalog.Styles
        .Append( source )
        .SelectMany( style => CustomProperty().Matches( style ) )
        .Select( match => match.Value );

    private static bool NameCharacter( char c ) => char.IsLetterOrDigit( c ) || c is '_' or '-';
}
