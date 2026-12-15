using System.Net;
using System.Text.RegularExpressions;
using static Vipl.BookProof.SourceEditing.SourceCompletion;

namespace Vipl.BookProof.SourceEditing;

/// <summary>
/// Completion inside the XML vocabularies of an EPUB other than XHTML: the package document, the NCX, SVG and MathML,
/// and the <c>epub:type</c> terms of a content document. Names come from <see cref="XmlVocabulary"/>, references from
/// the book and the draft being edited.
/// </summary>
internal static partial class VocabularyCompletion
{
    private const string TypeAttribute = "type";

    [ GeneratedRegex( """<(?:[\p{L}_][\p{L}\p{N}_.\-]*:)?item\s[^<>]*?\bid\s*=\s*(?:"(?<id>[^"]*)"|'(?<id>[^']*)')""", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: MatchTimeoutMilliseconds ) ]
    private static partial Regex ManifestItemId();


    /// <summary>
    /// The vocabulary <paramref name="element"/> belongs to by its namespace; an undeclared root element takes the
    /// vocabulary of the resource's file name when it is that vocabulary's root.
    /// </summary>
    internal static XmlVocabulary? VocabularyOf( string element, Dictionary<string, string> namespaces, string path, bool root )
    {
        var declared = Namespace( element, namespaces );
        if ( declared is not null || !root )
            return XmlVocabulary.For( declared );
        return XmlVocabulary.ForPath( path ) is { } rooted && rooted.Root == element ? rooted : null;
    }

    /// <summary>The elements the vocabulary of <paramref name="owner"/> allows inside it, written with the prefixes in scope.</summary>
    internal static SourceCompletionResult? SuggestChild( Scope owner, Dictionary<string, string> namespaces, string prefix, OpenTag tag )
    {
        if ( XmlVocabulary.For( Namespace( owner.Name, owner.Namespaces ) ) is not { } vocabulary )
            return null;
        var local = LocalName( owner.Name );
        var names = Qualified( vocabulary.Namespace, vocabulary.ChildrenOf( local ), namespaces );
        if ( vocabulary.Elements.GetValueOrDefault( local )?.ForeignNamespace is { } foreignNamespace && XmlVocabulary.For( foreignNamespace ) is { } foreign )
        {
            names = names.Concat( Qualified( foreign.Namespace, foreign.Elements.Keys, namespaces ) );
        }

        return Result( tag.NameStart, tag.NameEnd, SourceEditingText.CompletionElementName, prefix, names, SourceEditingText.CompletionVocabularyElementHelp );
    }

    /// <summary>The attribute names of the tag's element, or the values of the attribute whose quotes hold the caret.</summary>
    internal static SourceCompletionResult? SuggestAttribute( SourceCompletionCatalog catalog, XmlVocabulary vocabulary, string source, string path, int caret, OpenTag tag, QuotedValue? quoted )
    {
        var rules = vocabulary.AttributesOf( LocalName( source[ tag.NameStart .. tag.NameEnd ] ) );
        if ( quoted is null )
        {
            if ( AttributeWord( source, caret, tag.NameEnd ) is not var ( word, wordEnd, existing ) )
                return null;
            var names = rules
                .Select( rule => rule.Name )
                .Where( name => !existing.Contains( name ) );
            return Result( word, wordEnd, SourceEditingText.CompletionAttributeName, source[ word .. caret ], names, SourceEditingText.CompletionVocabularyAttributeHelp );
        }

        if ( rules.FirstOrDefault( rule => rule.Name == quoted.Attribute ) is not { } attribute )
            return null;
        var ( values, detail ) = attribute.Source switch
        {
            XmlValueSource.ManifestIds => ( ManifestIds( source ), SourceEditingText.CompletionIdHelp ),
            XmlValueSource.Resources => ( catalog.Paths.Where( target => target != path ).Select( target => SourceNavigation.Relative( path, target ) ), SourceEditingText.CompletionPathHelp ),
            XmlValueSource.ResourceTargets => ( PathValues( catalog, path, true, [] ), SourceEditingText.CompletionPathHelp ),
            _ => ( attribute.Values, SourceEditingText.CompletionVocabularyValueHelp )
        };
        return SuggestValue( source, caret, quoted, attribute.TokenList, values, detail );
    }

    /// <summary>Whether <paramref name="attribute"/> is the EPUB structural semantics attribute under the prefixes in scope.</summary>
    internal static bool IsEpubType( string attribute, Dictionary<string, string> namespaces ) =>
        attribute.Contains( ':' ) && LocalName( attribute ) == TypeAttribute && Namespace( attribute, namespaces ) == XmlNamespaces.Epub;

    internal static SourceCompletionResult SuggestEpubType( string source, int caret, QuotedValue quoted ) =>
        SuggestValue( source, caret, quoted, true, NavigationVocabulary.StructuralSemantics, SourceEditingText.CompletionVocabularyValueHelp );

    private static SourceCompletionResult SuggestValue( string source, int caret, QuotedValue quoted, bool tokenList, IEnumerable<string> values, string detail )
    {
        var ( start, end ) = ValueRange( source, caret, quoted, tokenList );
        return Result( start, end, ErrorText.Format( SourceEditingText.CompletionAttributeValue, quoted.Attribute ), source[ start .. caret ], values.Select( XmlSyntax.EscapeAttribute ), detail );
    }

    /// <summary>The IDs of the manifest items in the package source as it is being edited.</summary>
    private static IEnumerable<string> ManifestIds( string source ) => ManifestItemId().Matches( source )
        .Select( match => WebUtility.HtmlDecode( match.Groups[ "id" ].Value ) )
        .Where( id => id.Length > 0 );

    /// <summary>Local names written with the prefix bound to their namespace; none when the namespace is not in scope.</summary>
    private static IEnumerable<string> Qualified( string namespaceName, IEnumerable<string> names, Dictionary<string, string> namespaces )
    {
        if ( namespaces.GetValueOrDefault( "" ) == namespaceName )
            return names;
        return namespaces.FirstOrDefault( entry => entry.Value == namespaceName ).Key is { } alias ? names.Select( name => alias + ":" + name ) : [];
    }

    private static string LocalName( string name ) => name[ ( name.IndexOf( ':' ) + 1 ) .. ];
}
