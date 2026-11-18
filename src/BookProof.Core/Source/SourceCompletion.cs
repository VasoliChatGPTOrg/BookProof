using System.Collections;
using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;
using System.Xml;
using AngleSharp.Html.Parser;

namespace BookProof.Core;

public sealed record CompletionTarget( string Path, string Id );

public sealed record SourceCompletionCatalog( string[] Elements, string[] Attributes, string[] Classes, string[] Paths, CompletionTarget[] Targets, string[] Styles )
{
    public static SourceCompletionCatalog Capture( Book book, ValidationProfile profile, string path )
    {
        profile.ValidateConfiguration();
        var documents = book.AllDocuments.Where( d => d.Path != path ).ToArray();
        return new( profile.AllowedElements.ToArray(),
            profile.AllowedAttributes.ToArray(),
            profile.AllowedClasses.Concat( documents.SelectMany( d => d.Dom.All ).SelectMany( e => e.ClassList ) ).Distinct( StringComparer.Ordinal ).ToArray(),
            book.Resources.Keys.ToArray(),
            documents.SelectMany( d => d.Dom.All.Where( e => !string.IsNullOrEmpty( e.Id ) ).Select( e => new CompletionTarget( d.Path, e.Id! ) ) ).ToArray(),
            book.GetResourceCatalog().Where( r => r.Group == ResourceGroup.Styles ).Select( r => Book.Decode( book.Resources[ r.Path ] ) ).Concat( documents.SelectMany( d => d.Dom.All ).Where( e => e.LocalName == "style" ).Select( e => e.TextContent ) ).ToArray() );
    }
}

public sealed record SourceCompletionEntry( string Text, string Description );

public sealed record SourceCompletionResult( int Start, int End, string Context, IReadOnlyList<SourceCompletionEntry> Entries, int Total );

/// <summary>Explicit local name/value suggestions. Insertion never applies a draft or repairs unrelated XML.</summary>
public static class SourceCompletion
{
    private const int MaximumSuggestions = 200;
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds( 2 );
    private static readonly Regex Name = new( @"^/?(?<name>[\p{L}_][\p{L}\p{N}_.:\-]*)", RegexOptions.CultureInvariant, MatchTimeout );
    private static readonly Regex ClassSelector = new( @"\.([\p{L}_\-][\p{L}\p{N}_\-]*)", RegexOptions.CultureInvariant, MatchTimeout );

    private sealed record Scope( string Name, Dictionary<string, string> Namespaces );

    private const string Xhtml = "http://www.w3.org/1999/xhtml";
    private static readonly HashSet<string> Restricted = new( new[]
    {
        "html",
        "head",
        "body",
        "title",
        "meta",
        "link",
        "style",
        "li",
        "dt",
        "dd",
        "caption",
        "colgroup",
        "col",
        "thead",
        "tbody",
        "tfoot",
        "tr",
        "td",
        "th"
    },
        StringComparer.Ordinal );

