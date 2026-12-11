using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// What preparing the output copy did: the copy to print, how many edits it holds, how many heuristic proposals were left
/// for the review because their evidence is not strong enough to apply unattended, and the documents or steps that could not run.
/// </summary>
public sealed record PrintPreparationResult( BookSnapshot Book, int Applied, int LeftForReview, ImmutableArray<string> Refusals );

/// <summary>
/// Applies ordered profile rules (#444), then punctuation, transliteration and OCR heuristics (#690) to the output copy.
/// The book, its drafts and the original stay as they are; only the snapshot handed to the print engine changes.
/// </summary>
/// <remarks>
/// Issue #452 ("use evidence and context rather than unconditional guess; no hidden mutation"): a print runs unattended, so
/// only heuristic proposals of <see cref="AutomaticConfidence"/> are applied; the others are counted for the Heuristics
/// review, which shows and applies them one by one. Normalizations convert only what their own rules allow and list the rest.
/// </remarks>
public static class PrintPreparation
{
    /// <summary>The weakest evidence a heuristic proposal may have to change the output copy without a review.</summary>
    public const HeuristicConfidence AutomaticConfidence = HeuristicConfidence.High;

    private const string PunctuationKey = "punctuation";
    private const string TransliterateKey = "transliterate";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
    [
        PunctuationKey, TransliterateKey, "heuristics", "unwrap", "unwrapFactor", "dehyphenate", "blankParas", "sceneBreaks", "sceneReplacement",
        "detectHeadings", "renumberHeadings", "entityIndent", "italicize"
    ];

