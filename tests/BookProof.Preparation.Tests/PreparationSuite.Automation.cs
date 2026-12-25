using System.Text.Json;
using Vipl.BookProof.Projects.Localization;
using Xunit;

namespace Vipl.BookProof.Preparation.Tests;

// Automation plans (#469): ordered stages of text, CSS and HTML rules, the dry run that changes nothing, the explicit
// apply as one undoable step, the plan file and a large book.
public sealed partial class PreparationSuite
{
    // Issue #598 (per-change staged selection), owner decision of 2026-12-10: rejecting a change re-runs the stages after it
    // over the text the accepted changes leave; a later change keeps its choice by identity, a change the re-run no longer
    // proposes is listed, a change that builds on a rejected one in the same stage is left out with it, and applying a
    // reconsidered preview writes exactly what it shows.
    [ Fact( DisplayName = "Rejecting an automation change re-runs the later stages, keeps choices by identity and lists what is no longer proposed" ) ]
    public void ReevaluatesRejectedChanges()
    {
        TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<p>a a</p>" ) ) ];
        var plan = new AutomationPlan( [ LiteralStage( "First", ( "a", "b" ) ), LiteralStage( "Second", ( "b", "c" ) ) ] );
        var preview = PreviewAutomation( plan, book );
        var first = preview.Changes.Where( change => change.Stage == 1 ).ToArray();
        var second = preview.Changes.Where( change => change.Stage == 2 ).ToArray();
        Assert.True( first.Select( change => change.Occurrence ).SequenceEqual( [ 0, 1 ] ) && second.Length == 2 && preview.LeftOut.IsEmpty && BodyOf( preview.Files.Single().After ).Trim() == "<p>c c</p>",
            "The stages did not list their changes by identity: " + string.Join( " | ", preview.Changes ) );
        var reconsidered = preview.Reconsider( [ first[ 0 ] ], ct: TestContext.Current.CancellationToken );
        Assert.True( BodyOf( reconsidered.Files.Single().After ).Trim() == "<p>a c</p>" && reconsidered.Rejected.SetEquals( [ first[ 0 ] ] ) && !reconsidered.Writes( first[ 0 ] ) && reconsidered.Writes( first[ 1 ] ) && reconsidered.Changes.Count( change => change.Stage == 2 ) == 1 && reconsidered.NoLongerProposed.SequenceEqual( [ second[ 1 ] ] ) && reconsidered.New.IsEmpty && reconsidered.AcceptAll( ct: TestContext.Current.CancellationToken ).Single().After == reconsidered.Files.Single().After,
            "Rejecting a change did not re-run the later stage over the accepted text: " + BodyOf( reconsidered.Files.Single().After ) );
        Assert.True( BodyOf( reconsidered.Reconsider( [], ct: TestContext.Current.CancellationToken ).Files.Single().After ).Trim() == "<p>c c</p>" && reconsidered.Reconsider( [], ct: TestContext.Current.CancellationToken ).New.SetEquals( [ second[ 1 ] ] ),
            "Accepting the change again did not restore the later change and mark it new" );
        // Within one stage, a change that reads what a rejected change wrote is left out with it.
        var chained = AutomationPipeline.Preview( new AutomationPlan( [ LiteralStage( "Chain", ( "a", "b" ), ( "b", "c" ) ) ] ),
            [ new( "a.xhtml", HtmlChapter( "<p>a</p>" ) ) ],
            ct: TestContext.Current.CancellationToken );
        var withoutFirst = chained.Reconsider( [ chained.Changes[ 0 ] ], ct: TestContext.Current.CancellationToken );
        Assert.True( withoutFirst.Files.IsEmpty && withoutFirst.LeftOut.SetEquals( chained.Changes ), "A change that builds on a rejected change was written: " + string.Join( " | ", withoutFirst.LeftOut ) );
    }

