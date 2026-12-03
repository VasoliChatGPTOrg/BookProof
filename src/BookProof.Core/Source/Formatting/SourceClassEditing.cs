using System.Security;

namespace Vipl.BookProof.Core;

/// <summary>Changes one class attribute without serializing its element or surrounding document.</summary>
internal static class SourceClassEditing
{
    internal static SourceCleanupChange? Replace( string source, SourceElement element, IEnumerable<string> tokens, string reason )
    {
        var value = string.Join( ' ', tokens );
        var written = element.Attributes.FirstOrDefault( attribute => attribute.Local == MarkupAttributes.Class && attribute.Namespace.Length == 0 );
        if ( written is null )
        {
            if ( value.Length == 0 )
                return null;
            var offset = element.OpenEnd - ( element.Empty ? 2 : 1 );
            return new( offset, 0, "", " " + MarkupAttributes.Class + "=\"" + SecurityElement.Escape( value ) + "\"", reason );
        }
        if ( value == written.Value )
            return null;
        if ( value.Length == 0 )
            return new( written.Start, written.End - written.Start, source[ written.Start .. written.End ], "", reason );
        return new( written.ValueStart, written.ValueLength, source.Substring( written.ValueStart, written.ValueLength ), SecurityElement.Escape( value )!, reason );
    }
}
