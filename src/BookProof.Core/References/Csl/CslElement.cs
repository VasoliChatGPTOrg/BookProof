using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Vipl.BookProof.Core;

/// <summary>
/// One element of a style or locale as read: its CSL local name (or the expanded name of an element in another namespace), its
/// attributes by local name, its children and direct text, and the line it starts on for findings.
/// </summary>
internal sealed record CslElement( string Name, ImmutableDictionary<string, string> Attributes, ImmutableArray<CslElement> Children, string Text, int Line )
{
    internal string? this[ string attribute ] => Attributes.GetValueOrDefault( attribute );

    internal bool IsTrue( string attribute ) => this[ attribute ] == "true";

    internal CslElement? Child( string name ) => Children.FirstOrDefault( child => child.Name == name );

    internal IEnumerable<CslElement> ChildrenNamed( string name ) => Children.Where( child => child.Name == name );

    /// <summary>The space-separated values of an attribute, or none when it is absent.</summary>
    internal string[] List( string attribute ) =>
        this[ attribute ]?.Split( ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries ) ?? [];

    internal int? Integer( string attribute ) =>
        int.TryParse( this[ attribute ], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var value ) ? value : null;

    internal IEnumerable<CslElement> DescendantsAndSelf()
    {
        var pending = new Stack<CslElement>();
        pending.Push( this );
        while ( pending.TryPop( out var element ) )
        {
            yield return element;
            for ( var index = element.Children.Length - 1; index >= 0; index -- )
            {
                pending.Push( element.Children[ index ] );
            }
        }
    }
}

/// <summary>
/// Reads style and locale XML without a document type definition, external entity, resolver or network access, within the size,
/// element and depth limits of <see cref="CslLimits"/>.
/// </summary>
internal static class CslXml
{
    private static readonly UTF8Encoding StrictUtf8 = new( false, true );
    private static readonly byte[] Utf8Bom = [ 0xef, 0xbb, 0xbf ];

    internal static string Decode( ReadOnlyMemory<byte> bytes, int maximumCharacters, string tooLarge, string malformed )
    {
        var span = bytes.Span;
        if ( span.StartsWith( Utf8Bom ) )
        {
            span = span[ Utf8Bom.Length .. ];
        }
        if ( span.Length > maximumCharacters * 3L )
        {
            throw new InvalidDataException( tooLarge );
        }
        try
        {
            return StrictUtf8.GetString( span );
        }
        catch ( DecoderFallbackException error )
        {
            throw new InvalidDataException( malformed, error );
        }
    }

    internal static CslElement Read( string xml, string rootName, int maximumCharacters, string tooLarge, string malformed, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        if ( xml.Length > maximumCharacters )
        {
            throw new InvalidDataException( tooLarge );
        }
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = maximumCharacters,
            IgnoreComments = true,
            IgnoreProcessingInstructions = true,
            IgnoreWhitespace = true
        };
        XDocument document;
        try
        {
            using var reader = XmlReader.Create( new StringReader( xml ), settings );
            document = XDocument.Load( reader, LoadOptions.SetLineInfo );
        }
        catch ( XmlException error )
        {
            throw new InvalidDataException( malformed, error );
        }

        if ( document.Root is not { } root || root.Name != XName.Get( rootName, CslVocabulary.Namespace ) )
        {
            throw new InvalidDataException( malformed );
        }
        var elements = 0;
        return Convert( root, 1, ref elements, malformed, ct );
    }

    private static CslElement Convert( XElement element, int depth, ref int elements, string malformed, CancellationToken ct )
    {
        elements ++;
        if ( depth > CslLimits.MaximumElementDepth || elements > CslLimits.MaximumElements )
        {
            throw new InvalidDataException( ErrorText.Format( ErrorText.CslDocumentTooComplex, CslLimits.MaximumElements, CslLimits.MaximumElementDepth ) );
        }
        if ( elements % 1024 == 0 )
        {
            ct.ThrowIfCancellationRequested();
        }

        var attributes = ImmutableDictionary.CreateBuilder<string, string>( StringComparer.Ordinal );
        foreach ( var attribute in element.Attributes() )
        {
            if ( attribute.IsNamespaceDeclaration )
                continue;
            if ( !attributes.TryAdd( attribute.Name.LocalName, attribute.Value ) )
            {
                throw new InvalidDataException( malformed );
            }
        }

        var children = ImmutableArray.CreateBuilder<CslElement>();
        foreach ( var child in element.Elements() )
        {
            children.Add( Convert( child, depth + 1, ref elements, malformed, ct ) );
        }

        var name = element.Name.Namespace == CslVocabulary.Namespace ? element.Name.LocalName : element.Name.ToString();
        var text = string.Concat( element.Nodes().OfType<XText>().Select( node => node.Value ) );
        return new( name, attributes.ToImmutable(), children.ToImmutable(), text, ( ( IXmlLineInfo ) element ).LineNumber );
    }
}
