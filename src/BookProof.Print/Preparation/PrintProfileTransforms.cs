using Vipl.BookProof.Preparation.Localization;
using Vipl.BookProof.Print.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.Print;

/// <summary>Replays a profile's enabled rules on output chapter sources in file order, reporting each refused rule.</summary>
internal static class PrintProfileTransforms
{
    internal static int Apply( BookSnapshot book, PrintProfile profile, Dictionary<string, string> sources, ImmutableArray<string>.Builder refusals, CancellationToken ct )
    {
        var applied = 0;
        var keepsInline = PrintProfiles.Value( profile, PrintStylePolicy.KeepInlineKey ).Flag;
        for ( var index = 0; index < profile.Rules.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var rule = profile.Rules[ index ];
            if ( !rule.Enabled )
                continue;

            var name = ErrorText.Format( PrintText.PrintPreparationRuleName, index + 1 );
            try
            {
                TransformSource[] documents = [ .. sources.Where( source => source.Key != book.NavigationPath ).Select( source => new TransformSource( source.Key, source.Value ) ) ];
                var preview = Preview( rule, name, documents, book, keepsInline, ct );
                foreach ( var file in preview.AcceptAll( ct ) )
                {
                    sources[ file.Path ] = file.After;
                    applied += file.Stages.Sum( stage => stage.Changes.Count );
                }
            }
            catch ( Exception refused ) when ( refused is BookOperationRefusedException or InvalidDataException )
            {
                refusals.Add( ErrorText.Format( PrintText.PrintPreparationRuleNotApplied, index + 1, refused.Message ) );
            }
        }

        return applied;
    }

    private static ITransformPreview Preview( PrintTransformRule rule, string name, TransformSource[] documents, BookSnapshot book, bool keepsInline, CancellationToken ct ) =>
        rule.Kind switch
        {
            PrintRuleKind.Css or PrintRuleKind.Html when rule.Regex => throw new BookOperationRefusedException( PrintText.PrintPreparationRegexNeedsTextRule ),
            PrintRuleKind.Text => TransformPipeline.Preview( new( [ TextTransformRule.Create( name, rule.Regex ? TextMatchKind.Regex : TextMatchKind.Literal, rule.Match, rule.Replacement ) ] ),
                documents, ct ),
            PrintRuleKind.Html => HtmlTransformPipeline.Preview( new( [ HtmlTransformRule.Create( name, rule.Match, new( HtmlElementOperationKind.Rename, rule.Replacement.Trim() ) ) ] ),
                documents, ct: ct ),
            PrintRuleKind.Css when keepsInline => CssTransformPipeline.Preview( new( [ CssRule( rule, name ) ] ), documents, book.Resources, ct ),
            PrintRuleKind.Css => throw new BookOperationRefusedException( PrintText.PrintPreparationCssRuleNeedsInlineStyles ),
            _ => throw new BookOperationRefusedException( PrintModelText.ThePrintProfileRulesAreNotValid )
        };

    private static CssTransformRule CssRule( PrintTransformRule rule, string name ) =>
        CssStyleOperations.Parse( rule.Replacement, out var unreadable ) is { } operations
            ? CssTransformRule.Create( name, rule.Match, operations )
            : throw new BookOperationRefusedException( ErrorText.Format( PreparationText.CssRuleOperationNotValid, name, unreadable ) );
}
