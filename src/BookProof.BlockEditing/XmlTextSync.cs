using Vipl.BookProof.DocumentModel.Localization;
using System.Xml.Linq;

namespace Vipl.BookProof.BlockEditing;

/// <summary>Copies edited text into the existing XML owners, preserving IDs, annotations and reference identity.</summary>
internal static class XmlTextSync
{
    internal static void Apply( XElement owner, XElement edited, CancellationToken ct )
    {
        var before = owner.Nodes().ToArray();
        var after = edited.Nodes().ToArray();
        var boundaries = before.Where( node => node is not XText ).ToArray();
        var updated = after.Where( node => node is not XText ).ToArray();
        if ( boundaries.Length != updated.Length || boundaries.Where( ( node, index ) =>
            node.NodeType != updated[ index ].NodeType || node is XElement element && element.Name != ( ( XElement ) updated[ index ] ).Name ).Any() )
        {
            throw new InvalidDataException( DocumentModelErrors.DesignMarkupRequiresCodeEditing );
        }
        var beforeIndex = 0;
        var afterIndex = 0;
        for ( var boundary = 0; boundary <= boundaries.Length; boundary ++ )
        {
            ct.ThrowIfCancellationRequested();
            var texts = before.Skip( beforeIndex ).TakeWhile( node => node is XText ).Cast<XText>().ToArray();
            var values = after.Skip( afterIndex ).TakeWhile( node => node is XText ).Cast<XText>().ToArray();
            var value = string.Concat( values.Select( node => node.Value ) );
            if ( texts.Length > 0 )
            {
                texts[ 0 ].Value = value;
                foreach ( var text in texts.Skip( 1 ) )
                {
                    text.Value = "";
                }
            }
            else if ( value.Length > 0 )
            {
                if ( boundary == boundaries.Length )
                {
                    owner.Add( new XText( value ) );
                }
                else
                {
                    boundaries[ boundary ].AddBeforeSelf( new XText( value ) );
                }
            }
            beforeIndex += texts.Length + 1;
            afterIndex += values.Length + 1;
            if ( boundary < boundaries.Length && boundaries[ boundary ] is XElement child )
            {
                Apply( child, ( XElement ) updated[ boundary ], ct );
            }
        }
    }
}
