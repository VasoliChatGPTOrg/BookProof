using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Vipl.BookProof.PrintModel;

namespace Vipl.BookProof.Automation.Tests;

internal sealed partial class AutomationSuite
{
    private async Task PreparationReviewChecks()
    {
        // #662, #598 and #585. A stage edits isolated rules through the same file service as the project editor.
        await Test( "A plan stage can keep a preview without changing the revision or the saved rules",
            async () =>
        {
            using ReviewHost host = new( await RevisionSessionAsync() );
            var rules = ReviewRules( "flavour" );
            host.Edit = async request =>
            {
                Check( request.ForStage && request.AddRule && request.Files is not null && request.Tabs is null );
                Check( request.Documents.Contains( "book.xhtml" ) );
                var preview = await request.Preview( rules, CancellationToken.None );
                Check( !preview.Findings.IsEmpty );
                return new( rules, TextTransformSelection.All( preview ) );
            };
            var stage = await host.Reviews().ChooseStageRulesAsync( AutomationStageKind.Text, null, 0 );
            Check( stage?.TextRules == rules );
            Check( host.Library.Text is null && host.Session.Workspace.TextTransformRules is null && host.Session.HistoryCount == 0 );
        } );

        // #682, #585. A tab switch keeps rules without applying them, but only in the project that opened the editor.
        await Test( "A rule tab cannot persist a previous project's rules or open in its replacement",
            async () =>
        {
            var first = await RevisionSessionAsync();
            var second = await RevisionSessionAsync();
            var rules = ReviewRules( "flavour" );
            using ReviewHost host = new( first );
            var reviews = host.Reviews();
            host.Edit = request =>
            {
                host.Session = second;
                request.Tabs!.Switch( AutomationStageKind.Css, TransformRuleFile.Serialize( rules ) );
                return Task.FromResult<TransformRulesChoice?>( null );
            };
            await reviews.EditTextAsync();
            Check( first.Workspace.TextTransformRules is null );
            Check( second.Workspace.TextTransformRules is null );
            Check( host.Library.Text is null && host.CssVisits == 0 );
            Check( host.Status == ErrorText.SourceTransformationChanged );

            host.Edit = _ => Task.FromResult<TransformRulesChoice?>( null );
            await reviews.EditTextAsync();
            Check( host.CssVisits == 0 );
        } );

        // #682, #585. The chosen tab opens once. A tab change must not write the proposed edits into the book.
        await Test( "A live tab switch remembers the text rules without committing the preview",
            async () =>
        {
            using ReviewHost host = new( await RevisionSessionAsync() );
            var rules = ReviewRules( "flavour" );
            host.Edit = request =>
            {
                request.Tabs!.Switch( AutomationStageKind.Css, TransformRuleFile.Serialize( rules ) );
                return Task.FromResult<TransformRulesChoice?>( null );
            };
            var reviews = host.Reviews();
            await reviews.EditTextAsync();
            Check( host.CssVisits == 1 && host.Session.HistoryCount == 0 );
            Check( reviews.TransformRules.Equals( rules ) );
            Check( host.Library.Text == host.Session.Workspace.TextTransformRules );
        } );

        // #682, #454. A new draft in the same project prevents Apply but does not discard the confirmed rules.
        await Test( "A stale text preview preserves the changed draft and the confirmed rule library",
            async () =>
        {
            var session = await RevisionSessionAsync();
            using ReviewHost host = new( session );
            var buffer = session.Open( BookSide.Revision, "book.xhtml" );
            var original = buffer.Draft;
            var rules = ReviewRules( "flavour" );
            host.Edit = async request =>
            {
                var preview = await request.Preview( rules, CancellationToken.None );
                Check( !preview.Findings.IsEmpty );
                session.UpdateDraft( buffer, original + " " );
                return new( rules, TextTransformSelection.All( preview ) );
            };
            var reviews = host.Reviews();
            await reviews.EditTextAsync();
            Check( reviews.TransformRules.Equals( rules ) );
            Check( host.Library.Text == session.Workspace.TextTransformRules );
            Check( buffer.Draft == original + " " && session.Project.After!.GetDocumentSource( buffer.Path ) == original );
            Check( session.HistoryCount == 0 && host.Status is not null );
        } );
    }

    private static TransformRuleSet ReviewRules( string replacement ) =>
        new( [ TextTransformRule.Create( "Change taste", TextMatchKind.Literal, "taste", replacement ) ] );

    private sealed class ReviewHost( EditingSession session ) : IPreparationReviewHost, IDisposable
    {
        private readonly LatestOperation _work = new();

        public EditingSession Session { get; set; } = session;

        public bool Closed => false;

        public PrintProfile Profile => throw new NotSupportedException();

        internal UserRuleLibrary Library { get; private set; } = new();
        internal string? Status { get; private set; }
        internal int CssVisits { get; private set; }
        internal Func<TransformRulesRequest, Task<TransformRulesChoice?>> Edit { get; set; } = _ => throw new NotSupportedException();

        internal PreparationReviews Reviews() => new( this, new( () => throw new NotSupportedException(), _ => throw new NotSupportedException() ) );

        public bool CommandRefused( string command ) => false;

        public Task RunAsync( Func<LatestOperation.Ticket, Task> workflow ) => _work.RunAsync( workflow );

        public void Report( string message ) => Status = message;

        public UserRuleLibrary ReadRules() => Library;

        public void KeepRules( Func<UserRuleLibrary, UserRuleLibrary> change ) => Library = change( Library );

        public Task<TransformRulesChoice?> TransformRulesAsync( TransformRulesRequest request ) => Edit( request );

        public Task<CssRulesChoice?> CssRulesAsync( CssRulesRequest request )
        {
            CssVisits ++;
            return Task.FromResult<CssRulesChoice?>( null );
        }

        public Task RefreshAfterDraftEditAsync() => throw new NotSupportedException();

        public void ChangeStructure( PrintProfile profile ) => throw new NotSupportedException();

        public Task<HtmlRulesChoice?> HtmlRulesAsync( HtmlRulesRequest request ) => throw new NotSupportedException();

        public Task<HtmlMovePreview?> MoveElementsAsync( MoveElementsRequest request ) => throw new NotSupportedException();

        public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TextNormalizationRequest request ) => throw new NotSupportedException();

        public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( OcrHeuristicsRequest request ) => throw new NotSupportedException();

        public Task<StructureReviewOptions?> StructureDetectionAsync( StructureDetectionRequest request ) => throw new NotSupportedException();

        public void Dispose() => _work.Dispose();
    }
}
