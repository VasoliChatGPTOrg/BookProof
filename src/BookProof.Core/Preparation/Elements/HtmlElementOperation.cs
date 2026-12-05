using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

public enum HtmlElementOperationKind
{
    /// <summary>Gives the element another name and keeps its attributes and content.</summary>
    Rename,

    /// <summary>Puts the element inside a new element.</summary>
    Wrap,

    /// <summary>Takes the element's tags away and keeps its content.</summary>
    Unwrap,

    /// <summary>Takes the element away with its content.</summary>
    Remove,

    SetAttribute,

    RemoveAttribute
}

/// <summary>
/// The one structural operation of an HTML transform rule on each element the rule selects. <see cref="Name"/> is the
/// element name of a Rename or Wrap, or the attribute name of an attribute operation; <see cref="Value"/> is the value a
/// SetAttribute writes.
/// </summary>
public sealed record HtmlElementOperation( HtmlElementOperationKind Kind, string Name = "", string Value = "" );

/// <summary>
/// Reads and writes an element operation as one line of text, the way a rule editor shows it: <c>h2</c> or
/// <c>rename to h2</c>, <c>wrap in div</c>, <c>unwrap</c>, <c>remove</c>, <c>set class=note</c> and <c>unset class</c>.
/// Nothing is evaluated or loaded: an operation that would add a script, an event handler, embedded content or a
/// remote reference is refused.
/// </summary>
public static partial class HtmlElementOperations
{
    /// <summary>The longest attribute value an operation writes.</summary>
    public const int MaximumValueLength = 1024;

    private const string RenameWords = "rename to ", WrapWords = "wrap in ", UnwrapWord = "unwrap", RemoveWord = "remove", SetWord = "set ", UnsetWord = "unset ";

    /// <summary>Words that start an operation; alone they state an unfinished operation, never an element to rename to.</summary>
    private static readonly FrozenSet<string> OperationWords = FrozenSet.Create( StringComparer.OrdinalIgnoreCase,
        RenameWords.Trim(), WrapWords.Trim(), SetWord.Trim(), UnsetWord.Trim(), "rename", "wrap" );

    /// <summary>The prefix of attributes that run script when an event fires.</summary>
    private const string EventHandlerPrefix = "on";

    /// <summary>Elements a rule never creates: they run script, embed or load other content, or belong to the document's frame.</summary>
    private static readonly FrozenSet<string> RefusedElements = FrozenSet.Create( StringComparer.OrdinalIgnoreCase,
        "script", "iframe", "frame", "frameset", "object", "embed", "applet", "base", "link", "meta", "style", "html", "head", "body", "title", "form" );

    /// <summary>Attributes that name a resource; a rule may point them at a local resource only.</summary>
    private static readonly FrozenSet<string> ReferenceAttributes = FrozenSet.Create( StringComparer.OrdinalIgnoreCase,
        "href", "src", "srcset", "data", "poster", "action", "formaction", "xlink:href", "cite", "background" );

    /// <summary>Attributes a rule never writes: namespace declarations change what names mean, and style has its own kind of rule.</summary>
    private static readonly FrozenSet<string> RefusedAttributes = FrozenSet.Create( StringComparer.OrdinalIgnoreCase, "xmlns", MarkupAttributes.Style, "srcdoc" );

    [ GeneratedRegex( "^[a-z][a-z0-9]*$" ) ]
    private static partial Regex ElementName();

    [ GeneratedRegex( @"^(?:[A-Za-z_][A-Za-z0-9_.-]*:)?[A-Za-z_][A-Za-z0-9_.-]*$" ) ]
    private static partial Regex AttributeName();

    /// <summary>A scheme, a protocol-relative reference or a control character: none of them names a resource of the book.</summary>
    [ GeneratedRegex( @"^\s*(?:[A-Za-z][A-Za-z0-9+.-]*:|//)|[\u0000-\u001F]" ) ]
    private static partial Regex RemoteReference();

