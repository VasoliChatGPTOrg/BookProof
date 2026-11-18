using System.Xml.Linq;
using System.Xml;
using TextEditor = AvaloniaEdit.TextEditor;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;

namespace BookProof.App.Editing;

internal enum SourceGrammar
{
    PlainText, Xml, Css
}

/// <summary>Reuse the editor's bundled grammars with immutable, theme-specific token colors.</summary>
internal static class SourceSyntax
{
    private static readonly Dictionary<string, IHighlightingDefinition> Cache = [];
    internal static readonly string[] Roles = [ "Text", "Comment", "Keyword", "Tag", "Attribute", "String", "Entity", "Error", "Punctuation" ];

    internal static SourceGrammar GrammarFor( BookResource resource ) => resource.Group == ResourceGroup.Styles ? SourceGrammar.Css :
        resource.IsContent || resource.MediaType.EndsWith( "xml", StringComparison.OrdinalIgnoreCase ) ? SourceGrammar.Xml : SourceGrammar.PlainText;

    internal static IHighlightingDefinition Get( SourceGrammar language, IReadOnlyDictionary<string, Color> palette )
    {
        var key = language + ":" + string.Join( ";", palette.OrderBy( item => item.Key, StringComparer.Ordinal ).Select( item => item.Key + "=" + item.Value ) );
        lock ( Cache )
        {
            if ( Cache.TryGetValue( key, out var cached ) )
                return cached;
            var resource = language switch
            {
                SourceGrammar.Xml => "XML-Mode",
                SourceGrammar.Css => "CSS-Mode",
                _ => throw new ArgumentOutOfRangeException( nameof( language ) )
            };
            using var stream = typeof( TextEditor ).Assembly.GetManifestResourceStream( "AvaloniaEdit.Highlighting.Resources." + resource + ".xshd" ) ?? throw new InvalidDataException( UiText.Format( UiText.BundledSourceGrammarIsMissing, language.ToString().ToUpperInvariant() ) );
            var document = XDocument.Load( stream, LoadOptions.PreserveWhitespace );
            XNamespace ns = "http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008";
            foreach ( var color in document.Root!.Elements( ns + "Color" ) )
            {
                var role = ( string? ) color.Attribute( "name" ) switch
                {
                    "Comment" => "Comment",
                    "CData" or "AttributeValue" or "String" => "String",
                    "DocType" or "XmlDeclaration" or "Value" => "Keyword",
                    "XmlTag" or "Selector" => "Tag",
                    "AttributeName" or "Property" => "Attribute",
                    "Entity" or "Class" => "Entity",
                    "BrokenEntity" => "Error",
                    "CurlyBraces" or "Colon" => "Punctuation",
                    _ => "Text"
                };
                color.SetAttributeValue( "foreground", palette[ role ].ToString() );
            }
            // The grammar loader needs a tokenizing reader when the document retains whitespace nodes.
            using var reader = XmlReader.Create( new StringReader( document.ToString( SaveOptions.DisableFormatting ) ), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null
            } );
            return Cache[ key ] = HighlightingLoader.Load( reader, HighlightingManager.Instance );
        }
    }
}
