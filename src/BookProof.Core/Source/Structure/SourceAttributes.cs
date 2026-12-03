using System.Xml.Linq;

namespace Vipl.BookProof.Core;

/// <summary>Escaped lexical attribute updates that preserve every unrelated byte of the opening tag.</summary>
internal static class SourceAttributes
{
    internal static string Assignment( string name, string value ) => new XAttribute( name, value ).ToString();

    internal static SourceCleanupChange? Set( string source, SourceElement element, string name, string? value, string description )
    {
        var attribute = element.Attributes.FirstOrDefault( item => item.Name == name && item.Namespace.Length == 0 );
        if ( attribute is null && value is null || attribute?.Value == value )
            return null;
        var start = attribute?.Start ?? element.OpenEnd - ( element.Empty ? 2 : 1 );
        var length = attribute is null ? 0 : attribute.End - attribute.Start;
        var text = value is null ? "" : ( attribute is null ? " " : "" ) + Assignment( name, value );
        return new( start, length, source.Substring( start, length ), text, description );
    }
}