    /// <summary>
    /// The output copy of <paramref name="book"/> with the profile's preparation steps applied. Entity indents get their
    /// <c>text-indent</c> through direct formatting, never an inline style (#690); where that cannot run, the typed indents stay
    /// as written and a refusal says why.
    /// </summary>
    /// <exception cref="OperationCanceledException">The token was canceled.</exception>
    public static async Task<PrintPreparationResult> PrepareAsync( BookSnapshot book, PrintProfile profile, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( book );
        ArgumentNullException.ThrowIfNull( profile );
        var sources = ReadSources( book, ct );
        var original = new Dictionary<string, string>( sources, StringComparer.Ordinal );
        var refusals = ImmutableArray.CreateBuilder<string>();
        var language = TextNormalization.BookLanguage( book.Metadata );
        var transformed = PrintProfileTransforms.Apply( book, profile, sources, refusals, ct );
        var applied = Normalizations( profile ).Aggregate( transformed, ( count, kind ) => count + Normalize( sources, kind, language, refusals, ct ) );

        var options = OcrHeuristicOptions.FromProfile( profile );
        if ( !options.AnyEnabled )
            return new( Changed( book, sources, original ), applied, 0, refusals.ToImmutable() );

        var normalized = new Dictionary<string, string>( sources, StringComparer.Ordinal );
        var heuristics = ApplyHeuristics( book, sources, options, refusals, ct );
        if ( !heuristics.Applied.Any( proposal => proposal.Action == HeuristicAction.ReplaceEntityIndent ) )
            return new( Changed( book, sources, original ), applied + heuristics.Applied.Length, heuristics.LeftForReview, refusals.ToImmutable() );

        try
        {
            var restored = await Changed( book, sources, original ).RestoreAsync( ct ).ConfigureAwait( false );
            await EntityIndentHeuristic.FormatAsync( restored, heuristics.Applied, new(), ct ).ConfigureAwait( false );
            return new( BookSnapshot.Capture( restored, ct ), applied + heuristics.Applied.Length, heuristics.LeftForReview, refusals.ToImmutable() );
        }
        catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException )
        {
            // The indents cannot be formatted, so they stay typed: the heuristics run again without them on the normalized text.
            refusals.Add( ErrorText.Format( ErrorText.PrintPreparationIndentsKept, refused.Message ) );
            var withoutIndents = ApplyHeuristics( book, normalized, options with
            {
                EntityIndent = false
            }, refusals, ct );
            return new( Changed( book, normalized, original ), applied + withoutIndents.Applied.Length, withoutIndents.LeftForReview, refusals.ToImmutable() );
        }
    }

    /// <summary>Reads the chapters that can be prepared. The layout reports each unreadable resource at its source path.</summary>
    private static Dictionary<string, string> ReadSources( BookSnapshot book, CancellationToken ct )
    {
        var sources = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var path in book.ReadingOrder.Distinct( StringComparer.Ordinal ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( !book.TryGetResource( path, out var bytes ) )
                continue;
            try
            {
                sources.Add( path, Book.Decode( bytes ) );
            }
            catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
            {
                // The original bytes remain in the output snapshot for the layout diagnostic.
            }
        }

        return sources;
    }

    private static BookSnapshot Changed( BookSnapshot book, Dictionary<string, string> sources, Dictionary<string, string> original ) => book.WithDocuments( sources
        .Where( entry => entry.Value != original[ entry.Key ] )
        .ToDictionary( StringComparer.Ordinal ) );

    /// <summary>The normalizations the profile names, in the order they run: punctuation first, then the script.</summary>
    private static IEnumerable<TextNormalizationKind> Normalizations( PrintProfile profile )
    {
        switch ( PrintProfiles.Value( profile, PunctuationKey ).Text )
        {
            case "smart-punctuation":
                yield return TextNormalizationKind.SmartPunctuation;
                break;
            case "plain-punctuation":
                yield return TextNormalizationKind.PlainPunctuation;
                break;
        }

        switch ( PrintProfiles.Value( profile, TransliterateKey ).Text )
        {
            case "serbian-cyrillic-latin":
                yield return TextNormalizationKind.CyrillicToLatin;
                break;
            case "ascii-lossy":
                yield return TextNormalizationKind.AsciiFolding;
                break;
        }
    }

    /// <summary>
    /// Runs one normalization over the output copy. The profile names the conversion for the whole print, so in a Serbian book
    /// text without a language of its own converts as well; text declared in another language never does.
    /// </summary>
    private static int Normalize( Dictionary<string, string> sources, TextNormalizationKind kind, string? language, ImmutableArray<string>.Builder refusals,
        CancellationToken ct )
    {
        try
        {
            var preview = TextNormalization.Preview( sources.Select( entry => new TransformSource( entry.Key, entry.Value ) ),
                new( kind, IncludeUnspecifiedLanguage: TextNormalization.IsSerbian( language ) ), language, ct );
            foreach ( var file in preview.AcceptAll( ct ) )
            {
                sources[ file.Path ] = file.After;
            }

            return preview.Changes.Length;
        }
        catch ( BookOperationRefusedException refused )
        {
            refusals.Add( refused.Message );
            return 0;
        }
    }

    /// <summary>Applies the proposals strong enough to apply unattended and counts the others.</summary>
    private static ( ImmutableArray<HeuristicProposal> Applied, int LeftForReview ) ApplyHeuristics( BookSnapshot book, Dictionary<string, string> sources, OcrHeuristicOptions options,
        ImmutableArray<string>.Builder refusals, CancellationToken ct )
    {
        var linkSources = new[] { book.NavigationPath, book.NcxPath }
            .OfType<string>()
            .Where( path => !sources.ContainsKey( path ) && book.TryGetResource( path, out _ ) )
            .Select( path => new HeuristicDocument( path, Source( book, path ) ) );
        var input = new OcrHeuristicInput( [ .. sources.Select( entry => new HeuristicDocument( entry.Key, entry.Value ) ) ], [ .. linkSources ] );
        OcrHeuristicResult result;
        try
        {
            result = OcrHeuristics.Analyze( input, options, ct );
        }
        catch ( InvalidDataException refused )
        {
            refusals.Add( refused.Message );
            return ( [], 0 );
        }

        refusals.AddRange( result.UnreadableDocuments.Select( path => ErrorText.Format( ErrorText.PrintPreparationDocumentUnreadable, path ) ) );
        var strong = result.Proposals
            .Where( proposal => proposal.Confidence >= AutomaticConfidence )
            .ToArray();
        foreach ( var group in strong.GroupBy( proposal => proposal.Path, StringComparer.Ordinal ) )
        {
            sources[ group.Key ] = OcrHeuristics.Apply( new( group.Key, sources[ group.Key ] ), group, ct );
        }

        return ( [ .. strong ], result.Proposals.Length - strong.Length );
    }

    private static string Source( BookSnapshot book, string path ) => book.TryGetResource( path, out var bytes ) ? Book.Decode( bytes ) : "";
}
