using System.Xml;
using System.Xml.Linq;
using AvaloniaEdit.Highlighting;
using AvaloniaEdit.Highlighting.Xshd;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Reuse the editor's bundled grammars with immutable, theme-specific token colors.</summary>
public static class SourceSyntax
{
    private static readonly Dictionary<string, IHighlightingDefinition> Cache = [];
    public static readonly string[] Roles = [ "Text", "Comment", "Keyword", "Tag", "Attribute", "String", "Entity", "Error", "Punctuation" ];

    public static IHighlightingDefinition Get( SourceGrammar language, IReadOnlyDictionary<string, Color> palette )
    {
        var key = language + ":" + string.Join( ";", palette.OrderBy( item => item.Key, StringComparer.Ordinal ).Select( item => item.Key + "=" + item.Value ) );
        lock ( Cache )
        {
            if ( Cache.TryGetValue( key, out var cached ) )
                return cached;
            var document = ReadGrammar( language == SourceGrammar.Css ? "CSS" : "XML", language );
            var grammar = document.Root!;
            if ( language == SourceGrammar.Css )
            {
                EmbeddedSourceSyntax.ExtendCss( grammar );
            }
            else
            {
                EmbeddedSourceSyntax.ExtendXml( grammar, language == SourceGrammar.Xhtml ? ReadGrammar( "CSS", language ).Root : null );
            }
            foreach ( var color in grammar.Elements( grammar.Name.Namespace + "Color" ) )
            {
                var role = ( string? ) color.Attribute( "name" ) switch
                {
                    "Comment" => "Comment",
                    "CData" or "AttributeValue" or "String" => "String",
                    "DocType" or "XmlDeclaration" or "Value" or "Namespace" => "Keyword",
                    "XmlTag" or "Selector" or "CssFunction" => "Tag",
                    "AttributeName" or "Property" => "Attribute",
                    "Entity" or "Class" or "CssDimension" => "Entity",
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

    private static XDocument ReadGrammar( string name, SourceGrammar language )
    {
        using var stream = typeof( TextEditor ).Assembly.GetManifestResourceStream( $"AvaloniaEdit.Highlighting.Resources.{name}-Mode.xshd" )
            ?? throw new InvalidDataException( ControlsText.Format( SourceEditingText.BundledSourceGrammarIsMissing, language.ToString().ToUpperInvariant() ) );
        return XDocument.Load( stream, LoadOptions.PreserveWhitespace );
    }
}