    public static SourceCompletionResult? Suggest( SourceCompletionCatalog catalog, string source, string path, int caret )
    {
        if ( caret < 0 || caret > source.Length || caret > 0 && caret < source.Length && char.IsHighSurrogate( source[ caret - 1 ] ) && char.IsLowSurrogate( source[ caret ] ) )
            return null;
        var stack = new List<Scope>();
        var start = - 1;
        for ( var i = 0; i < caret; )
        {
            if ( source[ i ] != '<' )
            {
                i ++;
                continue;
            }
            var opaque = source.AsSpan( i ).StartsWith( "<!" ) || source.AsSpan( i ).StartsWith( "<?" );
            int end;
            try
            {
                end = SourceFormatting.TagEnd( source, i );
            }
            catch ( InvalidDataException )
            {
                end = source.Length + 1;
            }
            if ( end <= i )
                return null;
            if ( caret < end || end > source.Length )
            {
                if ( opaque )
                    return null;
                start = i;
                break;
            }
            if ( !opaque )
            {
                var raw = source[ ( i + 1 ) .. end ];
                var match = Name.Match( raw );
                if ( !match.Success )
                    return null;
                var name = match.Groups[ "name" ].Value;
                if ( raw.StartsWith( '/' ) )
                {
                    if ( stack.Count == 0 || stack[ ^ 1 ].Name != name )
                        return null;
                    stack.RemoveAt( stack.Count - 1 );
                }
                else if ( !raw.TrimEnd().EndsWith( "/>", StringComparison.Ordinal ) )
                {
                    stack.Add( new( name, Namespaces( raw, stack.LastOrDefault()?.Namespaces ) ) );
                }
            }
            i = end;
        }
        if ( start < 0 )
            return null;
        var fragment = source[ ( start + 1 ) .. caret ];
        var closing = fragment.StartsWith( '/' );
        var nameStart = start + 1 + ( closing ? 1 : 0 );
        var nameEnd = nameStart;
        while ( nameEnd < source.Length && NameCharacter( source[ nameEnd ] ) )
        {
            nameEnd ++;
        }

        if ( caret <= nameEnd )
        {
            var prefix = source[ nameStart .. caret ];
            var namespaces = Namespaces( fragment, stack.LastOrDefault()?.Namespaces );
            IEnumerable<string> names;
            if ( closing )
            {
                names = stack.TakeLast( 1 ).Select( s => s.Name );
            }
            else
            {
                var parent = stack.LastOrDefault()?.Name.Split( ':' ).Last();
                if ( stack.LastOrDefault() is { } owner && Namespace( owner.Name, owner.Namespaces ) != Xhtml )
                    return null;
                names = catalog.Elements.Where( n => !n.Contains( ':' ) && ValidName( n ) ).Where( n => ChildAllowed( parent, n ) ).Where( n => n is not ( "script" or "iframe" or "object" or "embed" ) );
                var alias = prefix.Contains( ':' ) ? prefix[ .. ( prefix.IndexOf( ':' ) + 1 ) ] : namespaces.GetValueOrDefault( "" ) == Xhtml || stack.Count == 0 ? "" : namespaces.FirstOrDefault( n => n.Value == Xhtml ).Key is { } key ? key + ":" : "";
                if ( alias.Length > 0 && namespaces.GetValueOrDefault( alias[ .. ^ 1 ] ) != Xhtml )
                    return null;
                names = names.Select( n => alias + n );
            }
            return Result( nameStart, nameEnd, closing ? "Closing tag" : "Element name", prefix, names, "XHTML tag name; complete the remaining tag syntax explicitly" );
        }
        if ( closing )
            return null;
        var activeNamespaces = Namespaces( fragment, stack.LastOrDefault()?.Namespaces );
        if ( stack.Count > 0 && Namespace( source[ nameStart .. nameEnd ], activeNamespaces ) != Xhtml )
            return null;
        var quote = '\0';
        var valueStart = - 1;
        var attribute = "";
        var scan = nameEnd;
        while ( scan < caret )
        {
            var c = source[ scan ];
            if ( quote != '\0' )
            {
                if ( c == quote )
                {
                    quote = '\0';
                }

                scan ++;
                continue;
            }
            if ( c is '\'' or '"' )
            {
                var before = source[ nameEnd .. scan ];
                var match = Regex.Match( before, @"(?<name>[\p{L}_][\p{L}\p{N}_.:\-]*)\s*=\s*$", RegexOptions.CultureInvariant, MatchTimeout );
                if ( !match.Success )
                    return null;
                attribute = match.Groups[ "name" ].Value;
                quote = c;
                valueStart = scan + 1;
            }
            scan ++;
        }
        if ( quote != '\0' )
        {
            var list = attribute is "class" or "aria-labelledby" or "aria-describedby";
            var replaceStart = valueStart;
            if ( list )
            {
                for ( var i = valueStart; i < caret; i ++ )
                {
                    if ( XmlSpace( source[ i ] ) )
                    {
                        replaceStart = i + 1;
                    }
                }
            }

            var replaceEnd = caret;
            while ( replaceEnd < source.Length && source[ replaceEnd ] != quote && ( !list || !XmlSpace( source[ replaceEnd ] ) ) )
            {
                replaceEnd ++;
            }

            using var active = new HtmlParser( new HtmlParserOptions
            {
                IsKeepingSourceReferences = true
            } ).ParseDocument( source );
            var elements = active.All.ToArray();
            IEnumerable<string> values;
            string detail;
            switch ( attribute )
            {
                case "class":
                    values = catalog.Classes.Concat( elements.SelectMany( e => e.ClassList.Where( c => e.SourceReference?.Position.Index != start || c != System.Net.WebUtility.HtmlDecode( source[ replaceStart .. replaceEnd ] ) ) ) ).Concat( StyleClasses( catalog.Styles.Concat( elements.Where( e => e.LocalName == "style" ).Select( e => e.TextContent ) ) ) );
                    detail = "Class from the active profile, book or stylesheet";
                    break;
                case "href":
                case "src":
                    values = catalog.Paths.Select( target => Relative( path, target ) );
                    if ( attribute == "href" )
                    {
                        values = values.Concat( catalog.Targets.Concat( elements.Where( e => !string.IsNullOrEmpty( e.Id ) ).Select( e => new CompletionTarget( path, e.Id! ) ) ).Select( t => ( t.Path == path ? "" : Relative( path, t.Path ) ) + "#" + Uri.EscapeDataString( t.Id ) ) );
                    }

                    detail = "Local EPUB resource or fragment target";
                    break;
                case "aria-labelledby":
                case "aria-describedby":
                    values = elements.Where( e => !string.IsNullOrEmpty( e.Id ) ).Select( e => e.Id! );
                    detail = "ID in the current resource";
                    break;
                case "id":
                    var used = elements.Where( e => !string.IsNullOrEmpty( e.Id ) ).Select( e => e.Id! ).ToHashSet( StringComparer.Ordinal );
                    var typed = source[ valueStart .. caret ];
                    var seed = ValidName( typed ) && !typed.Contains( ':' ) ? typed : "item";
                    values = Enumerable.Range( 1, 20 ).Select( i => i == 1 ? seed : seed + "-" + i ).Where( id => !used.Contains( id ) );
                    detail = "Unused ID in the current resource";
                    break;
                default:
                    return null;
            }
            return Result( replaceStart, replaceEnd, attribute + " value", source[ replaceStart .. caret ], values.Select( Escape ), detail );
        }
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

        var existing = Regex.Matches( source[ nameEnd .. word ], @"(?:^|\s)([\p{L}_][\p{L}\p{N}_.:\-]*)\s*=\s*(?:""[^""]*""|'[^']*')", RegexOptions.CultureInvariant, MatchTimeout ).Select( m => m.Groups[ 1 ].Value ).ToHashSet( StringComparer.Ordinal );
        return Result( word,
            wordEnd,
            "Attribute name",
            source[ word .. caret ],
            catalog.Attributes.Where( ValidName ).Where( a => !existing.Contains( a ) && !a.StartsWith( "on", StringComparison.OrdinalIgnoreCase ) && ( !a.Contains( ':' ) || a.StartsWith( "xmlns:", StringComparison.Ordinal ) || a.StartsWith( "xml:", StringComparison.Ordinal ) || activeNamespaces.ContainsKey( a[ .. a.IndexOf( ':' ) ] ) ) ),
            "Attribute allowed by the active profile; enter its value explicitly" );
    }

