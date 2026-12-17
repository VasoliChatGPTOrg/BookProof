using Vipl.BookProof.Projects.Localization;
using System.Xml;

namespace Vipl.BookProof.Preparation;

/// <summary>One document's resource path and its exact source.</summary>
public sealed record HeuristicDocument( string Path, string Source );

/// <summary>
/// The sources one heuristic run reads: the content documents it may propose edits to, in reading order, and the other XML
/// documents (navigation, NCX, documents outside the spine) whose links can target IDs in them.
/// </summary>
public sealed record OcrHeuristicInput( ImmutableArray<HeuristicDocument> Documents, ImmutableArray<HeuristicDocument> LinkSources )
{
    /// <summary>Whether a source that may contain links was unreadable before XML analysis.</summary>
    public bool HasUnreadableSources { get; init; }

    /// <summary>A book's spine documents as they are now, with its other content and XML documents as link sources.</summary>
    public static OcrHeuristicInput Capture( Book book ) => Capture( book, book.GetResourceSource );

    /// <summary>The revision's spine documents with their current drafts, valid or not, and its other documents as link sources.</summary>
    public static OcrHeuristicInput Capture( EditingSession session )
    {
        var book = session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        var drafts = session.CaptureRevisionSources();
        return Capture( book, path => drafts.GetValueOrDefault( path ) ?? book.GetResourceSource( path ) );
    }

    private static OcrHeuristicInput Capture( Book book, Func<string, string> source )
    {
        var spine = book.Documents.Select( document => document.Path ).ToImmutableHashSet( StringComparer.Ordinal );
        var linkSources = book.GetResourceCatalog()
            .Where( resource => !spine.Contains( resource.Path ) && ( resource.IsContent || resource.IsText && ResourceSource.SyntaxFor( resource ) == ResourceSyntax.Xml ) )
            .Select( resource => new HeuristicDocument( resource.Path, source( resource.Path ) ) );
        return new( [ .. book.Documents.Select( document => new HeuristicDocument( document.Path, source( document.Path ) ) ) ], [ .. linkSources ] );
    }
}

/// <summary>The proposals of one run in reading order, and the documents that could not be read and were left as they are.</summary>
public sealed record OcrHeuristicResult( ImmutableArray<HeuristicProposal> Proposals, ImmutableArray<string> UnreadableDocuments )
{
    public static OcrHeuristicResult Empty { get; } = new( [], [] );

    public IEnumerable<HeuristicProposal> In( string path ) => Proposals.Where( proposal => proposal.Path == path );
}

/// <summary>
/// Opt-in OCR heuristics as pure functions: <see cref="Analyze"/> reads content documents and reports proposals with their
/// evidence and confidence, and <see cref="Apply"/> writes an accepted subset into a new source string. Neither changes a book,
/// a draft or a file; an undoable transaction belongs to the caller.
/// </summary>
/// <remarks>
/// Proposals never overlap. When the ranges of two candidates overlap, the rule earlier in <see cref="Precedence"/> wins (scene
/// breaks, blank paragraphs, headings, heading levels, dehyphenation, unwrap, entity indents, italic markers: a rule that rewrites a whole block before one that joins at its
/// edge); within one rule the earlier offset, then the shorter range wins. The losing candidate is dropped, so any subset of the
/// reported proposals applies independently and the same input always gives the same proposals.
/// </remarks>
public static class OcrHeuristics
{
    /// <summary>The order in which overlapping candidates win.</summary>
    public static ImmutableArray<HeuristicRule> Precedence { get; } =
        [ HeuristicRule.SceneBreaks, HeuristicRule.BlankParagraphs, HeuristicRule.Headings, HeuristicRule.RenumberHeadings, HeuristicRule.Dehyphenate,
            HeuristicRule.Unwrap, HeuristicRule.EntityIndent, HeuristicRule.Italicize ];

