using System.Diagnostics;
using System.Text;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// One element of a document as accepted operations leave it: its name, attribute changes, wrappers and whether its
/// tags or the whole element go away. A dry run and the writing of accepted changes both build an element's result
/// here, in rule order, so they agree. Everything the operations do not touch keeps its exact source text.
/// </summary>
internal sealed class HtmlElementEdit( SourceElement element, string source )
{
    private readonly List<string> _wrappers = [];
    private readonly List<( string Name, string? Value )> _attributes = [];
    private string _name = element.Name;

    internal SourceElement Element { get; } = element;

    /// <summary>Whether the element's tags are gone and its content stays.</summary>
    private bool Unwrapped { get; set; }

    /// <summary>Whether the element is gone with its content.</summary>
    internal bool Removed { get; private set; }

    /// <summary>Whether an operation would change the element as it stands; an operation that would not is no change.</summary>
    internal bool Changes( HtmlElementOperation operation ) => !Removed && !Unwrapped && operation.Kind switch
    {
        HtmlElementOperationKind.Rename => _name != operation.Name,
        HtmlElementOperationKind.SetAttribute => Attribute( operation.Name ) != operation.Value,
        HtmlElementOperationKind.RemoveAttribute => Attribute( operation.Name ) is not null,
        _ => true
    };

    internal void Apply( HtmlElementOperation operation )
    {
        switch ( operation.Kind )
        {
            case HtmlElementOperationKind.Rename:
                _name = operation.Name;
                break;
            case HtmlElementOperationKind.Wrap:
                _wrappers.Add( operation.Name );
                break;
            case HtmlElementOperationKind.Unwrap:
                Unwrapped = true;
                break;
            case HtmlElementOperationKind.Remove:
                Removed = true;
                break;
            case HtmlElementOperationKind.SetAttribute:
                _attributes.Add( ( operation.Name, operation.Value ) );
                break;
            case HtmlElementOperationKind.RemoveAttribute:
                _attributes.Add( ( operation.Name, null ) );
                break;
            default:
                throw new UnreachableException();
        }
    }

    /// <summary>The value an attribute has now, or null when the element does not carry it.</summary>
    internal string? Attribute( string name )
    {
        var edit = _attributes.FindLastIndex( attribute => attribute.Name == name );
        return edit >= 0 ? _attributes[ edit ].Value : Element.Attributes.FirstOrDefault( attribute => attribute.Name == name )?.Value;
    }

    /// <summary>What stands where the start tag stood: the wrappers, outermost first, and the start tag unless the element is unwrapped.</summary>
    internal string Open() => Removed ? "" : string.Concat( Enumerable.Reverse( _wrappers ).Select( wrapper => "<" + wrapper + ">" ) ) + ( Unwrapped ? "" : StartTag() );

    /// <summary>What stands where the end tag stood, or after an empty element: the end tag unless unwrapped, and the wrappers' end tags.</summary>
    private string Close() => Removed ? "" : ( Unwrapped || Element.Empty ? "" : "</" + _name + ">" ) + string.Concat( _wrappers.Select( wrapper => "</" + wrapper + ">" ) );

    /// <summary>The source replacements that leave the element as it stands now; none when nothing changed.</summary>
    internal IEnumerable<( int Start, int Length, string Text )> Replacements()
    {
        if ( Removed || Element.Empty )
        {
            yield return ( Element.Start, Element.End - Element.Start, Open() + Close() );
            yield break;
        }

        yield return ( Element.Start, Element.OpenEnd - Element.Start, Open() );
        yield return ( Element.CloseStart, Element.End - Element.CloseStart, Close() );
    }

    /// <summary>The start tag with its name and attributes as changed; an untouched attribute keeps its text, quotes and spacing.</summary>
    private string StartTag()
    {
        var tag = new StringBuilder( source, Element.Start, Element.OpenEnd - Element.Start, Element.OpenEnd - Element.Start + 32 );
        var added = new StringBuilder();
        var edits = new List<( int Start, int Length, string Text )>();
        foreach ( var name in _attributes.Select( attribute => attribute.Name ).Distinct( StringComparer.Ordinal ) )
        {
            var value = Attribute( name );
            if ( Element.Attributes.FirstOrDefault( attribute => attribute.Name == name ) is not { } existing )
            {
                added.Append( value is null ? "" : " " + name + "=\"" + XmlSyntax.EscapeQuoted( value, '"' ) + "\"" );
            }
            else if ( value is null )
            {
                var gap = existing.Start;
                while ( char.IsWhiteSpace( source[ gap - 1 ] ) )
                {
                    gap --;
                }

                edits.Add( ( gap, existing.End - gap, "" ) );
            }
            else if ( value != existing.Value )
            {
                edits.Add( ( existing.ValueStart, existing.ValueLength, XmlSyntax.EscapeQuoted( value, source[ existing.ValueStart - 1 ] ) ) );
            }
        }

        var last = Element.Attributes.Length > 0 ? Element.Attributes.Max( attribute => attribute.End ) : Element.NameStart + Element.Name.Length;
        edits.Add( ( last, 0, added.ToString() ) );
        edits.Add( ( Element.NameStart, Element.Name.Length, _name ) );
        foreach ( var edit in edits.OrderByDescending( edit => edit.Start ).ThenByDescending( edit => edit.Length ) )
        {
            tag.Remove( edit.Start - Element.Start, edit.Length ).Insert( edit.Start - Element.Start, edit.Text );
        }

        return tag.ToString();
    }
}
