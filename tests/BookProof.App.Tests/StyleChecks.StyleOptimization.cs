using System.Xml.Linq;
using Vipl.BookProof.Formatting.Localization;
using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public sealed partial class StyleChecks
{
    private ( StudioWindow Studio, Book Committed, TextEditor Editor, string Source ) OptimizationCodeWorkspace()
    {
        var studio = OptimizationWorkspace();
        var code = FocusRevisionCode( studio );
        return ( studio, studio.Session.Project.After!, code, code.Text );
    }

    private static bool ShowsFontDeclaration( Window dialog, string name )
        => Find<TextBox>( dialog, name ).Text?.Contains( CssProperties.FontFamily, StringComparison.Ordinal ) == true;

    private static void UndoSingleStyleChange( StudioWindow studio, string path, string source )
    {
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( path ) == source && !studio.Session.CanUndo,
            "One style Undo did not restore the preceding source and history" );
    }

    private StudioWindow OptimizationWorkspace()
    {
        var bootstrap = PromotionWorkspace();
        var buffer = bootstrap.Session.Open( BookSide.Revision, "book.xhtml" );
        Pump( bootstrap.Session.ApplyParagraphPropertiesAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), [ 1 ],
            new Dictionary<string, string>
            {
                [ CssProperties.FontSize ] = "24pt"
            } ) );
        var book = bootstrap.Session.Project.After!;
        var source = XDocument.Parse( book.GetDocumentSource( "book.xhtml" ) );
        var paragraph = source.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == "a" );
        var owned = string.Join( ' ', paragraph.Attribute( "class" )!.Value.Split( ' ' ).Where( token => token.StartsWith( "bp-d-", StringComparison.Ordinal ) ) );
        var body = source.Descendants().Single( element => element.Name.LocalName == "body" );
        body.RemoveNodes();
        body.Add( XElement.Parse( $"<p xmlns='http://www.w3.org/1999/xhtml' id='a' class='bp-body'><span class='{owned}'>word</span><span class='{owned}'> tail</span></p>" ) );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source.ToString( SaveOptions.DisableFormatting ) ) );
        bootstrap.CloseTestSession();
        return OpenRevision( book );
    }

    private static void OptimizationMode( StudioWindow studio, StyleOptimizationMode mode = StyleOptimizationMode.Conservative )
        => studio.DialogAnswers.StyleOptimizationOptions = ( _, _ ) => Task.FromResult<StyleOptimizationSettings?>( new( StyleOptimizationScope.CurrentHtml, mode ) );

    private EditingSession StyleTrackingSession()
    {
        var workspace = OptimizationWorkspace();
        var book = workspace.Session.Project.After!;
        workspace.CloseTestSession();
        return new( new ReviewProject
        {
            After = book
        } );
    }

    // #233 (1dbdf996): keep deferred, retired and replacement-buffer coverage with the optimizer
    // from the document scope that now owns it. Replacement still uses the same EditingSession.
    [ AvaloniaFact( DisplayName = "Background style tracking releases retired buffers and keeps cleanup working after book replacement" ) ]
    public void BackgroundStyleTrackingReleasesRetiredBuffers()
    {
        var session = StyleTrackingSession();
        var book = session.Project.After!;
        using var runtime = StudioRuntime.Create();
        using var document = runtime.OpenSession( session );
        var optimizer = document.Find<DraftStyleOptimizer>()!;
        var retired = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( retired, retired.Draft.Replace( "word", "deferred", StringComparison.Ordinal ) );
        var deferred = 0;
        Pump( optimizer.QueueAsync( _ =>
        {
            deferred ++;
            return false;
        } ) );
        Assert.True( deferred == 1 && optimizer.TrackedBufferCount == 1, "The initial draft did not retain its deferred cleanup" );
        retired.Discard();
        session.SetBook( BookSide.Revision, book );
        Pump( optimizer.QueueAsync( _ => throw new InvalidOperationException( "A retired cleanup was adopted" ) ) );
        Assert.True( session.Buffers.Count == 0 && optimizer.TrackedBufferCount == 0, "Retired draft strings remained in optimizer tracking" );
        var current = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( current, current.Draft.Replace( "word", "current", StringComparison.Ordinal ) );
        Pump( optimizer.QueueAsync( session.ApplyDraftStyleOptimization ) );
        Assert.True( optimizer.TrackedBufferCount == 1 && current.Draft.Contains( ">current tail</span>", StringComparison.Ordinal )
            && !session.CanUndo, "Replacement-book cleanup failed or introduced committed history" );
    }

    // #648: closing the previous language view must cancel only its worker, even when the
    // successor is already tracking the exact same buffer in the shared session.
    [ AvaloniaFact( DisplayName = "Retiring a style worker leaves the adopted view's cleanup and draft intact" ) ]
    public void RetiringStyleWorkerLeavesAdoptedViewCleanup()
    {
        var session = StyleTrackingSession();
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft.Replace( "word", "adopted", StringComparison.Ordinal );
        session.UpdateDraft( buffer, draft );
        using var runtime = StudioRuntime.Create();
        using var first = runtime.OpenSession( session );
        using var next = runtime.OpenSession( session );
        var retired = first.Find<DraftStyleOptimizer>()!;
        var active = next.Find<DraftStyleOptimizer>()!;
        var stale = 0;
        var pending = retired.QueueAsync( _ =>
        {
            stale ++;
            return false;
        } );
        var applied = 0;
        var current = active.QueueAsync( _ =>
        {
            applied ++;
            return false;
        } );
        Assert.True( !pending.IsCompleted && !current.IsCompleted );
        first.Dispose();
        Pump( Task.WhenAll( pending, current ) );
        Assert.True( stale == 0 && retired.TrackedBufferCount == 0 );
        Assert.True( applied == 1 && active.TrackedBufferCount == 1 );
        Assert.True( buffer.Draft == draft && !session.CanUndo );
    }

    [ AvaloniaFact( DisplayName = "Styles optimization exposes a dry run with exact source counts themed geometry and cancel before one reversible apply" ) ]
    public void StylesOptimizationExposesDryRun()
    {
        var ( studio, committed, code, source ) = OptimizationCodeWorkspace();
        var start = code.Text.IndexOf( "word", StringComparison.Ordinal );
        new SourceSelection( start + 4, start ).Restore( code );
        var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
        view.SourceZoom = 1.25;
        OptimizationMode( studio );
        var previews = 0;
        studio.DialogAnswers.StyleOptimizationPreview = preview =>
        {
            previews ++;
            Assert.True( ReferenceEquals( committed, studio.Session.Project.After ) && !studio.Session.CanUndo && preview.Summary.MergedSpans == 1,
                "Optimization mutated the book before approval or omitted its changes" );
            var dialog = TrackView( new StyleOptimizationPreviewDialog( preview ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Assert.True( dialog.Width == StudioLayout.Number( "StyleOptimization.PreviewWidth", dialog )
                && Find<TextBox>( dialog, "OptimizationBefore" ).IsReadOnly
                && Find<TextBox>( dialog, "OptimizationBefore" ).Text == source
                && Find<TextBox>( dialog, "OptimizationAfter" ).Text!.Contains( ">word tail</span>", StringComparison.Ordinal ),
                "The preview lost its exact sources or themed sizing" );
            dialog.Close();
            return Task.FromResult<StyleOptimizationChoice?>( previews == 1 ? null : new() );
        };
        Execute( studio, "optimize-styles" );
        Assert.True( ReferenceEquals( committed, studio.Session.Project.After ) && code.Text == source, "Cancel changed the committed book or Code draft" );
        Execute( studio, "optimize-styles" );
        var current = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var selection = SourceSelection.Capture( current );
        Assert.True( current.SelectedText == "word" && selection.Anchor > selection.Active
            && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).SourceZoom == 1.25,
            "Explicit optimization lost the backward selection or reading preferences" );
        UndoSingleStyleChange( studio, "book.xhtml", source );
    }

    [ AvaloniaFact( DisplayName = "Delayed draft style cleanup preserves the current Code editor focus selection and a single user Undo" ) ]
    public void DelayedStyleCleanupKeepsCodeFocus()
    {
        var ( studio, committed, code, initial ) = OptimizationCodeWorkspace();
        code.Text = code.Text.Replace( "word", "newword", StringComparison.Ordinal );
        var start = code.Text.IndexOf( "newword", StringComparison.Ordinal );
        new SourceSelection( start + 7, start ).Restore( code );
        code.Focus();
        Pump( studio.WhenSettledAsync() );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && code is { IsKeyboardFocusWithin: true, SelectedText: "newword" } && code.Text.Contains( ">newword tail</span>", StringComparison.Ordinal ),
            "Background cleanup replaced the editor, stole focus or moved the selected text" );
        Assert.True( ReferenceEquals( committed, studio.Session.Project.After ) && buffer.Modified && !studio.Session.CanUndo,
            "Background draft cleanup committed a separate book transaction" );
        Assert.True( studio.Session.UndoDraft( buffer ) && buffer.Draft == initial && !buffer.CanUndo,
            "Background cleanup polluted the source Undo stack" );
    }

    [ AvaloniaFact( DisplayName = "A newer draft or changed scope selection retires an optimization approval without losing pending source" ) ]
    public void ChangedScopeRetiresOptimizationApproval()
    {
        var studio = OptimizationWorkspace();
        var committed = studio.Session.Project.After!;
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        OptimizationMode( studio );
        studio.DialogAnswers.StyleOptimizationPreview = _ =>
        {
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- newer draft -->" );
            return Task.FromResult<StyleOptimizationChoice?>( new() );
        };
        Execute( studio, "optimize-styles" );
        Assert.True( ReferenceEquals( committed, studio.Session.Project.After ) && buffer.Modified
            && buffer.Draft.Contains( "<!-- newer draft -->", StringComparison.Ordinal ) && studio.GlobalStatus.Text == FormattingText.BookStyleTargetChanged,
            "A stale optimization approval overwrote a newer source draft" );
        var options = TrackView( new StyleOptimizationOptionsDialog( currentAvailable: true, selectionAvailable: false ) );
        options.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Find<ComboBox>( options, "OptimizationScope" ).Items.OfType<object>().Select( option => option.ToString() )
                .SequenceEqual( [ FormattingText.OptimizationCurrentHtml, FormattingText.OptimizationEntireEpub ] )
            && Find<ComboBox>( options, "OptimizationMode" ).Items.Count == 3,
            "The scope chooser offered an unavailable selection or lost an optimization mode" );
        options.Close();
    }

    [ AvaloniaFact( DisplayName = "Optimizing the EPUB retains a caret in an unchanged generated CSS rule while unused rules retire" ) ]
    public void OptimizingEpubRetainsCaretInUnchangedGeneratedCssRule()
    {
        var studio = OptimizationWorkspace();
        var book = studio.Session.Project.After!;
        var sheet = book.StylesheetPaths.Single( path => Book.Decode( book.Resources[ path ] )
            .StartsWith( "/* BookProof direct formatting v1", StringComparison.Ordinal ) );
        studio.ActivateBookSource( BookSide.Revision, sheet );
        Execute( studio, "view-code" );
        var code = studio.Views[ BookSide.Revision ].Editors[ sheet ];
        var declaration = code.Text.LastIndexOf( "font-family: monospace;", StringComparison.Ordinal );
        code.CaretOffset = declaration + 5;
        code.Focus();
        studio.DialogAnswers.StyleOptimizationOptions = ( _, _ ) => Task.FromResult<StyleOptimizationSettings?>( new( StyleOptimizationScope.EntireEpub, StyleOptimizationMode.Conservative ) );
        studio.DialogAnswers.StyleOptimizationPreview = _ => Task.FromResult<StyleOptimizationChoice?>( new() );
        Execute( studio, "optimize-styles" );
        var current = studio.Views[ BookSide.Revision ].Editors[ sheet ];
        Assert.True( current.CaretOffset == current.Text.LastIndexOf( "font-family: monospace;", StringComparison.Ordinal ) + 5
            && !current.Text.Contains( "24pt", StringComparison.Ordinal ), "CSS cleanup moved the caret away from its retained declaration" );
    }

    [ AvaloniaFact( DisplayName = "Named style refactoring is an explicit suggested pattern and name approval in the Styles workflow" ) ]
    public void NamedStyleRefactoringIsExplicitSuggestedPattern()
    {
        var studio = DirectWorkspace();
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Pump( studio.Session.ApplyParagraphPropertiesAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ),
            [ 0, 1 ],
            new Dictionary<string, string>
            {
                [ CssProperties.FontFamily ] = CssFontFamilies.Monospace
            } ) );
        Pump( studio.RefreshLiveAsync() );
        OptimizationMode( studio, StyleOptimizationMode.RefactorSuggestions );
        string? approved = null;
        studio.DialogAnswers.StyleOptimizationPreview = preview =>
        {
            var suggestion = preview.Suggestions.Single();
            approved = suggestion.Style.Id;
            var dialog = TrackView( new StyleOptimizationPreviewDialog( preview ) );
            dialog.Show();
            Dispatcher.UIThread.RunJobs();
            Find<TextBox>( dialog, "OptimizationName" ).Text = "";
            Assert.True( !Find<Button>( dialog, "OptimizationApply" ).IsEnabled && ShowsFontDeclaration( dialog, "OptimizationCss" ),
                "Refactoring allowed an unnamed style or omitted its shared CSS" );
            dialog.Close();
            return Task.FromResult<StyleOptimizationChoice?>( new( approved, "Pasus Ћ" ) );
        };
        SelectRibbonPage( studio, StudioRibbonTab.Styles );
        Assert.True( studio.Commands[ "optimize-styles" ].Any() && studio.SearchCommandsFor( FormattingText.OptimizeStyles ).Any( command => command.Id == "optimize-styles" ),
            "Optimize Styles was missing from the ribbon or command search" );
        Execute( studio, "optimize-styles" );
        Assert.True( BookStyles.Catalog( studio.Session.Project.After! ).Any( style => style.Id == approved && style.Name == "Pasus Ћ" ),
            "The approved refactor suggestion did not create its named style" );
    }
}