    private static IEnumerable<string> StyleClasses( IEnumerable<string> sources )
    {
        foreach ( var source in sources )
        {
            foreach ( var name in Rules( new CssParser().ParseStyleSheet( source ).Rules ) )
            {
                yield return name;
            }
        }

        static IEnumerable<string> Rules( IEnumerable rules )
        {
            foreach ( var item in rules )
            {
                if ( item is ICssStyleRule rule && !rule.SelectorText.Contains( '\\' ) )
                {
                    var selector = Regex.Replace( rule.SelectorText, @"""[^""]*""|'[^']*'", "", RegexOptions.CultureInvariant, MatchTimeout );
                    foreach ( Match match in ClassSelector.Matches( selector ) )
                    {
                        yield return match.Groups[ 1 ].Value;
                    }
                }
                if ( item?.GetType().GetProperty( "Rules" )?.GetValue( item ) is IEnumerable nested )
                {
                    foreach ( var name in Rules( nested ) )
                    {
                        yield return name;
                    }
                }
            }
        }
    }

    private static SourceCompletionResult Result( int start, int end, string context, string prefix, IEnumerable<string> values, string detail )
    {
        var matches = values.Where( v => v.StartsWith( prefix, StringComparison.OrdinalIgnoreCase ) ).Distinct( StringComparer.Ordinal ).OrderBy( v => v, StringComparer.Ordinal ).ToArray();
        return new( start, end, context, matches.Take( MaximumSuggestions ).Select( v => new SourceCompletionEntry( v, detail ) ).ToArray(), matches.Length );
    }

    private static bool ChildAllowed( string? parent, string tag ) => parent switch
    {
        null => tag == "html",
        "html" => tag is "head" or "body",
        "head" => tag is "title" or "meta" or "link" or "style",
        "ul" or "ol" => tag == "li",
        "dl" => tag is "dt" or "dd",
        "table" => tag is "caption" or "colgroup" or "thead" or "tbody" or "tfoot" or "tr",
        "thead" or "tbody" or "tfoot" => tag == "tr",
        "tr" => tag is "th" or "td",
        "colgroup" => tag == "col",
        "style" or "script" or "title" or "textarea" => false,
        "a" => SourceStructure.IsPhrasing( tag ) && tag != "a",
        _ when SourceStructure.IsPhrasing( parent ) || SourceStructure.ParagraphTags.Contains( parent ) => SourceStructure.IsPhrasing( tag ),
        _ => !Restricted.Contains( tag )
    };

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

    private static Dictionary<string, string> Namespaces( string tag, Dictionary<string, string>? inherited )
    {
        var result = inherited is null ? new Dictionary<string, string>( StringComparer.Ordinal )
        {
            {
                "xml",
                "http://www.w3.org/XML/1998/namespace"
            }
        } : new( inherited, StringComparer.Ordinal );
        foreach ( Match match in Regex.Matches( tag, @"(?:^|\s)xmlns(?::(?<prefix>[\p{L}_][\p{L}\p{N}_.\-]*))?\s*=\s*(?:""(?<value>[^""]*)""|'(?<value>[^']*)')", RegexOptions.CultureInvariant, MatchTimeout ) )
        {
            result[ match.Groups[ "prefix" ].Value ] = System.Net.WebUtility.HtmlDecode( match.Groups[ "value" ].Value );
        }

        return result;
    }

    private static string? Namespace( string name, Dictionary<string, string> namespaces ) => namespaces.GetValueOrDefault( name.Contains( ':' ) ? name[ .. name.IndexOf( ':' ) ] : "" );

    private static bool NameCharacter( char c ) => char.IsLetterOrDigit( c ) || c is '_' or '-' or '.' or ':';

    private static bool XmlSpace( char c ) => c is ' ' or '\t' or '\r' or '\n';

    private static string Escape( string value ) => value.Replace( "&", "&amp;", StringComparison.Ordinal ).Replace( "\"", "&quot;", StringComparison.Ordinal ).Replace( "'", "&apos;", StringComparison.Ordinal ).Replace( "<", "&lt;", StringComparison.Ordinal ).Replace( ">", "&gt;", StringComparison.Ordinal );

    private static string Relative( string from, string to )
    {
        static Uri Resource( string path ) => new( "https://bookproof.invalid/" + string.Join( '/', path.Split( '/' ).Select( Uri.EscapeDataString ) ) );
        return Resource( from ).MakeRelativeUri( Resource( to ) ).ToString();
    }
}
