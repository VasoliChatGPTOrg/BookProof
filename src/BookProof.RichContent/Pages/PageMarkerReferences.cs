using Vipl.BookProof.SourceModel.Localization;

namespace Vipl.BookProof.RichContent;

/// <summary>Renames links to a marker in XML resources while retaining the original path, query and surrounding bytes.</summary>
internal static class PageMarkerReferences
{
    internal static IReadOnlyList<TextResourceEdit> Rename( Book book, string path, string previousId, string id, SourceStructureResult active, CancellationToken ct )
    {
        var edits = new List<TextResourceEdit>();
        foreach ( var resource in book.GetResourceCatalog().Where( resource => resource.IsContent || resource.IsText && ResourceSource.SyntaxFor( resource ) == ResourceSyntax.Xml ) )
        {
            ct.ThrowIfCancellationRequested();
            var source = resource.Path == path ? active.Text : book.GetResourceSource( resource.Path );
            var elements = SourceXml.Read( source, ct ).ToArray();
            var changes = new List<( int Start, int Length, string Text )>();
            foreach ( var attribute in elements.SelectMany( element => element.Attributes ).Where( IsReference ) )
            {
                var hash = attribute.Value.IndexOf( '#' );
                if ( hash < 0 || Uri.UnescapeDataString( attribute.Value[ ( hash + 1 ) .. ] ) != previousId )
                    continue;
                if ( Book.IsRemote( attribute.Value ) || Uri.TryCreate( attribute.Value, UriKind.Absolute, out _ ) )
                    continue;
                if ( elements.Any( SourceNavigation.DeclaresBase ) )
                {
                    throw new InvalidDataException( SourceModelErrors.ThisSourceDeclaresABaseURIUseBookTo );
                }
                var target = SourceNavigation.Resolve( book, resource.Path, attribute.Value );
                if ( target.Path != path )
                    continue;
                var value = attribute.Value[ .. ( hash + 1 ) ] + Uri.EscapeDataString( id );
                changes.Add( ( attribute.ValueStart, attribute.ValueLength, XmlSyntax.EscapeAttribute( value ) ) );
            }
            if ( changes.Count > 0 )
            {
                source = SourceText.Splice( source, changes.OrderBy( change => change.Start ), ct );
            }
            if ( resource.Path == path || changes.Count > 0 )
            {
                edits.Add( new( resource.Path, source ) );
            }
        }
        return edits;
    }

    private static bool IsReference( SourceAttribute attribute ) => HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) &&
        ( attribute.Namespace.Length == 0 || attribute.Namespace == XmlNamespaces.Xlink );
}
