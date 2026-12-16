using AngleSharp.Dom;
using Vipl.BookProof.Core.Markup;

namespace Vipl.BookProof.Review;

/// <summary>Reports source changes as source observations, without claiming that the computed appearance changed.</summary>
internal static class ComparedStyles
{
    internal static IEnumerable<ComparisonObservation> Read( Comparison comparison, CancellationToken ct )
    {
        var before = comparison.Before.Book;
        var after = comparison.After.Book;
        var originalSources = new InspectionSourceIndex( before, BookSide.Original, ct );
        var revisionSources = new InspectionSourceIndex( after, BookSide.Revision, ct );
        var left = Stylesheets( before, originalSources, ct );
        var right = Stylesheets( after, revisionSources, ct );
        foreach ( var path in left.Keys.Union( right.Keys, StringComparer.Ordinal ).Order( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            var original = left.GetValueOrDefault( path );
            var revision = right.GetValueOrDefault( path );
            if ( original?.Text != revision?.Text )
            {
                yield return new( ChangeAspect.Style, ChangeEvidence.StylesheetSource, path, original, revision );
            }
        }

        // Pair embedded rules only in the same resource. Different names or a spine split never imply a visual change.
        foreach ( var document in before.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            if ( after.FindDocument( document.Path ) is not { } revised )
                continue;
            var originalStyles = Embedded( document );
            var revisedStyles = Embedded( revised );
            if ( originalStyles.Select( style => style.TextContent ).SequenceEqual( revisedStyles.Select( style => style.TextContent ), StringComparer.Ordinal ) )
                continue;
            var original = originalStyles.Length > 0 ? originalSources.Element( document, originalStyles[ 0 ] ) : null;
            var revision = revisedStyles.Length > 0 ? revisionSources.Element( revised, revisedStyles[ 0 ] ) : null;
            yield return new( ChangeAspect.Style, ChangeEvidence.EmbeddedStyleSource, document.Path, original, revision );
        }
    }

    private static Dictionary<string, InspectionSource> Stylesheets( Book book, InspectionSourceIndex sources, CancellationToken ct )
    {
        var result = new Dictionary<string, InspectionSource>( StringComparer.Ordinal );
        foreach ( var resource in book.GetResourceCatalog() )
        {
            ct.ThrowIfCancellationRequested();
            if ( resource.Group == ResourceGroup.Styles && sources.Resource( resource.Path ) is { } source )
            {
                result.Add( resource.Path, source );
            }
        }

        return result;
    }

    private static IElement[] Embedded( ContentDocument document ) =>
        [ .. document.Dom.QuerySelectorAll( HtmlTags.Style ).Where( element => !element.HasAttribute( MarkupAttributes.DataBookproofInjected ) ) ];
}