    // #429, the V17 reference's "Export report" of the Automation ribbon: the file names every stage with its result, every proposed
    // change with what became of it (#598) and the documents Apply would write. A stage that was refused says why.
    [ Fact( DisplayName = "The dry run report lists stages, the outcome of every change and the changed documents without the book's folder" ) ]
    public async Task ReportsTheDryRun()
    {
        var ct = TestContext.Current.CancellationToken;
        TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<p>a</p><p>x</p>" ) ) ];
        var preview = PreviewAutomation( new( [ LiteralStage( "Chain", ( "a", "b" ), ( "b", "c" ), ( "x", "y" ) ) ] ), book );
        var report = AutomationRunReports.Create( preview.Reconsider( [ preview.Changes[ 0 ] ], ct ), Path.Combine( "private folder", "book.epub" ) );
        Assert.Equal( [ AutomationChangeOutcome.Rejected, AutomationChangeOutcome.BuildsOnRejected, AutomationChangeOutcome.Written ], report.Changes.Select( change => change.Outcome ) );
        Assert.Equal( [ "a.xhtml" ], report.ChangedFiles );

        var directory = Directory.CreateTempSubdirectory( "bookproof-automation-report-" );
        try
        {
            var path = Path.Combine( directory.FullName, "report.json" );
            await AutomationRunReports.WriteAsync( report, path, [], ct );
            var text = await File.ReadAllTextAsync( path, ct );
            // #429 and #675. The file and in-memory export must implement the same versioned format.
            Assert.Equal( AutomationRunReports.Serialize( report ), text );
            Assert.DoesNotContain( "private folder", text, StringComparison.Ordinal );
            using var json = JsonDocument.Parse( text );
            var root = json.RootElement;
            Assert.Equal( AutomationRunReports.CurrentVersion, root.GetProperty( "version" ).GetInt32() );
            Assert.Equal( ( AutomationRunReports.FormatName, "book.epub" ), ( root.GetProperty( "format" ).GetString(), root.GetProperty( "book" ).GetString() ) );
            var stage = Assert.Single( root.GetProperty( "stages" ).EnumerateArray() );
            Assert.Equal( ( "Chain", "text", 3 ),
                ( stage.GetProperty( "name" ).GetString(), stage.GetProperty( "kind" ).GetString(), stage.GetProperty( "changes" ).GetInt32() ) );
            Assert.Equal( [ "rejected", "buildsOnRejected", "written" ], root.GetProperty( "changes" ).EnumerateArray().Select( change => change.GetProperty( "outcome" ).GetString() ) );
            await Assert.ThrowsAsync<BookOperationRefusedException>( () => AutomationRunReports.WriteAsync( report, path, [ path ], ct ) );
        }
        finally
        {
            directory.Delete( true );
        }
    }

    // #598: reject a CSS dependency and an allowed HTML finding without losing the remaining changes.
    // #456: the HTML stage must preserve linked targets even when the reviewer accepts only a subset.
    [ Fact( DisplayName = "Reviewing a mixed automation plan preserves linked targets and excludes CSS changes that depend on a rejection" ) ]
    public void ReviewsCssAndHtmlFindingsTogether()
    {
        TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<p id='kept'>Keep</p><p id='free'>Free</p><p id='another'>Another</p><a href='#kept'>Link</a>" ) ) ];
        var setColor = CssRule( "#kept", "color: red" );
        var replaceColor = CssRule( "#kept", "replace color: red with green" );
        var unsetId = HtmlRule( "p", "unset id" );
        var plan = new AutomationPlan( [ AutomationStage.Of( "Color", new CssTransformRuleSet( [ setColor, replaceColor ] ) ),
            AutomationStage.Of( "IDs", new HtmlTransformRuleSet( [ unsetId ] ) ) ] );
        var preview = PreviewAutomation( plan, book );
        var color = Assert.Single( preview.Changes, change => change.RuleId == setColor.Id );
        var dependent = Assert.Single( preview.Changes, change => change.RuleId == replaceColor.Id );
        var removeFree = Assert.Single( preview.Changes, change => change.Stage == 2 && change.Before.Contains( "id='free'", StringComparison.Ordinal ) );
        var reconsidered = preview.Reconsider( [ color, removeFree ], ct: TestContext.Current.CancellationToken );

        Assert.Null( reconsidered.Refusal );
        Assert.True( reconsidered.LeftOut.SetEquals( [ color, dependent, removeFree ] ) );
        Assert.Equal( "<p id='kept'>Keep</p><p id='free'>Free</p><p>Another</p><a href='#kept'>Link</a>",
            BodyOf( Assert.Single( reconsidered.Files ).After ).Trim() );
    }

