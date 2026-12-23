using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    private const string TextRules = "print-text-rules";
    // #662, #598 and #585. A stage edits isolated rules through the same file service as the project editor.
    [ Fact( DisplayName = "A plan stage can keep a preview without changing the revision or the saved rules" ) ]
    public async Task PreviewsWithoutSaving()
    {
        using ReviewHost host = new( await RevisionSessionAsync() );
        var rules = ReviewRules( "flavour" );
        host.Edit = async request =>
        {
            Assert.True( request is { ForStage: true, AddRule: true, Files: not null, Tabs: null } );
            Assert.Contains( "book.xhtml", request.Documents );
            var preview = await request.Preview( rules, CancellationToken.None );
            Assert.False( preview.Findings.IsEmpty );
            return new( rules, TextTransformSelection.All( preview ) );
        };
        var stage = await host.Reviews().ChooseStageRulesAsync( AutomationStageKind.Text, null, 0 );
        Assert.True( ReferenceEquals( stage?.TextRules, rules ) );
        Assert.True( host.Library.Text is null && host.Session.Workspace.TextTransformRules is null && host.Session.HistoryCount == 0 );
    }

    // #682, #585. A tab switch keeps rules without applying them, but only in the project that opened the editor.
    [ Fact( DisplayName = "A rule tab cannot persist a previous project's rules or open in its replacement" ) ]
    public async Task RejectsStaleProjects()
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
        Assert.Null( await ExecuteAsync( reviews, TextRules ) );
        Assert.True( first.Workspace.TextTransformRules is null );
        Assert.True( second.Workspace.TextTransformRules is null );
        Assert.True( host.Library.Text is null && host.CssVisits == 0 );
        Assert.True( host.Status == ProjectsErrors.SourceTransformationChanged );
        host.Edit = _ => Task.FromResult<TransformRulesChoice?>( null );
        Assert.Null( await ExecuteAsync( reviews, TextRules ) );
        Assert.Equal( 0, host.CssVisits );
    }

    // #682, #585. The chosen tab opens once. A tab change must not write the proposed edits into the book.
    [ Fact( DisplayName = "A live tab switch remembers the text rules without committing the preview" ) ]
    public async Task RemembersRulesOnTabChange()
    {
        using ReviewHost host = new( await RevisionSessionAsync() );
        var rules = ReviewRules( "flavour" );
        host.Edit = request =>
        {
            request.Tabs!.Switch( AutomationStageKind.Css, TransformRuleFile.Serialize( rules ) );
            return Task.FromResult<TransformRulesChoice?>( null );
        };
        var reviews = host.Reviews();
        Assert.Null( await ExecuteAsync( reviews, TextRules ) );
        Assert.True( host is { CssVisits: 1, Session.HistoryCount: 0 } );
        Assert.True( reviews.TransformRules.Equals( rules ) );
        Assert.True( host.Library.Text == host.Session.Workspace.TextTransformRules );
    }

    [ Fact( DisplayName = "Each rule editor prefers the project's file and tolerates only damaged user files" ) ]
    public async Task ReadsProjectRulesBeforeUserRules()
    {
        using ReviewHost host = new( await RevisionSessionAsync() );
        var state = host.Session.Workspace;
        var reviews = host.Reviews();
        var text = ReviewRules( "flavour" );
        var css = new CssTransformRuleSet( [ CssTransformRule.Create( "Color paragraphs", "p", CssStyleOperations.Parse( "color: red", out _ )!.Value ) ] );
        var html = new HtmlTransformRuleSet( [ HtmlTransformRule.Create( "Make headings", "p", HtmlElementOperations.Parse( "h2" ) ) ] );
        host.KeepRules( _ => new( TransformRuleFile.Serialize( text ), CssTransformRuleFile.Serialize( css ), HtmlTransformRuleFile.Serialize( html ) ) );
        AssertRules();

        ( state.TextTransformRules, state.CssTransformRules, state.HtmlTransformRules ) = ( host.Library.Text, host.Library.Css, host.Library.Html );
        host.KeepRules( _ => new( "broken", "broken", "broken" ) );
        AssertRules();

        ( state.TextTransformRules, state.CssTransformRules, state.HtmlTransformRules ) = ( null, null, null );
        Assert.Empty( reviews.TransformRules.Rules );
        Assert.Empty( reviews.CssTransformRules.Rules );
        Assert.Empty( reviews.HtmlTransformRules.Rules );

        ( state.TextTransformRules, state.CssTransformRules, state.HtmlTransformRules ) = ( "broken", "broken", "broken" );
        Assert.Throws<InvalidDataException>( () => reviews.TransformRules );
        Assert.Throws<InvalidDataException>( () => reviews.CssTransformRules );
        Assert.Throws<InvalidDataException>( () => reviews.HtmlTransformRules );
        return;

        void AssertRules()
        {
            Assert.Equal( text, reviews.TransformRules );
            Assert.Equal( css.Rules.Single(), reviews.CssTransformRules.Rules.Single() );
            Assert.Equal( html.Rules.Single(), reviews.HtmlTransformRules.Rules.Single() );
        }
    }

    // #682, #454. A new draft in the same project prevents Apply but does not discard the confirmed rules.
    [ Fact( DisplayName = "A stale text preview preserves the changed draft and the confirmed rule library" ) ]
    public async Task PreservesChangedDraft()
    {
        var session = await RevisionSessionAsync();
        using ReviewHost host = new( session );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var original = buffer.Draft;
        var rules = ReviewRules( "flavour" );
        host.Edit = async request =>
        {
            var preview = await request.Preview( rules, CancellationToken.None );
            Assert.False( preview.Findings.IsEmpty );
            session.UpdateDraft( buffer, original + " " );
            return new( rules, TextTransformSelection.All( preview ) );
        };
        var reviews = host.Reviews();
        Assert.Null( await ExecuteAsync( reviews, TextRules ) );
        Assert.True( reviews.TransformRules.Equals( rules ) );
        Assert.True( host.Library.Text == session.Workspace.TextTransformRules );
        Assert.True( buffer.Draft == original + " " && session.Project.After!.GetDocumentSource( buffer.Path ) == original );
        Assert.True( session.HistoryCount == 0 && host.Status is not null );
    }

    // #646, with the reviews of #454, #455, #456, #601, #451, #452 and #453. The module registers its commands itself: each opens its
    // own editor or review, none runs without a Revision, and a cancelled one leaves the book, its rules and the profile alone.
    [ Theory( DisplayName = "Each preparation command opens its own review and a cancelled one changes nothing" ) ]
    [ InlineData( TextRules, "text" ) ]
    [ InlineData( "print-add-rule", "text with a new rule" ) ]
    [ InlineData( "print-css-rules", "css" ) ]
    [ InlineData( "print-html-rules", "html" ) ]
    [ InlineData( "print-move-elements", "move" ) ]
    [ InlineData( "print-normalize-text", "normalization" ) ]
    [ InlineData( "print-heuristics", "heuristics" ) ]
    [ InlineData( "print-detect-chapters", "structure" ) ]
    [ InlineData( "print-page-break-rules", "structure" ) ]
    public async Task OpensPreparationReviews( string command, string review )
    {
        var session = await RevisionSessionAsync();
        List<string> opened = [];
        using ReviewHost host = new( session );
        host.CancelledReviews = opened;
        host.Edit = request =>
        {
            opened.Add( request.AddRule ? "text with a new rule" : "text" );
            return Task.FromResult<TransformRulesChoice?>( null );
        };
        var version = session.ChangeVersion;
        Assert.Equal( "no revision", await ExecuteAsync( host.Reviews(), command, "no revision" ) );
        Assert.Empty( opened );
        Assert.Null( await ExecuteAsync( host.Reviews(), command ) );
        Assert.Equal( [ review ], opened );
        Assert.True( session.ChangeVersion == version && host is { Library: { Text: null, Css: null, Html: null }, Status: null } );
    }

    private static Task<string?> ExecuteAsync( PreparationReviews reviews, string command, string? unavailable = null )
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        reviews.Register( router, () => unavailable );
        return router.ExecuteAsync( command );
    }

    private static TransformRuleSet ReviewRules( string replacement ) => new( [ TextTransformRule.Create( "Change taste", TextMatchKind.Literal, "taste", replacement ) ] );

    private sealed class ReviewHost( EditingSession session ) : IPreparationReviewHost, IDisposable
    {
        private readonly LatestOperation _work = new();

        public EditingSession Session { get; set; } = session;

        public bool Closed => false;

        public PrintProfile Profile => PrintProfiles.Create( "review", "Review" );

        /// <summary>Notes each review that opens and is cancelled. Without it a check expects none but the one that it answers.</summary>
        internal List<string>? CancelledReviews { get; set; }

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
            CancelledReviews?.Add( "css" );
            return Task.FromResult<CssRulesChoice?>( null );
        }

        public Task RefreshAfterDraftEditAsync() => throw new NotSupportedException();

        public void ChangeStructure( PrintProfile profile ) => throw new NotSupportedException();

        public Task<HtmlRulesChoice?> HtmlRulesAsync( HtmlRulesRequest request ) => CancelAsync<HtmlRulesChoice>( "html" );

        public Task<HtmlMovePreview?> MoveElementsAsync( MoveElementsRequest request ) => CancelAsync<HtmlMovePreview>( "move" );

        public Task<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>?> TextNormalizationAsync( TextNormalizationRequest request ) =>
            CancelAsync<PreparationSelection<TextNormalizationOptions, TextNormalizationFinding>>( "normalization" );

        public Task<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>?> OcrHeuristicsAsync( OcrHeuristicsRequest request ) =>
            CancelAsync<PreparationSelection<OcrHeuristicOptions, HeuristicProposal>>( "heuristics" );

        public Task<StructureReviewOptions?> StructureDetectionAsync( StructureDetectionRequest request ) => CancelAsync<StructureReviewOptions>( "structure" );

        private Task<T?> CancelAsync<T>( string review ) where T : class
        {
            ( CancelledReviews ?? throw new NotSupportedException( review ) ).Add( review );
            return Task.FromResult<T?>( null );
        }

        public void Dispose() => _work.Dispose();
    }
}
