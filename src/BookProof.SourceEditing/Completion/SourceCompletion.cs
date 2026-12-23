using System.Net;
using System.Text.RegularExpressions;
using System.Xml;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.SourceEditing;

public sealed record CompletionTarget( string Path, string Id );

public sealed record SourceCompletionCatalog( string[] Elements, string[] Attributes, string[] Classes, string[] Paths, CompletionTarget[] Targets, string[] Styles, bool Stylesheet = false )
{
    public static SourceCompletionCatalog Capture( Book book, ValidationProfile profile, string path )
    {
        profile.ValidateConfiguration();
        List<string> classes = [ .. profile.AllowedClasses ];
        var seen = classes.ToHashSet( StringComparer.Ordinal );
        List<CompletionTarget> targets = [];
        List<string> embeddedStyles = [];
        foreach ( var document in book.AllDocuments.Where( document => document.Path != path ) )
        {
            foreach ( var element in document.Dom.All )
            {
                foreach ( var name in element.ClassList )
                {
                    if ( seen.Add( name ) )
                    {
                        classes.Add( name );
                    }
                }
                if ( element.Id is { Length: > 0 } id )
                {
                    targets.Add( new( document.Path, id ) );
                }
                if ( element.LocalName == HtmlTags.Style )
                {
                    embeddedStyles.Add( element.TextContent );
                }
            }
        }

        return new( [ .. profile.AllowedElements ],
            [ .. profile.AllowedAttributes ],
            [ .. classes ],
            [ .. book.Resources.Keys ],
            [ .. targets ],
            [
                .. book.GetResourceCatalog()
                    .Where( r => r.Group == ResourceGroup.Styles )
                    .Select( r => Book.Decode( book.Resources[ r.Path ] ) )
                    .Concat( embeddedStyles )
            ],
            IsStylesheet( book, path ) );
    }

    /// <summary>Whether <paramref name="path"/> is a CSS resource of <paramref name="book"/>, completed as a stylesheet rather than XHTML.</summary>
    public static bool IsStylesheet( Book book, string path ) =>
        book.FindResource( path )?.MediaType == EpubFormat.Css || path.EndsWith( EpubFormat.CssExtension, StringComparison.OrdinalIgnoreCase );

    /// <summary>
    /// Whether <paramref name="path"/> is a resource completed by its own format rather than as XHTML: a stylesheet, or
    /// an XML resource such as the package document, the NCX or an SVG image.
    /// </summary>
    public static bool HasOwnVocabulary( Book book, string path ) => IsStylesheet( book, path ) || XmlVocabulary.ForPath( path ) is not null;
}

public sealed record SourceCompletionEntry( string Text, string Description );

public sealed record SourceCompletionResult( int Start, int End, string Context, IReadOnlyList<SourceCompletionEntry> Entries, int Total );

/// <summary>Explicit local name/value suggestions. Insertion never applies a draft or repairs unrelated XML.</summary>
public static partial class SourceCompletion
{
    private const int MaximumSuggestions = 200;
    private const int IdCandidateLimit = 20;
    private const string DefaultIdSeed = "item";
    private const string XmlnsPrefix = "xmlns:";
    private const string XmlPrefix = "xml:";
    /// <summary>The longest a completion pattern may run on a damaged or very long source before it gives up.</summary>
    internal const int MatchTimeoutMilliseconds = 2000;