    // Issue #469 (order/enable/reorder rules; scope resources; invalid rules): each stage reads what the stages before
    // it wrote, so moving, disabling or limiting a stage changes what the later ones find, and a stage that cannot run
    // stops the plan and makes it impossible to apply.
    [ Fact( DisplayName = "Automation stages run in order over each other's output, and reordering, disabling, limiting or breaking a stage changes exactly what follows it" ) ]
    public void RunsStagesInOrder()
    {
        TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<p class='note'>Alpha</p>" ) ), new( "b.xhtml", HtmlChapter( "<p class='note'>Beta</p>" ) ) ];
        var plan = AutomationHeadingPlan();
        var preview = PreviewAutomation( plan, book );
        Assert.True( preview.Stages.Select( stage => ( stage.Number, stage.Kind, stage.Ran, stage.Changes ) ).SequenceEqual( [ ( 1, AutomationStageKind.Html, true, 2 ), ( 2, AutomationStageKind.Text, true, 1 ), ( 3, AutomationStageKind.Html, true, 2 ) ] ) && preview.Stages[ 1 ].ChangedPaths.SequenceEqual( [ "a.xhtml" ] ) && preview.Refusal is null,
            "The stages did not each report what they changed: " + string.Join( " ", preview.Stages.Select( stage => stage.Changes ) ) );
        Assert.True( preview.Files.Select( file => BodyOf( file.After ).Trim() ).SequenceEqual( [ "<h2 class='title'>Gamma</h2>", "<h2 class='title'>Beta</h2>" ] ) && preview.Files.Select( file => file.Before ).SequenceEqual( book.Select( document => document.Source ) ),
            "The plan did not chain its stages: " + string.Join( " ", preview.Files.Select( file => BodyOf( file.After ) ) ) );
        // The stage that edits headings finds none when it runs before the stage that makes them.
        var moved = AutomationPipeline.Preview( plan.Moved( 2, 0 ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( moved.Stages.Select( stage => ( stage.Name, stage.Changes ) ).SequenceEqual( [ ( "Title class", 0 ), ( "Headings", 2 ), ( "Rename", 1 ) ] ) && BodyOf( moved.Files[ 0 ].After ).Trim() == "<h2 class='note'>Gamma</h2>",
            "A moved stage still read the output of a stage that now runs after it" );
        var disabled = AutomationPipeline.Preview( plan.With( 0, stage => stage with
        {
            Enabled = false
        } ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( disabled.Stages[ 0 ] is { Ran: false, Refusal: null } && disabled.Stages[ 2 ] is { Ran: true, Changes: 0 } && disabled.Files.Single().Path == "a.xhtml",
            "A disabled stage ran, or a later stage found what it would have written" );
        var limited = AutomationPipeline.Preview( plan.With( 0, stage => stage with
        {
            Scope = [ "b.xhtml" ]
        } ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( limited.Stages[ 0 ].ChangedPaths.SequenceEqual( [ "b.xhtml" ] ) && BodyOf( limited.Files[ 0 ].After ).Trim() == "<p class='note'>Gamma</p>" && BodyOf( limited.Files[ 1 ].After ).Trim() == "<h2 class='title'>Beta</h2>",
            "A stage changed a document outside its scope" );
        var unknown = AutomationPipeline.Preview( plan.With( 1, stage => stage with
        {
            Scope = [ "missing.xhtml" ]
        } ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( unknown.Refusal == ErrorText.Format( PreparationText.AutomationStageScopeIsNoDocument, "Rename", "missing.xhtml" ) && unknown.Stages[ 0 ].Ran && !unknown.Stages[ 1 ].Ran && unknown.Stages[ 2 ] is { Ran: false, Refusal: null } && AutomationRefusal( () => unknown.AcceptAll( ct: TestContext.Current.CancellationToken ) ) == unknown.Refusal && AutomationRefusal( () => unknown.Accept( [ 1 ], ct: TestContext.Current.CancellationToken ) ).Length == 0,
            "A stage limited to a document the book does not hold did not stop the plan: " + unknown.Refusal );
        var broken = AutomationPipeline.Preview( new( [ AutomationStage.Of( "Broken", new TransformRuleSet( [ TextTransformRule.Create( "Broken", TextMatchKind.Regex, "(ab", "x" ) ] ) ), .. plan.Stages ] ),
            book,
            ct: TestContext.Current.CancellationToken );
        Assert.True( broken.Refusal is { Length: > 0 } && broken.Stages.All( stage => !stage.Ran ) && AutomationRefusal( () => broken.AcceptAll( ct: TestContext.Current.CancellationToken ) ) == broken.Refusal,
            "A stage with an invalid rule did not refuse the plan" );
        var tooMany = AutomationPipeline.Preview( new( [ .. Enumerable.Repeat( plan.Stages[ 1 ], AutomationPlan.MaximumStages + 1 ) ] ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( tooMany.Refusal == ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ) && tooMany.Stages.All( stage => !stage.Ran ), "A plan with more stages than the limit ran" );
    }

    // Issue #469 (distinct explicit canonical mutation; no mutation on dry run/cancel; select changes; stale revision
    // guard; atomic apply/Undo and history; progress/cancel): the session dry run leaves the Revision, the Original and
    // the history as they were; only the explicit apply writes, as one undoable step, whole or with chosen stages.
    [ Fact( DisplayName = "A session automation dry run and a canceled run change nothing, and applying writes one undoable step that a stale or foreign preview cannot repeat" ) ]
    public async Task PreservesCancelledDryRun()
    {
        var session = await CssSession();
        var before = BookSnapshots( session );
        var version = session.ChangeVersion;
        var plan = AutomationHeadingPlan();
        var reported = new AutomationProgressLog();
        var preview = await session.PreviewAutomationAsync( plan, reported, ct: TestContext.Current.CancellationToken );
        Assert.True( preview.Files.Select( file => file.Path ).SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && preview.Stages.All( stage => stage.Ran ) && reported.Stages.SequenceEqual( [ ( 1, 3, "Headings" ), ( 2, 3, "Rename" ), ( 3, 3, "Title class" ) ] ),
            "The session dry run did not read both chapters or report its stages: " + string.Join( " ", reported.Stages ) );
        Assert.True( SameBooks( session, before.Original, before.Revision ) && session.ChangeVersion == version && !session.CanUndo, "The dry run changed a resource or the history" );
        using var cancellation = new CancellationTokenSource();
        var canceling = new AutomationProgressLog( stage => stage == 2 ? cancellation : null );
        Assert.True( await TransformCanceled( () => session.PreviewAutomationAsync( plan, canceling, cancellation.Token ) ) && canceling.Stages.Count == 2 && SameBooks( session, before.Original, before.Revision ) && session.ChangeVersion == version && !session.CanUndo,
            "A run canceled between stages ran on or changed the book" );
        var foreign = await ( await CssSession() ).PreviewAutomationAsync( plan, ct: CancellationToken.None );
        Assert.True( await TransformRefusal( () => session.ApplyAutomationAsync( foreign, ct: CancellationToken.None ) ) == ProjectsErrors.SourceTransformationChanged && !session.CanUndo, "Another session's preview was applied" );
        var steps = session.HistoryCount;
        var files = await session.ApplyAutomationAsync( preview, [ 1, 3 ], CancellationToken.None );
        var written = session.Project.After!;
        Assert.True( written.GetDocumentSource( "a.xhtml" ).Contains( "<h2 class='title'>Alpha</h2>", StringComparison.Ordinal ) && written.GetDocumentSource( "b.xhtml" ).Contains( "<h2 class='title'>Beta</h2>", StringComparison.Ordinal ), "The chosen stages were not written, or the stage left out was: " + written.GetDocumentSource( "a.xhtml" ) );
        await StyledApplyWasOneUndoableStep( session, before, steps, files, () => session.ApplyAutomationAsync( preview, ct: CancellationToken.None ) );
        // A plan with a refused stage writes nothing at all, not even what its earlier stages would have changed.
        var refused = await session.PreviewAutomationAsync( plan.With( 2, stage => stage with
        {
            Scope = [ "missing.xhtml" ]
        } ), ct: CancellationToken.None );
        Assert.True( await TransformRefusal( () => session.ApplyAutomationAsync( refused, ct: CancellationToken.None ) ) == refused.Refusal && refused.Refusal is not null && SameResources( before.Revision, session.Project.After!.Resources.Snapshot() ),
            "A plan with a refused stage was partly applied" );
    }

    // Issue #469 (import/export; invalid rules; safe bounded rules): a plan file states the stages in order with their
    // rules, reads back to the same plan, and a foreign, newer, overlong or damaged file is refused whole.
    [ Fact( DisplayName = "An automation plan file round-trips its stages, order, scope and rules and refuses foreign, newer, overlong and damaged files" ) ]
    public void RoundTripsPlan()
    {
        var plan = new AutomationPlan( [ .. AutomationHeadingPlan().Stages, AutomationStage.Of( "Align", new CssTransformRuleSet( [ CssRule( "p.note", "text-align: right" ) ] ) ) with
        {
            Enabled = false, Scope = [ "a.xhtml", "b.xhtml" ]
        } ] );
        var json = AutomationPlanFile.Serialize( plan );
        var read = AutomationPlanFile.Parse( json );
        Assert.True( AutomationPlanFile.Serialize( read ) == json && read.Stages.Select( stage => ( stage.Name, stage.Kind, stage.Enabled ) ).SequenceEqual( plan.Stages.Select( stage => ( stage.Name, stage.Kind, stage.Enabled ) ) ) && read.Stages[ 3 ].Scope.SequenceEqual( [ "a.xhtml", "b.xhtml" ] ) && read.Stages[ 1 ].TextRules!.Rules.Single() is { Pattern: "Alpha", Replacement: "Gamma" } && read.Stages[ 3 ].CssRules!.Rules.Single().Selector == "p.note" && read.Stages[ 0 ].HtmlRules!.Rules.Single().Operation == new HtmlElementOperation( HtmlElementOperationKind.Rename, "h2" ),
            "The plan file did not read back to the same plan" );
        var unreadable = PreparationText.TheAutomationPlanFileCannotBeRead;
        ( string Json, string Refusal )[] refused = [ ( "{", unreadable ),
            ( "[]", unreadable ),
            ( json.Replace( AutomationPlanFile.FormatName, "other-plan", StringComparison.Ordinal ), unreadable ),
            ( json.Replace( "\"version\": 1", "\"version\": 2", StringComparison.Ordinal ), ErrorText.Format( PreparationText.UnsupportedAutomationPlanVersion, 2 ) ),
            ( json.Replace( "\"kind\": \"css\"", "\"kind\": \"script\"", StringComparison.Ordinal ), ErrorText.Format( PreparationText.UnsupportedTransformRuleKind, "script" ) ),
            ( json.Replace( "\"name\": \"Rename\"", "\"name\": \"\"", StringComparison.Ordinal ), unreadable ),
            ( json.Replace( "\"enabled\": false", "\"enabled\": 0", StringComparison.Ordinal ), unreadable ),
            ( json.Replace( "\"a.xhtml\"", "7", StringComparison.Ordinal ), unreadable ),
            ( json.Replace( "\"target\": \"h2\"", "\"target\": \"script\"", StringComparison.Ordinal ), PreparationText.TheTransformRulesFileCannotBeRead ),
            ( AutomationPlanFile.Serialize( new( [ .. Enumerable.Repeat( plan.Stages[ 1 ], AutomationPlan.MaximumStages + 1 ) ] ) ), ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ) ) ];
        foreach ( var ( text, refusal ) in refused )
        {
            Assert.True( text != json && Refusal( () => AutomationPlanFile.Parse( text ) ) == refusal, "A file was not refused as expected: " + Refusal( () => AutomationPlanFile.Parse( text ) ) + " for " + refusal );
        }
    }

    // Issue #598 (plan files UI; before/after exact diff): the Automation panel writes the plan as a .bpautomation file that
    // reads back to the same plan, never over a protected input or under another extension.
    // The accompanying line comparison assertion now runs in ReviewEngineSuite.
    [ Fact( DisplayName = "An automation plan file is written atomically, reads back and refuses a protected or misnamed destination" ) ]
    public async Task WritesPlanAtomically()
    {
        await WithExportDirectoryAsync( "bookproof-automation-",
            async directory =>
        {
            var plan = AutomationHeadingPlan();
            var path = Path.Combine( directory, "plan" + AutomationPlanFile.FileExtension );
            await AutomationPlanFile.WriteAsync( plan, path, [], ct: TestContext.Current.CancellationToken );
            Assert.True( AutomationPlanFile.Serialize( AutomationPlanFile.Parse( await File.ReadAllTextAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ) ) == AutomationPlanFile.Serialize( plan ), "The written plan did not read back" );
            var written = await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken );
            var other = plan.Moved( 0, plan.Stages.Length - 1 );
            Assert.True( await OutputRefusal( () => AutomationPlanFile.WriteAsync( other, path, [ path ], ct: TestContext.Current.CancellationToken ) ) == PreparationText.TheAutomationPlanFileMustUseADifferentPath && await OutputRefusal( () => AutomationPlanFile.WriteAsync( other, Path.Combine( directory, "plan.json" ), [], ct: TestContext.Current.CancellationToken ) ) == PreparationText.ChooseAutomationPlanDestination && ( await File.ReadAllBytesAsync( path, cancellationToken: TestContext.Current.CancellationToken ) ).SequenceEqual( written ) && !File.Exists( Path.Combine( directory, "plan.json" ) ),
                "A protected or misnamed destination was written" );
        } );
    }

    // Issues #598 (structural operations as stages) and #601 (scoped automation of the move): a move stage runs on what the
    // stages before it wrote, a move that a document refuses stops the plan naming the stage and the document, and a plan file
    // states the move's selectors and position, reads them back and refuses a move it cannot read.
    [ Fact( DisplayName = "A move stage moves what earlier stages wrote, a refused move stops the plan, and the plan file keeps the move" ) ]
    public void MovesTransformedElements()
    {
        TransformSource[] book = [ new( "a.xhtml", HtmlChapter( "<section id='s'><h2>Title</h2></section><aside><p class='note'>Alpha</p></aside>" ) ) ];
        var move = new HtmlMoveRule( "Notes in", "aside p", "section#s", HtmlMovePosition.LastChild );
        var plan = new AutomationPlan( [ LiteralStage( "Rename", ( "Alpha", "Gamma" ) ), AutomationStage.Of( "Notes in", move ) ] );
        var preview = PreviewAutomation( plan, book );
        Assert.True( preview.Refusal is null && preview.Stages[ 1 ] is { Kind: AutomationStageKind.Move, Ran: true, Changes: 1 } && BodyOf( preview.Files.Single().After ).Contains( "<section id='s'><h2>Title</h2><p class='note'>Gamma</p></section><aside></aside>", StringComparison.Ordinal ),
            "The move stage did not move what the earlier stage wrote: " + BodyOf( preview.Files.Single().After ) );
        var refused = AutomationPipeline.Preview( new( [ AutomationStage.Of( "Into a paragraph", move with
        {
            Destination = "h2, p"
        } ) ] ), book, ct: TestContext.Current.CancellationToken );
        Assert.True( refused.Refusal == ErrorText.Format( PreparationText.AutomationMoveStageRefused, "Into a paragraph", "a.xhtml" ) && refused.Files.IsEmpty, "A refused move did not stop the plan: " + refused.Refusal );
        var json = AutomationPlanFile.Serialize( plan );
        var read = AutomationPlanFile.Parse( json );
        Assert.True( AutomationPlanFile.Serialize( read ) == json && read.Stages[ 1 ].MoveRule is { Source: "aside p", Destination: "section#s", Position: HtmlMovePosition.LastChild }, "The plan file did not keep the move" );
        Assert.True( Refusal( () => AutomationPlanFile.Parse( json.Replace( "\"LastChild\"", "\"Sideways\"", StringComparison.Ordinal ) ) ) == PreparationText.TheAutomationPlanFileCannotBeRead, "A move with an unknown position was read" );
    }

    // Issue #469 (large books; progress/cancel): a plan runs over a book of several hundred chapters, changes every
    // one of them through all its stages, and stops between stages when canceled.
    [ Fact( DisplayName = "An automation plan runs over a book of four hundred chapters and stops between stages when canceled" ) ]
    public void HandlesLargeBooks()
    {
        const int chapters = 400, paragraphs = 50;
        TransformSource[] book = [ .. Enumerable.Range( 0, chapters ).Select( chapter => new TransformSource( $"c{chapter}.xhtml",
            HtmlChapter( "<p class='note'>Alpha</p>" + string.Concat( Enumerable.Range( 0, paragraphs ).Select( index => $"<p>Line {index} of {chapter}</p>" ) ) ) ) ) ];
        var plan = AutomationHeadingPlan();
        var preview = PreviewAutomation( plan, book );
        Assert.True( preview.Stages.Select( stage => stage.Changes ).SequenceEqual( [ chapters, chapters, chapters ] ) && preview.Files.Length == chapters && preview.Files.All( file => file.After.Contains( "<h2 class='title'>Gamma</h2><p>Line 0 of ", StringComparison.Ordinal ) && file.After.Length == file.Before.Length + "<h2 class='title'>Gamma</h2>".Length - "<p class='note'>Alpha</p>".Length ),
            "The plan did not change every chapter of a large book and nothing else: " + string.Join( " ", preview.Stages.Select( stage => stage.Changes ) ) );
        using var cancellation = new CancellationTokenSource();
        var canceling = new AutomationProgressLog( stage => stage == 2 ? cancellation : null );
        var canceled = false;
        try
        {
            AutomationPipeline.Preview( plan, book, null, canceling, cancellation.Token );
        }
        catch ( OperationCanceledException )
        {
            canceled = true;
        }

        Assert.True( canceled && canceling.Stages.Count == 2, "A canceled run over a large book ran to its end" );
    }

    /// <summary>A plan whose stages depend on each other: paragraphs of class note become headings, one word is replaced, and headings get the class title.</summary>
    private static AutomationPreview PreviewAutomation( AutomationPlan plan, IReadOnlyList<TransformSource> book ) =>
        AutomationPipeline.Preview( plan, book, ct: TestContext.Current.CancellationToken );

    private static AutomationPlan AutomationHeadingPlan() => new( [ AutomationStage.Of( "Headings", new HtmlTransformRuleSet( [ HtmlRule( "p.note", "h2" ) ] ) ),
        AutomationStage.Of( "Rename", new TransformRuleSet( [ TextTransformRule.Create( "Alpha", TextMatchKind.Literal, "Alpha", "Gamma" ) ] ) ),
        AutomationStage.Of( "Title class", new HtmlTransformRuleSet( [ HtmlRule( "h2", "set class=title" ) ] ) ) ] );
    /// <summary>The message a plan's changes are refused with, or an empty text when they are given.</summary>
    private static string AutomationRefusal( Action action )
    {
        try
        {
            action();
            return "";
        }
        catch ( BookOperationRefusedException refused )
        {
            return refused.Message;
        }
    }

    /// <summary>Records the stages a run reports as it reports them and, when asked, cancels the run at a stage.</summary>
    private sealed class AutomationProgressLog( Func<int, CancellationTokenSource?>? cancelAt = null ) : IProgress<AutomationProgress>
    {
        public List<( int Stage, int StageCount, string Name )> Stages { get; } = [];

        public void Report( AutomationProgress value )
        {
            Stages.Add( ( value.Stage, value.StageCount, value.Name ) );
            cancelAt?.Invoke( value.Stage )?.Cancel();
        }
    }

    /// <summary>Why an output file writer refused its destination, or null when it wrote.</summary>
    private static async Task<string?> OutputRefusal( Func<Task> write )
    {
        try
        {
            await write();
            return null;
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or BookOperationRefusedException )
        {
            return refused.Message;
        }
    }

    /// <summary>A text stage of literal replacements, each its own rule named after what it finds, run in the order given.</summary>
    private static AutomationStage LiteralStage( string name, params ( string Find, string Replace )[] replacements ) => AutomationStage.Of( name, new TransformRuleSet( [ .. replacements.Select( item => TextTransformRule.Create( item.Find, TextMatchKind.Literal, item.Find, item.Replace ) ) ] ) );
}