    /// <summary>Whether a rule may create an element of this name: a lower-case XHTML name that neither runs nor loads anything.</summary>
    public static bool IsElementName( string name ) => ElementName().IsMatch( name ) && !RefusedElements.Contains( name );

    /// <summary>Whether a rule may write or remove an attribute of this name.</summary>
    public static bool IsAttributeName( string name ) => AttributeName().IsMatch( name ) && !RefusedAttributes.Contains( name )
        && !name.StartsWith( EventHandlerPrefix, StringComparison.OrdinalIgnoreCase ) && !name.StartsWith( "xmlns:", StringComparison.OrdinalIgnoreCase );

    /// <summary>Whether an operation names what its kind needs and writes nothing that runs or loads.</summary>
    public static bool IsValid( HtmlElementOperation operation ) => operation is { Name: not null, Value: not null } && Enum.IsDefined( operation.Kind ) && operation.Kind switch
    {
        HtmlElementOperationKind.Rename or HtmlElementOperationKind.Wrap => IsElementName( operation.Name ),
        HtmlElementOperationKind.RemoveAttribute => IsAttributeName( operation.Name ),
        HtmlElementOperationKind.SetAttribute => IsAttributeName( operation.Name ) && operation.Value.Length <= MaximumValueLength
            && !operation.Value.Any( character => char.IsControl( character ) && character is not ( '\t' or '\n' ) )
            && !( ReferenceAttributes.Contains( operation.Name ) && RemoteReference().IsMatch( operation.Value ) ),
        _ => true
    };

    /// <summary>The operation a line of text states, or null when it cannot be read or is not valid.</summary>
    public static HtmlElementOperation? Parse( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        var line = text.Trim();
        HtmlElementOperation? operation = line switch
        {
            UnwrapWord => new( HtmlElementOperationKind.Unwrap ),
            RemoveWord => new( HtmlElementOperationKind.Remove ),
            _ when Tail( line, RenameWords ) is { } renamed => new( HtmlElementOperationKind.Rename, renamed ),
            _ when Tail( line, WrapWords ) is { } wrapper => new( HtmlElementOperationKind.Wrap, wrapper ),
            _ when Tail( line, UnsetWord ) is { } removed => new( HtmlElementOperationKind.RemoveAttribute, removed ),
            _ when Tail( line, SetWord ) is { } assignment => assignment.IndexOf( '=' ) is var equals and > 0
                ? new( HtmlElementOperationKind.SetAttribute, assignment[ .. equals ].Trim(), Unquoted( assignment[ ( equals + 1 ) .. ].Trim() ) )
                : null,
            _ when OperationWords.Contains( line ) => null,
            _ => new( HtmlElementOperationKind.Rename, line )
        };
        return operation is not null && IsValid( operation ) ? operation : null;
    }

    public static string Format( HtmlElementOperation operation )
    {
        ArgumentNullException.ThrowIfNull( operation );
        return operation.Kind switch
        {
            HtmlElementOperationKind.Rename => RenameWords + operation.Name,
            HtmlElementOperationKind.Wrap => WrapWords + operation.Name,
            HtmlElementOperationKind.Unwrap => UnwrapWord,
            HtmlElementOperationKind.Remove => RemoveWord,
            HtmlElementOperationKind.SetAttribute => SetWord + operation.Name + "=\"" + operation.Value + "\"",
            _ => UnsetWord + operation.Name
        };
    }

    /// <summary>What follows a leading word, trimmed, or null when the text does not start with the word.</summary>
    private static string? Tail( string text, string word ) => text.StartsWith( word, StringComparison.OrdinalIgnoreCase ) ? text[ word.Length .. ].Trim() : null;

    /// <summary>A value without the pair of quotes around it, if it has one.</summary>
    private static string Unquoted( string value ) => value.Length >= 2 && value[ 0 ] is '"' or '\'' && value[ ^ 1 ] == value[ 0 ] ? value[ 1 .. ^ 1 ] : value;
}
