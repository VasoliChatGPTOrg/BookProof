using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>The content and navigation sources used to decide which ids an HTML transform can remove.</summary>
internal sealed record HtmlTransformNavigation( IReadOnlyList<TransformSource> Documents, ImmutableArray<TransformSource> Ncx )
{
    internal void RequireCurrent( Book staged, ImmutableArray<SourceFileTransformation> files, CancellationToken ct )
    {
        var navigation = Documents.FirstOrDefault( source => source.IsNavigationDocument );
        var path = EpubNavigationFiles.NavigationPath( staged );
        if ( path != navigation?.Path || ( path is not null && staged.GetDocumentSource( path ) != navigation?.Source ) ||
            !Ncx.SequenceEqual( HtmlTransformPipeline.NavigationSources( staged.Resources, EpubNavigationFiles.NcxPath( staged ) ) ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
        }

        var targets = HtmlTransformPipeline.LinkTargets( [], ChangedDocuments( staged, ct ), ct );
        if ( targets.Count > 0 && files.Any( RemovesTarget ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
        }
        return;

        bool RemovesTarget( SourceFileTransformation file )
        {
            var removed = SourceAnchors.UsedIds( file.Before, ct ).Except( SourceAnchors.UsedIds( file.After, ct ) );
            return removed.Any( id => targets.ContainsKey( ( file.Path, id ) ) );
        }
    }

    /// <summary>Only new and edited chapters need their outgoing links read again, including chapters outside a stage's scope.</summary>
    private IEnumerable<TransformSource> ChangedDocuments( Book staged, CancellationToken ct )
    {
        var original = Documents.ToDictionary( source => source.Path, source => source.Source, StringComparer.Ordinal );
        foreach ( var document in staged.AllDocuments )
        {
            ct.ThrowIfCancellationRequested();
            var source = document.Serialize();
            if ( original.GetValueOrDefault( document.Path ) != source )
            {
                yield return new( document.Path, source );
            }
        }
    }
}