    [ GeneratedRegex( @"^/?(?<name>[\p{L}_][\p{L}\p{N}_.:\-]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex TagName();

    [ GeneratedRegex( @"\.([\p{L}_\-][\p{L}\p{N}_\-]*)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex ClassSelector();

    [ GeneratedRegex( @"(?<name>[\p{L}_][\p{L}\p{N}_.:\-]*)\s*=\s*$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex AttributeAssignment();

    [ GeneratedRegex( """(?:^|\s)([\p{L}_][\p{L}\p{N}_.:\-]*)\s*=\s*(?:"[^"]*"|'[^']*')""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex ExistingAttribute();

    [ GeneratedRegex( """
        "[^"]*"|'[^']*'
        """, RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex QuotedText();

    [ GeneratedRegex( """(?:^|\s)xmlns(?::(?<prefix>[\p{L}_][\p{L}\p{N}_.\-]*))?\s*=\s*(?:"(?<value>[^"]*)"|'(?<value>[^']*)')""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex NamespaceDeclaration();

    internal sealed record Scope( string Name, Dictionary<string, string> Namespaces );

    /// <summary>The unfinished tag around the caret and the elements open before it.</summary>
    internal sealed record OpenTag( int Start, IReadOnlyList<Scope> Stack, string Fragment, bool Closing, int NameStart, int NameEnd )
    {
        internal Dictionary<string, string>? ParentNamespaces => Stack is [ .., var parent ] ? parent.Namespaces : null;
    }

    internal sealed record QuotedValue( string Attribute, int ValueStart, char Quote );

    /// <summary>How far before the caret typing looks for the tag it is in; a longer tag is completed on request only.</summary>
    public const int TypingLookback = 2048;

    /// <summary>
    /// Whether the character just typed before the end of <paramref name="before"/> starts something worth completing
    /// without being asked: a tag, a closing tag, or an attribute name or value inside an open tag. Prose, comments,
    /// declarations and processing instructions never do. <paramref name="before"/> is the source up to the caret, or
    /// its last <see cref="TypingLookback"/> characters.
    /// </summary>
    public static bool TypingOffersCompletion( ReadOnlySpan<char> before, bool stylesheet = false ) => stylesheet ? CssCompletion.TypingOffersCompletion( before ) : TypingOpensMarkup( before );

    private static bool TypingOpensMarkup( ReadOnlySpan<char> before )
    {
        if ( before.IsEmpty )
            return false;
        if ( Unclosed( before, XmlSyntax.CommentStart, XmlSyntax.CommentEnd ) || Unclosed( before, XmlSyntax.CDataStart, XmlSyntax.CDataEnd ) )
            return false;
        var typed = before[ ^ 1 ];
        var tag = before.LastIndexOf( '<' );
        if ( tag < 0 || before[ tag .. ].Contains( '>' ) )
            return false;
        var inside = before[ tag .. ];
        if ( inside.StartsWith( XmlSyntax.DeclarationStart ) || inside.StartsWith( XmlSyntax.ProcessingInstructionStart ) )
            return false;
        return typed switch
        {
            '<' => true,
            '/' => inside.Length == 2,
            '"' or '\'' => true,
            _ => XmlSpace( typed ) && inside.Length > 2
        };
    }

    /// <summary>Whether the last <paramref name="start"/> in the text has no <paramref name="end"/> after it.</summary>
    private static bool Unclosed( ReadOnlySpan<char> text, string start, string end ) =>
        text.LastIndexOf( start, StringComparison.Ordinal ) is >= 0 and var opened && text[ ( opened + start.Length ) .. ].IndexOf( end, StringComparison.Ordinal ) < 0;

    public static SourceCompletionResult? Suggest( SourceCompletionCatalog catalog, string source, string path, int caret, CancellationToken cancellationToken = default )
    {
        if ( caret < 0 || caret > source.Length || SourceText.SplitsSurrogate( source, caret ) )
            return null;
        if ( catalog.Stylesheet )
            return CssCompletion.Suggest( catalog, source, path, 0, caret, false, cancellationToken );
        if ( StyleElementStart( source, caret ) is { } embedded )
            return CssCompletion.Suggest( catalog, source, path, embedded, caret, false, cancellationToken );
        if ( TagAtCaret( source, caret, cancellationToken ) is not { } tag )
            return null;
        if ( caret <= tag.NameEnd )
            return SuggestElementName( catalog, source, path, caret, tag );
        if ( tag.Closing )
            return null;
        var namespaces = NamespacesInScope( tag.Fragment, tag.ParentNamespaces );
        var element = source[ tag.NameStart .. tag.NameEnd ];
        var vocabulary = VocabularyCompletion.VocabularyOf( element, namespaces, path, tag.Stack.Count == 0 );
        if ( vocabulary is null && tag.Stack.Count > 0 && Namespace( element, namespaces ) != XmlNamespaces.Xhtml )
            return null;
        if ( !TryFindQuotedValue( source, tag.NameEnd, caret, out var quoted ) )
            return null;
        if ( vocabulary is not null )
            return VocabularyCompletion.SuggestAttribute( catalog, vocabulary, source, path, caret, tag, quoted );
        if ( quoted is not null && VocabularyCompletion.IsEpubType( quoted.Attribute, namespaces ) )
            return VocabularyCompletion.SuggestEpubType( source, caret, quoted );
        return quoted is null
            ? SuggestAttributeName( catalog, source, caret, tag.NameEnd, namespaces )
            : SuggestAttributeValue( catalog, source, path, caret, tag.Start, quoted, cancellationToken );
    }

    /// <summary>Where the text of the <c>style</c> element holding the caret starts, or null when the caret is not in one.</summary>
    private static int? StyleElementStart( string source, int caret )
    {
        var before = source.AsSpan( 0, caret );
        var open = before.LastIndexOf( "<" + HtmlTags.Style, StringComparison.OrdinalIgnoreCase );
        if ( open < 0 || before[ open .. ].Contains( "</", StringComparison.Ordinal ) )
            return null;
        var name = open + 1 + HtmlTags.Style.Length;
        if ( name < caret && NameCharacter( source[ name ] ) )
            return null;
        var end = before[ open .. ].IndexOf( '>' );
        return end < 0 || before[ open + end - 1 ] == '/' ? null : open + end + 1;
    }

    /// <summary>Walks complete tags before the caret; null when one is malformed, closes the wrong element or is opaque at the caret.</summary>
    private static OpenTag? TagAtCaret( string source, int caret, CancellationToken cancellationToken )
    {
        var stack = new List<Scope>();
        for ( var i = 0; i < caret; )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ( source[ i ] != '<' )
            {
                i ++;
                continue;
            }
            var opaque = source.AsSpan( i ).StartsWith( XmlSyntax.DeclarationStart ) || source.AsSpan( i ).StartsWith( XmlSyntax.ProcessingInstructionStart );
            var end = TagEnd( source, i );
            if ( end <= i )
                return null;
            if ( caret < end || end > source.Length )
                return opaque ? null : Unfinished( source, caret, i, stack );
            if ( !opaque && !Track( stack, source[ ( i + 1 ) .. end ] ) )
                return null;
            i = end;
        }
        return null;
    }

    /// <summary>The end of a tag, or one past the source when the tag is unterminated.</summary>
    private static int TagEnd( string source, int start )
    {
        try
        {
            return SourceXml.TagEnd( source, start );
        }
        catch ( InvalidDataException )
        {
            return source.Length + 1;
        }
    }

    /// <summary>Applies one complete tag to the open-element stack; false when it is unnamed or closes another element.</summary>
    private static bool Track( List<Scope> stack, string raw )
    {
        var match = TagName().Match( raw );
        if ( !match.Success )
            return false;
        var name = match.Groups[ "name" ].Value;
        if ( raw.StartsWith( '/' ) )
        {
            if ( stack.Count == 0 || stack[ ^ 1 ].Name != name )
                return false;
            stack.RemoveAt( stack.Count - 1 );
        }
        else if ( !raw.TrimEnd().EndsWith( "/>", StringComparison.Ordinal ) )
        {
            stack.Add( new( name, NamespacesInScope( raw, stack is [ .., var enclosing ] ? enclosing.Namespaces : null ) ) );
        }

        return true;
    }

    private static OpenTag Unfinished( string source, int caret, int start, List<Scope> stack )
    {
        var fragment = source[ ( start + 1 ) .. caret ];
        var closing = fragment.StartsWith( '/' );
        var nameStart = start + 1 + ( closing ? 1 : 0 );
        var nameEnd = nameStart;
        while ( nameEnd < source.Length && NameCharacter( source[ nameEnd ] ) )
        {
            nameEnd ++;
        }

        return new( start, stack, fragment, closing, nameStart, nameEnd );
    }

    private static SourceCompletionResult? SuggestElementName( SourceCompletionCatalog catalog, string source, string path, int caret, OpenTag tag )
    {
        var prefix = source[ tag.NameStart .. caret ];
        if ( tag.Closing )
            return Result( tag.NameStart, tag.NameEnd, SourceEditingText.CompletionClosingTag, prefix, tag.Stack.TakeLast( 1 ).Select( scope => scope.Name ), SourceEditingText.CompletionElementHelp );
        var namespaces = NamespacesInScope( tag.Fragment, tag.ParentNamespaces );
        if ( tag.Stack is [ .., var owner ] && Namespace( owner.Name, owner.Namespaces ) != XmlNamespaces.Xhtml )
            return VocabularyCompletion.SuggestChild( owner, namespaces, prefix, tag );
        if ( tag.Stack.Count == 0 && XmlVocabulary.ForPath( path ) is { } rooted )
            return Result( tag.NameStart, tag.NameEnd, SourceEditingText.CompletionElementName, prefix, [ rooted.Root ], SourceEditingText.CompletionVocabularyElementHelp );
        var alias = XhtmlAlias( prefix, namespaces, tag.Stack.Count == 0 );
        if ( alias.Length > 0 && namespaces.GetValueOrDefault( alias[ .. ^ 1 ] ) != XmlNamespaces.Xhtml )
            return null;
        var parent = tag.Stack is [ .., var enclosing ] ? enclosing.Name.Split( ':' )[ ^ 1 ] : null;
        var names = catalog.Elements
            .Where( name => !name.Contains( ':' ) && ValidName( name ) )
            .Where( name => HtmlGrammar.CanCompleteChild( parent, name ) )
            .Where( name => !HtmlGrammar.IsExecutableElement( name ) )
            .Select( name => alias + name );
        return Result( tag.NameStart, tag.NameEnd, SourceEditingText.CompletionElementName, prefix, names, SourceEditingText.CompletionElementHelp );
    }

    /// <summary>The prefix for XHTML element names here: the typed one, none by default or at the root, or the in-scope XHTML alias.</summary>
    private static string XhtmlAlias( string prefix, Dictionary<string, string> namespaces, bool root )
    {
        if ( prefix.Contains( ':' ) )
            return prefix[ .. ( prefix.IndexOf( ':' ) + 1 ) ];
        if ( root || namespaces.GetValueOrDefault( "" ) == XmlNamespaces.Xhtml )
            return "";
        return namespaces.FirstOrDefault( entry => entry.Value == XmlNamespaces.Xhtml ).Key is { } key ? key + ":" : "";
    }

    /// <summary>Finds the quoted value around the caret, if any; false when a quote follows anything but an attribute assignment.</summary>
    private static bool TryFindQuotedValue( string source, int nameEnd, int caret, out QuotedValue? quoted )
    {
        quoted = null;
        for ( var scan = nameEnd; scan < caret; scan ++ )
        {
            var c = source[ scan ];
            if ( quoted is not null )
            {
                if ( c == quoted.Quote )
                {
                    quoted = null;
                }

                continue;
            }
            if ( c is not ( '\'' or '"' ) )
                continue;
            var assignment = AttributeAssignment().Match( source[ nameEnd .. scan ] );
            if ( !assignment.Success )
                return false;
            quoted = new( assignment.Groups[ "name" ].Value, scan + 1, c );
        }
        return true;
    }

    private static SourceCompletionResult? SuggestAttributeValue( SourceCompletionCatalog catalog, string source, string path, int caret, int tagStart, QuotedValue quoted, CancellationToken cancellationToken )
    {
        var attribute = quoted.Attribute;
        if ( attribute == MarkupAttributes.Style )
            return CssCompletion.Suggest( catalog, source, path, quoted.ValueStart, caret, true, cancellationToken );
        if ( attribute is not ( MarkupAttributes.Class or MarkupAttributes.Href or MarkupAttributes.Src or MarkupAttributes.AriaLabelledby or MarkupAttributes.AriaDescribedby or MarkupAttributes.Id ) )
            return null;
        var tokenList = attribute is MarkupAttributes.Class or MarkupAttributes.AriaLabelledby or MarkupAttributes.AriaDescribedby;
        var ( replaceStart, replaceEnd ) = ValueRange( source, caret, quoted, tokenList );
        using var active = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        } ).ParseDocument( source );
        var elements = active.All.ToArray();
        var ( values, detail ) = attribute switch
        {
            MarkupAttributes.Class => ( ClassValues( catalog, elements, tagStart, WebUtility.HtmlDecode( source[ replaceStart .. replaceEnd ] ), cancellationToken ), SourceEditingText.CompletionClassHelp ),
            MarkupAttributes.Href or MarkupAttributes.Src => ( PathValues( catalog, path, attribute == MarkupAttributes.Href, elements ), SourceEditingText.CompletionPathHelp ),
            MarkupAttributes.Id => ( UnusedIds( elements, source[ quoted.ValueStart .. caret ] ), SourceEditingText.CompletionUnusedIdHelp ),
            _ => ( ElementIds( elements ), SourceEditingText.CompletionIdHelp )
        };
        return Result( replaceStart, replaceEnd, ErrorText.Format( SourceEditingText.CompletionAttributeValue, attribute ), source[ replaceStart .. caret ], values.Select( XmlSyntax.EscapeAttribute ), detail );
    }

    /// <summary>The part of a quoted value that a suggestion replaces: the whole value, or the token around the caret in a token list.</summary>
    internal static ( int Start, int End ) ValueRange( string source, int caret, QuotedValue quoted, bool tokenList )
    {
        var start = quoted.ValueStart;
        for ( var i = quoted.ValueStart; tokenList && i < caret; i ++ )
        {
            if ( XmlSpace( source[ i ] ) )
            {
                start = i + 1;
            }
        }

        var end = caret;
        while ( end < source.Length && source[ end ] != quoted.Quote && ( !tokenList || !XmlSpace( source[ end ] ) ) )
        {
            end ++;
        }

        return ( start, end );
    }

    /// <summary>Catalog, document and stylesheet classes, leaving out the class being typed in this tag.</summary>
    private static IEnumerable<string> ClassValues( SourceCompletionCatalog catalog, IElement[] elements, int tagStart, string typed, CancellationToken cancellationToken )
    {
        var documentClasses = elements.SelectMany( element => element.ClassList.Where( name => element.SourceReference?.Position.Index != tagStart || name != typed ) );
        var styleSources = catalog.Styles.Concat( elements.Where( element => element.LocalName == HtmlTags.Style ).Select( element => element.TextContent ) );
        return catalog.Classes
            .Concat( documentClasses )
            .Concat( StyleClasses( styleSources, cancellationToken ) );
    }

    /// <summary>Relative resource paths, and for links also fragment targets in other documents and this one.</summary>
    internal static IEnumerable<string> PathValues( SourceCompletionCatalog catalog, string path, bool withFragments, IElement[] elements )
    {
        var paths = catalog.Paths.Select( target => SourceNavigation.Relative( path, target ) );
        if ( !withFragments )
            return paths;
        var targets = catalog.Targets.Concat( ElementIds( elements ).Select( id => new CompletionTarget( path, id ) ) );
        return paths.Concat( targets.Select( target => ( target.Path == path ? "" : SourceNavigation.Relative( path, target.Path ) ) + "#" + Uri.EscapeDataString( target.Id ) ) );
    }

    private static IEnumerable<string> ElementIds( IElement[] elements ) => elements
        .Where( element => !string.IsNullOrEmpty( element.Id ) )
        .Select( element => element.Id! );

    /// <summary>Numbered IDs from the typed name, or a generic seed, that no element uses yet.</summary>
    private static IEnumerable<string> UnusedIds( IElement[] elements, string typed )
    {
        var used = ElementIds( elements ).ToHashSet( StringComparer.Ordinal );
        var seed = ValidName( typed ) && !typed.Contains( ':' ) ? typed : DefaultIdSeed;
        return Enumerable.Range( 1, IdCandidateLimit )
            .Select( number => number == 1 ? seed : seed + "-" + number )
            .Where( id => !used.Contains( id ) );
    }

    private static SourceCompletionResult? SuggestAttributeName( SourceCompletionCatalog catalog, string source, int caret, int nameEnd, Dictionary<string, string> namespaces )
    {
        if ( AttributeWord( source, caret, nameEnd ) is not var ( word, wordEnd, existing ) )
            return null;
        var names = catalog.Attributes
            .Where( ValidName )
            .Where( name => !existing.Contains( name ) && !HtmlGrammar.IsEventHandlerAttribute( name ) )
            .Where( name => !name.Contains( ':' ) || name.StartsWith( XmlnsPrefix, StringComparison.Ordinal ) || name.StartsWith( XmlPrefix, StringComparison.Ordinal ) || namespaces.ContainsKey( name[ .. name.IndexOf( ':' ) ] ) );
        return Result( word, wordEnd, SourceEditingText.CompletionAttributeName, source[ word .. caret ], names, SourceEditingText.CompletionAttributeHelp );
    }

    /// <summary>
    /// The attribute name being typed at the caret and the attributes the tag already has before it; null when the
    /// caret is not where an attribute name starts.
    /// </summary>
    internal static ( int Start, int End, HashSet<string> Existing )? AttributeWord( string source, int caret, int nameEnd )
    {
        var word = caret;
        while ( word > nameEnd && NameCharacter( source[ word - 1 ] ) )
        {
            word --;
        }

        if ( word == nameEnd || word > 0 && !XmlSpace( source[ word - 1 ] ) )
            return null;
        var wordEnd = caret;
        while ( wordEnd < source.Length && NameCharacter( source[ wordEnd ] ) )
        {
            wordEnd ++;
        }

        return ( word, wordEnd, ExistingAttribute().Matches( source[ nameEnd .. word ] ).Select( match => match.Groups[ 1 ].Value ).ToHashSet( StringComparer.Ordinal ) );
    }

    private static IEnumerable<string> StyleClasses( IEnumerable<string> sources, CancellationToken cancellationToken )
    {
        var parser = new CssParser();
        foreach ( var source in sources )
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach ( var rule in CssRules.Descendants( parser.ParseStyleSheet( source ).Rules, cancellationToken ).OfType<ICssStyleRule>() )
            {
                if ( rule.SelectorText.Contains( '\\' ) )
                    continue;
                var selector = QuotedText().Replace( rule.SelectorText, "" );
                foreach ( Match match in ClassSelector().Matches( selector ) )
                {
                    yield return match.Groups[ 1 ].Value;
                }
            }
        }
    }

    internal static SourceCompletionResult Result( int start, int end, string context, string prefix, IEnumerable<string> values, string detail )
    {
        var matches = values.Where( v => v.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) ).Distinct( StringComparer.Ordinal ).OrderBy( v => v, StringComparer.Ordinal ).ToArray();
        return new( start, end, context, matches.Take( MaximumSuggestions ).Select( v => new SourceCompletionEntry( v, detail ) ).ToArray(), matches.Length );
    }

    private static bool ValidName( string value )
    {
        try
        {
            XmlConvert.VerifyName( value );
            return value.Length > 0;
        }
        catch ( XmlException )
        {
            return false;
        }
    }

    internal static Dictionary<string, string> NamespacesInScope( string tag, Dictionary<string, string>? inherited )
    {
        var result = inherited is null ? new Dictionary<string, string>( StringComparer.Ordinal )
        {
            {
                "xml",
                XmlNamespaces.Xml
            }
        } : new( inherited, StringComparer.Ordinal );
        foreach ( Match match in NamespaceDeclaration().Matches( tag ) )
        {
            result[ match.Groups[ "prefix" ].Value ] = WebUtility.HtmlDecode( match.Groups[ "value" ].Value );
        }

        return result;
    }

    internal static string? Namespace( string name, Dictionary<string, string> namespaces ) => namespaces.GetValueOrDefault( name.Contains( ':' ) ? name[ .. name.IndexOf( ':' ) ] : "" );

    private static bool NameCharacter( char c ) => char.IsLetterOrDigit( c ) || c is '_' or '-' or '.' or ':';

    private static bool XmlSpace( char c ) => c is ' ' or '\t' or '\r' or '\n';
}
