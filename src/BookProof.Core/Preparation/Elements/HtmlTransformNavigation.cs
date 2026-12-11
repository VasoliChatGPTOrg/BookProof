namespace Vipl.BookProof.Core;

/// <summary>Read-only navigation sources used to decide which ids an HTML transform can remove.</summary>
internal sealed record HtmlTransformNavigation( TransformSource? Document, ImmutableArray<TransformSource> Ncx )
{
    internal void RequireCurrent( Book staged )
    {
        var path = TableOfContents.NavigationPath( staged );
        if ( path != Document?.Path || ( path is not null && staged.GetDocumentSource( path ) != Document?.Source ) ||
            !Ncx.SequenceEqual( HtmlTransformPipeline.NavigationSources( staged.Resources, TableOfContents.NcxPath( staged ) ) ) )
        {
            throw new BookOperationRefusedException( ErrorText.SourceTransformationChanged );
        }
    }
}