    /// <exception cref="ArgumentOutOfRangeException">The unwrap factor is outside 0 to 1.</exception>
    /// <exception cref="InvalidDataException">The scene break replacement is too long or holds a control character.</exception>
    /// <exception cref="OperationCanceledException">The run was cancelled.</exception>
    public static OcrHeuristicResult Analyze( OcrHeuristicInput input, OcrHeuristicOptions options, CancellationToken ct = default )
    {
        options.Validate();
        if ( !options.AnyEnabled )
            return OcrHeuristicResult.Empty;

        var documents = new List<HeuristicDocumentModel>();
        var unreadable = ImmutableArray.CreateBuilder<string>();
        foreach ( var document in input.Documents )
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                documents.Add( HeuristicDocumentModel.Read( document, ct ) );
            }
            catch ( XmlException )
            {
                unreadable.Add( document.Path );
            }
        }

        var context = HeuristicBookContext.Collect( options, documents, input.LinkSources, input.HasUnreadableSources || unreadable.Count > 0, ct );
        var headings = options.DetectHeadings ? HeadingHeuristic.Survey( documents ) : null;
        var levels = options.RenumberHeadings ? HeadingLevelHeuristic.Plan( documents, ct ) : null;
        var proposals = ImmutableArray.CreateBuilder<HeuristicProposal>();
        foreach ( var candidates in documents.Select( document => Precedence
            .Where( options.Enables )
            .SelectMany( rule => Propose( rule, document, context, headings, levels, ct ) ) ) )
        {
            proposals.AddRange( Resolve( candidates ) );
        }

        return new( proposals.ToImmutable(), unreadable.ToImmutable() );
    }

    /// <summary>
    /// Writes accepted proposals of one document into a new source and returns it; every byte outside the accepted ranges stays.
    /// </summary>
    /// <exception cref="ArgumentException">A proposal belongs to another document.</exception>
    /// <exception cref="InvalidDataException">The source changed since the analysis, or accepted proposals overlap.</exception>
    public static string Apply( HeuristicDocument document, IEnumerable<HeuristicProposal> accepted, CancellationToken ct = default )
    {
        var source = document.Source;
        var edits = accepted
            .Distinct()
            .OrderBy( proposal => proposal.Offset )
            .ThenBy( proposal => proposal.Length )
            .ToArray();
        for ( var index = 0; index < edits.Length; index ++ )
        {
            var edit = edits[ index ];
            if ( edit.Path != document.Path )
            {
                throw new ArgumentException( null, nameof( accepted ) );
            }

            if ( edit.Offset < 0 || edit.Length < 0 || edit.End > source.Length || !source.AsSpan( edit.Offset, edit.Length ).SequenceEqual( edit.Before ) )
            {
                throw new InvalidDataException( ProjectsErrors.SourceTransformationChanged );
            }

            if ( index > 0 && edits[ index - 1 ].Overlaps( edit ) )
            {
                throw new InvalidDataException( PreparationText.HeuristicProposalsOverlap );
            }
        }

        return edits.Length == 0 ? source : SourceText.ApplyEdits( source, edits.Select( edit => ( edit.Offset, edit.Length, edit.After ) ), ct );
    }

    private static IEnumerable<HeuristicProposal> Propose( HeuristicRule rule, HeuristicDocumentModel document, HeuristicBookContext context, HeadingSurvey? headings,
        IReadOnlyDictionary<( string Path, int Start ), HeadingLevelHeuristic.Repair>? levels, CancellationToken ct ) => rule switch
        {
            HeuristicRule.Unwrap => UnwrapHeuristic.Propose( document, context, ct ),
            HeuristicRule.Dehyphenate => DehyphenationHeuristic.Propose( document, context, ct ),
            HeuristicRule.BlankParagraphs => BlankParagraphHeuristic.Propose( document, ct ),
            HeuristicRule.SceneBreaks => SceneBreakHeuristic.Propose( document, context, ct ),
            HeuristicRule.Headings => HeadingHeuristic.Propose( document, headings!, ct ),
            HeuristicRule.EntityIndent => EntityIndentHeuristic.Propose( document, ct ),
            HeuristicRule.RenumberHeadings => HeadingLevelHeuristic.Propose( document, levels!, ct ),
            HeuristicRule.Italicize => ItalicPatternHeuristic.Propose( document, context, ct ),
            _ => []
        };

    /// <summary>
    /// The candidates of one document without overlaps, in source order. Overlapping candidates form a cluster; inside it a rule
    /// earlier in <see cref="Precedence"/> wins, then the earlier offset, the shorter range and the replacement text.
    /// </summary>
    private static IEnumerable<HeuristicProposal> Resolve( IEnumerable<HeuristicProposal> candidates )
    {
        var cluster = new List<HeuristicProposal>();
        var clusterEnd = - 1;
        foreach ( var candidate in candidates.OrderBy( proposal => proposal.Offset ).ThenBy( proposal => proposal.End ) )
        {
            if ( cluster.Count > 0 && candidate.Offset >= clusterEnd )
            {
                foreach ( var kept in ResolveCluster( cluster ) )
                {
                    yield return kept;
                }

                cluster.Clear();
            }

            cluster.Add( candidate );
            clusterEnd = Math.Max( clusterEnd, candidate.End );
        }

        foreach ( var kept in ResolveCluster( cluster ) )
        {
            yield return kept;
        }
    }

    private static IEnumerable<HeuristicProposal> ResolveCluster( List<HeuristicProposal> cluster )
    {
        var kept = new List<HeuristicProposal>();
        var ranked = cluster
            .OrderBy( proposal => Precedence.IndexOf( proposal.Rule ) )
            .ThenBy( proposal => proposal.Offset )
            .ThenBy( proposal => proposal.Length )
            .ThenBy( proposal => proposal.After, StringComparer.Ordinal );
        foreach ( var candidate in ranked )
        {
            if ( !kept.Any( candidate.Overlaps ) )
            {
                kept.Add( candidate );
            }
        }

        return kept.OrderBy( proposal => proposal.Offset );
    }
}
