using Avalonia.Automation;
using Avalonia.LogicalTree;
using AvaloniaEdit.Editing;
using Vipl.BookProof.Navigation;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ValidationAndFind()
    {
        // cdcfcca8 and #648. A view-scoped snapshot must retain the target, completeness and settings in the status.
        Test( "Find summaries report target count truncation mode unmapped and unreadable sources before the active settings",
            () =>
        {
            var settings = new SourceSearchOptions( MatchCase: true );
            var snapshot = new SearchSnapshot( new EditingSession(), new Dictionary<BookSide, Book>(), new SourceSearchResult( [], true )
            {
                Unmapped = 2
            }, "Revision", [ "cover.xhtml" ] );
            var ( status, details ) = FindResults.Summary( snapshot, 3, false, settings );
            var expected = UiText.Format( UiText.FindResultsStatus, "Revision", 3, "+", UiText.FindRawResultMode ) + UiText.Format( UiText.FindUnmappedSuffix, 2 )
                + UiText.Format( UiText.FindUnreadableSuffix, 1 ) + UiText.Format( UiText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) );
            Check( status == expected && details == expected + "\ncover.xhtml" );
            var ( rendered, renderedDetails ) = FindResults.Summary( snapshot with
            {
                Result = new SourceSearchResult( [], false ),
                Skipped = []
            }, 0, true, settings );
            Check( rendered == renderedDetails && rendered == UiText.Format( UiText.FindResultsStatus, "Revision", 0, "", UiText.FindRenderedResultMode ) + UiText.Format( UiText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) ) );
        } );
        // Issue #164 (VALID-03): the Problems panel lists errors, warnings and suggestions with their rule, location and source
        // navigation, and keeps its selection and severity filter without a Studio window; the Find panel half came with the
        // same component extraction (e9e62d57). Issue #470: Step walks the listed problems in order and wraps at either end.
        // Issue #602 (the Review table consumes the registry's results): the panel lists the findings of a registry snapshot.
        Test( "Find and problem panels own selection filtering and metadata without a Studio window",
            () =>
        {
            var names = new NameScope();
            var commands = new List<string>();
            var changes = 0;
            var find = new FindPanel( names, ( _, title, _ ) => new Button
            {
                Content = title
            }, ( _, title, _ ) => new Button
            {
                Content = title
            } );
            find.Attach( () => changes ++, commands.Add );
            Check( !find.MoveSelection( 1 ) );
            var first = new FindPanelResult( "First", "one.xhtml", 1 );
            var second = new FindPanelResult( "Second", "two.xhtml", 2 );
            find.ShowResults( [ first, second ], "Two matches", "Result details" );
            Check( commands.Count == 0 && find.Selected is null );
            Check( find.MoveSelection( - 1 ) && find.Selected == second && commands.Count == 0 );
            find.Results.SelectedItem = first;
            Check( commands.SequenceEqual( new[] { "find-selected" } ) );
            find.ShowResults( [], "No matches" );
            Check( find.Selected is null && commands.Count == 1 && !find.MoveSelection( 1 ) );
            ( ( ComboBox ) names.Find( "StudioFindScope" )! ).SelectedIndex = 2;
            find.UpdateOptions();
            Check( !( ( Button ) names.Find( "StudioFindOptions" )! ).IsEnabled );
            find.FocusSource( true );
            find.Query = "word";
            Check( find is { Scope: 0, Rendered: false } && changes > 0 && ( ( Expander ) names.Find( "StudioReplacementTools" )! ).IsExpanded );
            var status = ( TextBlock ) names.Find( "StudioFindStatus" )!;
            Check( status.Text == "No matches" && AutomationProperties.GetName( status ) == "No matches" );
            var error = new InspectionRow( "Issues", "Rule", "Error finding", "one.xhtml", "Error" )
            {
                Source = new( BookSide.Revision, "one.xhtml", "<p>checked</p>" )
            };
            var warning = new InspectionRow( "Issues", "Rule", "Warning finding", "two.xhtml", "Warning" );
            InspectionRow? opened = null;
            var listed = 0;
            var context = new EditingSession();
            var problems = new ProblemsPanel( names, ( _, _ ) => new Border(), row => opened = row, () => listed ++ );
            var list = ( ListBox ) names.Find( "StudioProblems" )!;
            var open = ( Button ) names.Find( "StudioProblemOpenSource" )!;
            problems.Show( Results( new( version: 3, findings: [ warning, error ] ) ), new( version: 3 ), true );
            Check( list.ItemCount == 2 && Equals( list.Items[ 0 ], error ) );
            list.SelectedItem = error;
            Check( open.IsEnabled );
            problems.Show( Results( new( version: 4, findings: [ error, warning ] ) ), new( version: 4 ), true );
            Check( ReferenceEquals( list.SelectedItem, error ) && opened is null );
            Check( ReferenceEquals( problems.Step( 1 ), warning ) && ReferenceEquals( problems.Step( 1 ), error ) && ReferenceEquals( problems.Step( - 1 ), warning )
                && ReferenceEquals( problems.Step( 1 ), error ) && ReferenceEquals( list.SelectedItem, error ) && opened is null && listed == 2,
                "Stepping must follow the listed order, wrap at either end and leave opening the source to the window" );
            open.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Check( ReferenceEquals( opened, error ) );
            ( ( ComboBox ) names.Find( "StudioProblemFilter" )! ).SelectedIndex = 2;
            Check( list.ItemCount == 1 && ReferenceEquals( list.Items[ 0 ], warning ) && !open.IsEnabled );
            var failed = new ValidationCheck( failure: "Profile failed" );
            problems.Show( Results( failed ), failed, true );
            Check( list.ItemCount == 0 && ( ( TextBlock ) names.Find( "StudioProblemCounts" )! ).Text == "Validation failed · results unavailable" );
            Check( !problems.HasListedProblems && problems.Step( 1 ) is null && listed == 4, "With nothing listed there is nothing to step to" );
            return;

            FindingsSnapshot Results( ValidationCheck check ) =>
                FindingsSnapshot.ForValidation( new( FindingSource.Validation, FindingsInput.Of( context ), check.Version ), check );
        } );
        // Introduced by c55e95b0 "Separate analysis and operation ownership and bound committed history" (no issue cited):
        // background analysis keeps replacement protected and validation and draft editing responsive. Issue #470 moved its
        // blocking inspection into ValidationGate, which the validation cancel check shares.
        Test( "Background analysis protects replacement and leaves validation and draft editing responsive",
            () =>
        {
            using var gate = new ValidationGate();
            var analysis = gate.Analysis;
            var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "edit" ) );
            studio.Show();
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            Execute( studio, "view-code" );
            gate.Blocked = true;
            var replacement = studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) );
            try
            {
                WaitForUi( () => gate.Entered.IsSet );
                Check( !studio.DocumentHost.IsEffectivelyEnabled && !studio.LeftHost.IsEffectivelyEnabled && !studio.InspectorHost.IsEffectivelyEnabled );
            }
            finally
            {
                gate.Release.Set();
            }
            Pump( replacement );
            Check( studio.DocumentHost.IsEffectivelyEnabled && studio.LeftHost.IsEffectivelyEnabled && studio.InspectorHost.IsEffectivelyEnabled );
            gate.Entered.Reset();
            gate.Release.Reset();
            Execute( studio, "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var original = Snapshot( studio.Session.Project.After! );
            var before = analysis.ValidationRuns;
            gate.Blocked = true;
            var validation = studio.ExecuteAsync( "validation" );
            try
            {
                WaitForUi( () => gate.Entered.IsSet );
                var queued = false;
                Dispatcher.UIThread.Post( () => queued = true );
                WaitForUi( () => queued );
                Check( !validation.IsCompleted && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].IsEffectivelyEnabled );
                studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text = buffer.Draft + "<!-- typed during validation -->";
                Check( buffer.Modified && buffer.Draft.EndsWith( "<!-- typed during validation -->", StringComparison.Ordinal ) && analysis.ValidationRuns == before );
            }
            finally
            {
                gate.Release.Set();
            }
            Pump( validation );
            Check( analysis.ValidationRuns == before + 1 && buffer.Modified && Preserved( studio.Session.Project.After!, original ) );
        } );
        Test( "Validation scope identifies the committed version and never treats pending drafts as validated",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            studio.Session.MarkSaved();
            var scope = Find<TextBlock>( studio, "StudioValidationScope" );
            var summary = Find<TextBlock>( studio, "StudioInspectorValidation" );
            Check( scope.Text!.Contains( "project version " + studio.Session.ChangeVersion ) && scope.Text.Contains( "BookProof internal checks · EPUBCheck not run" ) && !scope.Classes.Contains( "studio-validation-stale" ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var valid = buffer.Draft;
            studio.Session.UpdateDraft( buffer, "<html><broken>" );
            Check( scope.Text!.Contains( "Drafts not validated" ) && scope.Text.Contains( "1 invalid" ) && summary.Text!.StartsWith( "Drafts not validated", StringComparison.Ordinal ) && scope.Classes.Contains( "studio-validation-stale" ) );
            Execute( studio, "validation" );
            Check( scope.Text!.Contains( "Drafts not validated" ) && buffer.Draft == "<html><broken>" );
            SaveLaidOutCapture( studio, "validation-pending-draft.png" );
            studio.Session.UpdateDraft( buffer, valid.Replace( "</body>", "<p id='duplicate'>One</p><p id='duplicate'>Two</p></body>" ) );
            Check( scope.Text!.Contains( "Drafts not validated" ) && !scope.Text.Contains( "1 invalid" ) );
            Execute( studio, "apply-drafts" );
            Check( buffer.Modified && scope.Classes.Contains( "studio-validation-stale" ) && scope.Text!.Contains( "Drafts not validated", StringComparison.Ordinal ),
                "Refused duplicate IDs were presented as a validated committed version" );
            Check( studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == valid,
                "Refusing duplicate IDs changed the committed resource" );
            studio.Session.UpdateDraft( buffer, buffer.Draft.Replace( "id='duplicate'>Two", "id='unique'>Two", StringComparison.Ordinal ) );
            Execute( studio, "apply-drafts" );
            Check( !scope.Classes.Contains( "studio-validation-stale" ) && scope.Text!.Contains( "project version " + studio.Session.ChangeVersion ) && !scope.Text.Contains( "Drafts not validated" ) );
            Check( Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().All( row => row.Name != "Duplicate ID" )
                && studio.Commands[ "export" ].All( command => command.IsEnabled ),
                "Repaired drafts did not receive fresh validation" );
        } );
        Test( "Validation problems filter severities and open exact duplicate source ranges while retaining other drafts",
            () =>
        {
            InspectionRow[]? injected = null;
            var analysis = new ReviewAnalysis( project => injected ?? ReviewAnalysis.Inspect( project ) );
            var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "edit" ) );
            studio.Show();
            var book = NavigationBook();
            var source = book.GetDocumentSource( "second.xhtml" ).Replace( "</body>", "<p id='duplicate-problem'>😀 One</p>\r\n<p id='duplicate-problem' data-check='x'>Two</p><p hidden='hidden'>Hidden</p></body>" );
            const string cssPath = "problem.css";
            source = source.Replace( "</head>", "<link rel='stylesheet' href='problem.css'/></head>" );
            AddManifestResource( book, "problem-css", cssPath, "text/css", "p.unused-problem{display:none}" );
            Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var baseline = Snapshot( book );
            var other = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( other, other.Draft + "<!-- unrelated pending draft -->" );
            var draft = other.Draft;
            Execute( studio, "validation" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            var filter = Find<ComboBox>( studio, "StudioProblemFilter" );
            Check( Find<TextBlock>( studio, "StudioProblemCounts" ).Text!.Contains( "suggestions" ) );
            filter.SelectedIndex = 1;
            Check( list.Items.OfType<InspectionRow>().All( row => row.Severity == "Error" ) );
            var duplicate = list.Items.OfType<InspectionRow>().Single( row => row.Name == "Duplicate ID" );
            list.SelectedItem = duplicate;
            Check( studio.State.ActivePath == "book.xhtml", "Browsing problems must not steal editor focus" );
            list.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Pump( studio.ProblemNavigationTask );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( editor.SelectedText == "<p id='duplicate-problem' data-check='x'>" && editor.CaretOffset == source.IndexOf( "<p id='duplicate-problem' data-check", StringComparison.Ordinal ) + editor.SelectionLength && editor.IsKeyboardFocusWithin );
            Check( other.Draft == draft && other.Modified && Preserved( book, baseline ) && list.SelectedItem is InspectionRow { Name: "Duplicate ID" } );
            Check( ReferenceEquals( list.SelectedItem, list.Items.OfType<InspectionRow>().Single( row => row.Name == "Duplicate ID" ) ), "The retained selection must belong to the current validation snapshot" );
            filter.SelectedIndex = 2;
            Check( list.ItemCount > 0 && list.Items.OfType<InspectionRow>().All( row => row.Severity == "Warning" ) );
            var css = list.Items.OfType<InspectionRow>().First( row => row is { Name: "CSS hides content", Source.Path: cssPath } );
            list.SelectedItem = css;
            Find<Button>( studio, "StudioProblemOpenSource" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.ProblemNavigationTask );
            Check( studio.State.ActivePath == cssPath && !studio.Views[ BookSide.Revision ].Editors[ cssPath ].IsReadOnly && studio.GlobalStatus.Text!.Contains( "no exact range" ) && other.Draft == draft );
            filter.SelectedIndex = 3;
            Check( list.ItemCount == 0 && !Find<Button>( studio, "StudioProblemOpenSource" ).IsEnabled );
            var suggestion = new InspectionRow( "Issues", "Manual inspection", "Inspect the unusual layout", "Whole book", "Info", "Keep the source unchanged until reviewed." );
            injected = [ suggestion ];
            Execute( studio, "validation" );
            filter.SelectedIndex = 0;
            studio.UpdateLayout();
            Check( list.ItemCount == 1 && list.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == "Suggestion" ) );
            list.SelectedItem = suggestion;
            // Issue #464: touching the row's details must leave it selected without opening its source.
            var details = list.GetVisualDescendants().OfType<Expander>().Single();
            var navigation = studio.ProblemNavigationTask;
            Check( !DoubleTapFinding( studio, details ) && ReferenceEquals( studio.ProblemNavigationTask, navigation ) &&
                   ReferenceEquals( list.SelectedItem, suggestion ), "Double-tapping the details opened the selected finding" );
            // Issue #464 (keyboard activation): an Enter event inside the row's details must stay with that control.
            details.IsExpanded = true;
            studio.UpdateLayout();
            var detailText = details.GetVisualDescendants().OfType<SelectableTextBlock>().Single();
            var status = studio.GlobalStatus.Text;
            detailText.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Enter
            } );
            Check( studio.GlobalStatus.Text == status && ReferenceEquals( list.SelectedItem, suggestion ),
                "Enter from the details opened the finding" );
            Pump( studio.NavigateProblemAsync( suggestion ) );
            Check( studio.GlobalStatus.Text!.Contains( "book-wide" ) && other.Draft == draft );
            injected = null;
            Execute( studio, "validation" );
            Check( !list.Items.OfType<InspectionRow>().Contains( suggestion ) );
            studio.CloseTestSession();
        } );
        // Issue #470 (previous/next issue navigation, 15bbcdc3): previous and next step through the validation problems that
        // the severity filter lists, wrap at either end and open each problem's exact source as Enter does; with nothing
        // listed both commands are unavailable. Its book setup is shared with the Validation ribbon check.
        Test( "Previous and next validation problem follow the severity filter, wrap and open the exact source",
            () =>
        {
            var studio = ShowValidationStudio( new ReviewAnalysis( ReviewAnalysis.Inspect ) );
            Check( studio.CommandUnavailable( "problem-next" ) == UiText.NoValidationProblemsListed, "Problem navigation must wait for listed problems" );
            LoadSecondChapterProblems( studio, "<p id='twice'>One</p><p id='twice' class='a'>Two</p><p id='again'>Three</p><p id='again' class='b'>Four</p>" );
            Execute( studio, "validation" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            var filter = Find<ComboBox>( studio, "StudioProblemFilter" );
            filter.SelectedIndex = 1;
            var errors = list.Items.OfType<InspectionRow>().ToArray();
            Check( errors.Count( row => row.Name == "Duplicate ID" ) == 2 && studio.CommandUnavailable( "problem-next" ) is null
                && studio.Commands[ "problem-next" ].All( control => control.IsEnabled ),
                "Both duplicate IDs must be listed and navigable" );
            foreach ( var expected in errors )
            {
                Execute( studio, "problem-next" );
                Pump( studio.ProblemNavigationTask );
                Check( ReferenceEquals( list.SelectedItem, expected ), "Next problem must select the listed problems in order" );
                if ( expected.Source is not { Offset: { } offset } exact )
                {
                    continue;
                }

                var editor = studio.Views[ BookSide.Revision ].Editors[ exact.Path ];
                Check( studio.State.ActivePath == exact.Path && editor.SelectionStart == offset && editor.SelectionLength == exact.Length,
                    "Next problem must open the exact source of " + expected.Name );
            }

            Execute( studio, "problem-next" );
            Check( ReferenceEquals( list.SelectedItem, errors[ 0 ] ), "Next problem must wrap to the first listed problem" );
            Execute( studio, "problem-previous" );
            Check( ReferenceEquals( list.SelectedItem, errors[ ^ 1 ] ), "Previous problem must wrap to the last listed problem" );
            filter.SelectedIndex = 3;
            Check( list.ItemCount == 0 && studio.CommandUnavailable( "problem-previous" ) == UiText.NoValidationProblemsListed
                && studio.Commands[ "problem-next" ].All( control => !control.IsEnabled ), "An empty filter must leave nothing to step through" );
        } );
        // Issue #470 (shared contextual validation ribbon): every checking workspace reaches one validation state through the
        // same ribbon, with its severity counter, filter, previous and next, profile and report; the internal checks, the
        // active source's syntax, the accessibility audit, EPUBCheck and the print preflight stay separate commands, and the
        // missing EPUBCheck backend is explicit instead of passing the book.
        Test( "The shared Validation ribbon counts filters and steps through one validation state in each checking workspace and never passes EPUBCheck",
            () =>
        {
            var ( studio, analysis ) = ShowInspectingStudio();
            ResizeStudio( studio, 1440 );
            Check( studio.CommandUnavailable( "problem-filter-errors" ) == ControlsText.OpenARevisionEPUBFirst && studio.CommandUnavailable( "validation-epubcheck" ) == UiText.EpubCheckUnavailable,
                "The Validation ribbon commands must say why they wait for a revision" );
            var book = LoadSecondChapterProblems( studio, "<p id='twice'>One</p><p id='twice' class='a'>Two</p>" );
            var bytes = Snapshot( book );
            var validationTab = Tab( StudioRibbonTab.Validation );
            Check( !validationTab.IsVisible, "Edit keeps validation in its EPUB ribbon and does not show the shared Validation ribbon" );

            Execute( studio, "workspace-structure", "validation" );
            Check( validationTab.IsVisible, "Structure does not show the Validation ribbon" );
            studio.Ribbon.SelectedItem = validationTab;
            Dispatcher.UIThread.RunJobs();
            var placed = validationTab.GetLogicalDescendants().OfType<Control>().Select( control => control.Tag ).OfType<string>().ToHashSet( StringComparer.Ordinal );
            string[] checks = [ "validation", "validate-active-source", "accessibility-audit", "validation-epubcheck", "print-preflight", "focus-validation", "problem-previous", "problem-next" ];
            Check( checks.All( placed.Contains ), "The Validation ribbon lacks " + string.Join( ", ", checks.Where( id => !placed.Contains( id ) ) ) );
            var counter = Find<TextBlock>( studio, "StudioValidationCounter" );
            var counts = analysis.Validation.Counts;
            Check( counts.Errors >= 1 && counter.Text == UiText.Format( UiText.ValidationCounts, counts.Errors, counts.Warnings ) && !counter.Classes.Contains( "studio-validation-stale" ),
                "The ribbon counter does not count the current validation: " + counter.Text );

            // The severity filter of the ribbon is the Problems panel's own filter, and the steps follow it.
            var filter = Find<ComboBox>( studio, "StudioProblemFilter" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            Execute( studio, "problem-filter-errors" );
            var menu = OpenRibbonMenu( validationTab, "problem-filter-errors" );
            Check( filter.SelectedIndex == 1 && MenuChecked( studio, "problem-filter-errors" ) && !MenuChecked( studio, "problem-filter-all" )
                && list.ItemCount == counts.Errors && list.Items.OfType<InspectionRow>().All( row => row.Level == FindingLevel.Error ),
                "The ribbon's severity filter did not list only errors" );
            menu.Flyout!.Hide();
            Execute( studio, "problem-next" );
            Pump( studio.ProblemNavigationTask );
            Check( list.SelectedItem is InspectionRow { Level: FindingLevel.Error } && ReferenceEquals( list.SelectedItem, list.Items[ 0 ] ), "Next problem does not follow the ribbon's filter" );
            // Issue #604 (commands no test named): the warning and suggestion filters select their own level in the panel.
            foreach ( var ( command, index, level ) in new[]
            {
                ( "problem-filter-warnings", 2, FindingLevel.Warning ), ( "problem-filter-suggestions", 3, FindingLevel.Suggestion )
            } )
            {
                Execute( studio, command );
                Check( filter.SelectedIndex == index && list.Items.OfType<InspectionRow>().All( row => row.Level == level )
                    && list.ItemCount == analysis.Validation.Issues.Count( issue => issue.Level == level ),
                    command + " did not list only its own severity" );
            }

            Execute( studio, "problem-filter-all" );
            Check( filter.SelectedIndex == 0 && list.ItemCount == analysis.Validation.Issues.Length, "Every severity was not listed again" );

            // EPUBCheck is not included: the command explains it and never records a validation or a pass.
            var runs = analysis.ValidationRuns;
            var check = analysis.Validation;
            Check( studio.Commands[ "validation-epubcheck" ].All( control => !control.IsEnabled ), "EPUBCheck must be unavailable without its backend" );
            Execute( studio, "validation-epubcheck" );
            Check( studio.GlobalStatus.Text == UiText.EpubCheckUnavailable && analysis.ValidationRuns == runs && ReferenceEquals( analysis.Validation, check ),
                "EPUBCheck reported a result it did not compute" );
            Check( studio.CommandUnavailable( "report" ) is null && studio.CommandUnavailable( "validation-epub2" ) is null, "The ribbon's report and profile commands are not available for a current result" );

            // A draft makes the shared counter stale in every workspace until it is applied and validated.
            var ( buffer, pending ) = AppendPendingDraft( studio, "<!-- pending validation ribbon draft -->" );
            Check( counter.Text == UiText.ValidationDraftsUnvalidated && counter.Classes.Contains( "studio-validation-stale" ), "A pending draft was counted as validated" );
            foreach ( var ( workspace, first ) in new[]
            {
                ( "workspace-review", false ), ( "workspace-publishing", false ), ( "workspace-automation", false ), ( "workspace-accessibility", true )
            } )
            {
                Execute( studio, workspace );
                Check( validationTab.IsVisible && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Validation ) == first,
                    workspace + " does not show the shared Validation ribbon as its V17 context places it" );
            }
            Execute( studio, "workspace-print" );
            Check( !validationTab.IsVisible, "Print shows the optional Validation ribbon before it is chosen" );
            studio.Ribbon.SelectedItem = validationTab;
            Dispatcher.UIThread.RunJobs();
            Check( validationTab.IsVisible && counter.Text == UiText.ValidationDraftsUnvalidated, "Print does not open the optional Validation ribbon with the shared state" );
            Check( buffer.Modified && buffer.Draft == pending && Preserved( book, bytes ),
                "The Validation ribbon changed the draft or the book" );
            studio.CloseTestSession();
            return;
            TabItem Tab( StudioRibbonTab kind ) => RibbonTab( studio, kind );
        } );
        // Issue #470 (independent contexts): Structure and Review filter one validation result independently, and Next
        // follows the active context after returning to a workspace without rerunning validation or editing its source.
        Test( "Validation workspaces restore their own severity category and search filters for shared results",
            () =>
        {
            var ( studio, analysis ) = ShowInspectingStudio();
            var book = LoadSecondChapterProblems( studio, "<p id='twice'>One</p><p id='twice' style='color:red'>Two</p>" );
            var bytes = Snapshot( book );
            Execute( studio, "workspace-structure", "validation", "problem-filter-errors", "problem-category-links-ids" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            var severity = Find<ComboBox>( studio, "StudioProblemFilter" );
            var category = Find<ComboBox>( studio, "StudioProblemCategoryFilter" );
            var search = Find<TextBox>( studio, "StudioProblemsSearch" );
            search.Text = "second.xhtml";
            Dispatcher.UIThread.RunJobs();
            var runs = analysis.ValidationRuns;
            Check( list.Items.OfType<InspectionRow>().Any() );

            Execute( studio, "workspace-review" );
            Check( severity.SelectedIndex == 0 && category.SelectedIndex == 0 && string.IsNullOrEmpty( search.Text )
                && list.ItemCount == analysis.Validation.Issues.Length, "Review inherited Structure's filters" );
            Execute( studio, "problem-filter-warnings", "problem-category-css" );
            search.Text = "no-matching-resource.xhtml";
            Dispatcher.UIThread.RunJobs();
            Check( list.ItemCount == 0 && studio.CommandUnavailable( "problem-next" ) == UiText.NoValidationProblemsListed );

            Execute( studio, "workspace-structure", "problem-next" );
            Pump( studio.ProblemNavigationTask );
            Check( severity.SelectedIndex == 1 && category.SelectedItem?.ToString() == UiText.Caption( ValidationRuleFamily.LinksAndIds )
                && search.Text == "second.xhtml" && list.SelectedItem is InspectionRow { Family: ValidationRuleFamily.LinksAndIds, Level: FindingLevel.Error, Source.Path: "second.xhtml" },
                "Structure did not restore its filters or navigate to the filtered problem" );
            Execute( studio, "workspace-review" );
            Check( severity.SelectedIndex == 2 && category.SelectedItem?.ToString() == UiText.Caption( ValidationRuleFamily.Css )
                && search.Text == "no-matching-resource.xhtml" && list.ItemCount == 0 && analysis.ValidationRuns == runs && Preserved( book, bytes ),
                "Review did not restore its filters or switching workspaces changed the validation input" );
            studio.CloseTestSession();
        } );
        // #646 and #470: every Findings category command reaches the shared filter without running validation again.
        Test( "Validation ribbon commands select each Findings category and reset without changing the report",
            () =>
        {
            var ( studio, analysis ) = ShowInspectingStudio();
            Check( ValidationCategoryCommands.Ids.All( id => studio.CommandUnavailable( id ) == ControlsText.OpenARevisionEPUBFirst ) );
            var book = LoadSecondChapterProblems( studio, "<p id='duplicate'>One</p><p id='duplicate' hidden='hidden'>Two</p>" );
            var bytes = Snapshot( book );
            Execute( studio, "validation" );
            var report = analysis.Validation;
            var runs = analysis.ValidationRuns;
            var category = Find<ComboBox>( studio, "StudioProblemCategoryFilter" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            Check( report.Issues.Length > 0 );
            foreach ( var ( id, family ) in ValidationCategoryCommands.Commands.Reverse() )
            {
                Execute( studio, id );
                var position = family is { } value ? ProblemsPanel.FilteredFamilies.IndexOf( value ) + 1 : 0;
                Check( category.SelectedIndex == position, id );
                var expected = report.Issues.Where( row => family is null || row.Family == family ).OrderBy( row => row.Level );
                Check( list.Items.OfType<InspectionRow>().SequenceEqual( expected ), id );
            }
            Check( analysis.ValidationRuns == runs && ReferenceEquals( report, analysis.Validation ) && Preserved( book, bytes ) );
            studio.CloseTestSession();
        } );
        // Issue #470 (category/severity counters, filter, accessibility): the ribbon counts the shared validation by rule family
        // beside its severity counter, and its category filter drives the Problems panel's category filter, which combines
        // with the severity filter for the list and for previous and next; both are named and work from the keyboard, the
        // counter turns stale with a draft, and neither the draft nor the book changes.
        Test( "The Validation ribbon counts problems by category and its category filter combines with the severity filter",
            () =>
        {
            var ( studio, analysis ) = ShowInspectingStudio();
            Check( studio.CommandUnavailable( "problem-category-css" ) == ControlsText.OpenARevisionEPUBFirst, "The category filter must wait for a revision" );
            var book = LoadSecondChapterProblems( studio, "<p id='twice'>One</p><p id='twice' style='color:red'>Two</p><p hidden='hidden'>Hidden</p>" );
            var bytes = Snapshot( book );
            Execute( studio, "workspace-structure", "validation" );
            var validationTab = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Validation ) );
            studio.Ribbon.SelectedItem = validationTab;
            Dispatcher.UIThread.RunJobs();

            var families = analysis.Validation.FamilyCounts;
            var counter = Find<TextBlock>( studio, "StudioValidationCategoryCounter" );
            var expected = string.Join( " · ", families.Select( count => UiText.Format( UiText.ValidationFamilyCount, UiText.Caption( count.Family ), count.Count ) ) );
            Check( families.Select( count => count.Family ).Contains( ValidationRuleFamily.LinksAndIds ) && families.Select( count => count.Family ).Contains( ValidationRuleFamily.Css )
                && families.Select( count => count.Family ).Contains( ValidationRuleFamily.Markup ) && counter.IsVisible && counter.Text == expected
                && AutomationProperties.GetName( counter ) == UiText.Format( UiText.ValidationFamilyCountsName, expected ) && !counter.Classes.Contains( "studio-validation-stale" ),
                "The category counter does not count the current validation by rule family: " + counter.Text );
            var menu = OpenRibbonMenu( validationTab, "problem-category-css" );
            var offered = ( ( MenuFlyout ) menu.Flyout! ).Items.OfType<MenuItem>().Select( item => ( string ) item.Tag! ).ToArray();
            Check( AutomationProperties.GetName( menu ) == UiText.RibbonProblemCategory && offered.SequenceEqual( ValidationCategoryCommands.Ids )
                && ValidationCategoryCommands.Commands.Where( command => command.Family is not null ).Select( command => command.Family!.Value ).SequenceEqual( ProblemsPanel.FilteredFamilies ),
                "The category menu is not named or does not offer one command for each filtered rule family" );

            // The ribbon's category filter is the panel's own, and it combines with the severity filter.
            var category = Find<ComboBox>( studio, "StudioProblemCategoryFilter" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            menu.Flyout!.Hide();
            Execute( studio, "problem-category-css" );
            menu.Flyout.ShowAt( menu );
            Dispatcher.UIThread.RunJobs();
            Check( category.SelectedIndex == 2 && MenuChecked( studio, "problem-category-css" ) && !MenuChecked( studio, ValidationCategoryCommands.All )
                && Listed().Length == analysis.Validation.Issues.Count( row => row.Family == ValidationRuleFamily.Css ) && Listed().All( row => row.Family == ValidationRuleFamily.Css ),
                "The ribbon's category filter did not list only CSS problems" );
            menu.Flyout.Hide();
            Execute( studio, "problem-category-links-ids", "problem-filter-errors" );
            var errors = analysis.Validation.Issues.Where( row => row is { Family: ValidationRuleFamily.LinksAndIds, Level: FindingLevel.Error } ).ToArray();
            Check( errors.Length > 0 && Listed().Length == errors.Length && Listed().All( errors.Contains ), "The category and severity filters did not combine" );
            Execute( studio, "problem-next" );
            Pump( studio.ProblemNavigationTask );
            Check( list.SelectedItem is InspectionRow { Family: ValidationRuleFamily.LinksAndIds, Level: FindingLevel.Error }, "Next problem does not follow both filters" );
            Execute( studio, "problem-category-markup" );
            Check( Listed().Length == 0 && studio.CommandUnavailable( "problem-next" ) == UiText.NoValidationProblemsListed,
                "Hidden content is a warning, so no markup error may be listed or stepped to" );
            Execute( studio, "problem-filter-all" );
            Check( Listed().Length > 0 && Listed().All( row => row.Family == ValidationRuleFamily.Markup ) && studio.CommandUnavailable( "problem-next" ) is null,
                "Every severity of the chosen category was not listed again" );

            // The panel's category filter is named and moves with the arrow keys like the severity filter.
            Check( AutomationProperties.GetName( category ) == UiText.FilterValidationProblemsByCategory, "The category filter has no accessible name" );
            Execute( studio, ValidationCategoryCommands.All );
            category.Focus();
            category.RaiseEvent( new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent,
                Key = Key.Down
            } );
            Dispatcher.UIThread.RunJobs();
            Check( category.SelectedIndex == 1 && Listed().Length > 0 && Listed().All( row => row.Family == ValidationRuleFamily.LinksAndIds ),
                "Choosing the next category with the arrow key did not list it" );
            Execute( studio, ValidationCategoryCommands.All );
            Check( Listed().Length == analysis.Validation.Issues.Length, "Every category was not listed again" );

            // A draft outdates the category counter with the severity counter, and the filters changed neither the draft nor the book.
            var ( buffer, pending ) = AppendPendingDraft( studio, "<!-- pending category draft -->" );
            Check( Preserved( book, bytes ) && buffer.Draft == pending && counter.Classes.Contains( "studio-validation-stale" )
                && Find<TextBlock>( studio, "StudioValidationCounter" ).Classes.Contains( "studio-validation-stale" ),
                "A pending draft left the category counter current, or the category filter changed the draft or the book" );
            studio.CloseTestSession();
            return;
            InspectionRow[] Listed() => [ .. list.Items.OfType<InspectionRow>() ];
        } );
        // Issue #470 (run/cancel, stale results invalidation, no false pass): Cancel stops the running validation from the
        // Validation ribbon although that run holds the command router; the last completed result stays listed with its own
        // stale state, the cancelled run records nothing, and a later run validates normally. Issue #470 (Cancel in the EPUB
        // ribbon's Validation group): the same command is placed in both ribbons, and Edit cancels from its EPUB placement.
        // Issue #602 (stale and cancelled runs): the blocked, outdated run now starts through the gate's one owner of that setup.
        Test( "Cancel validation stops the running check keeps the last completed result and never presents a stale result as current",
            () =>
        {
            using var gate = new ValidationGate();
            var analysis = gate.Analysis;
            var studio = ShowValidationStudio( analysis );
            var book = LoadSecondChapterProblems( studio, "<p id='cancel-twice'>One</p><p id='cancel-twice'>Two</p>" );
            Execute( studio, "validation" );
            var bytes = Snapshot( book );
            var completed = analysis.Validation;
            var runs = analysis.ValidationRuns;
            var counter = Find<TextBlock>( studio, "StudioValidationCounter" );
            var list = Find<ListBox>( studio, "StudioProblems" );
            Check( completed.Counts.Errors > 0 && studio.CommandUnavailable( "validation-cancel" ) == UiText.NoValidationRunning
                && studio.Commands[ "validation-cancel" ].All( control => !control.IsEnabled ), "Cancel must wait for a running validation" );
            var placements = studio.Commands[ "validation-cancel" ].ToLookup( control => control.GetLogicalAncestors().OfType<TabItem>().FirstOrDefault()?.Tag );
            var epubCancel = placements[ StudioRibbonTab.Epub ].OfType<Button>().Single();
            Check( placements[ StudioRibbonTab.Validation ].Any() && AutomationProperties.GetName( epubCancel ) == UiText.CancelRunningValidation,
                "Cancel must be one command placed in the Validation ribbon and, with its name, in the EPUB ribbon" );

            var validation = gate.StartOutdatedValidation( studio );
            try
            {
                WaitForUi( () => gate.Entered.IsSet );
                Check( !validation.IsCompleted && studio.CommandUnavailable( "validation-cancel" ) is null && studio.Commands[ "validation-cancel" ].All( control => control.IsEnabled ),
                    "Cancel is not available while validation runs" );
                // #646 and #470 (914ca121). Interrupt the running check without replacing the router's pending command.
                var pending = studio.CommandTask;
                epubCancel.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                WaitForUi( () => studio.GlobalStatus.Text == UiText.ValidationCanceled );
                Check( ReferenceEquals( studio.CommandTask, pending ) );
                Check( studio.GlobalStatus.Text == UiText.ValidationCanceled && studio.CommandUnavailable( "validation-cancel" ) == UiText.NoValidationRunning
                    && !Find<StackPanel>( studio, "StudioWork" ).IsVisible, "Cancel did not stop the reported validation" );
                Check( counter.Text == UiText.ValidationStale && counter.Classes.Contains( "studio-validation-stale" ),
                    "A cancelled validation presented the result of the earlier profile as current: " + counter.Text );
            }
            finally
            {
                gate.Release.Set();
            }
            Pump( validation );
            Check( analysis.ValidationRuns == runs && ReferenceEquals( analysis.Validation, completed ) && list.Items.OfType<InspectionRow>().All( completed.Issues.Contains )
                && counter.Text == UiText.ValidationStale,
                "The cancelled run recorded a result" );
            Check( studio.GlobalStatus.Text == UiText.ValidationCanceled && Preserved( book, bytes ), "The cancelled run changed the status or the book" );

            gate.Blocked = false;
            Execute( studio, "validation" );
            Check( analysis.ValidationRuns == runs + 1 && !ReferenceEquals( analysis.Validation, completed ) && !counter.Classes.Contains( "studio-validation-stale" ),
                "Validation after a cancel did not run normally" );
        } );
        Test( "Validation source navigation refuses changed drafts stale profiles and replaced snapshots and opens removed original markers read only",
            () =>
        {
            var original = NavigationBook();
            var revision = NavigationBook();
            var originalSource = original.GetDocumentSource( "book.xhtml" );
            Pump( original.ReplaceDocumentSourceAsync( "book.xhtml", originalSource.Replace( "</body>", "<span id='removed-problem-page' role='doc-pagebreak' aria-label='ProblemPage'></span></body>" ) ) );
            var source = revision.GetDocumentSource( "second.xhtml" ).Replace( "</body>", "<p id='problem-id'>One</p><p id='problem-id'>Two</p></body>" );
            Pump( revision.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
            var studio = OpenBooks( original, revision );
            var list = Find<ListBox>( studio, "StudioProblems" );
            var duplicate = list.Items.OfType<InspectionRow>().Single( row => row.Name == "Duplicate ID" );
            var buffer = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html>invalid pending problem draft" );
            var active = studio.State.ActivePath;
            Pump( studio.NavigateProblemAsync( duplicate ) );
            Check( studio.State.ActivePath == active && buffer.Draft == "<html>invalid pending problem draft" && studio.GlobalStatus.Text!.Contains( "pending draft" ) );
            studio.Session.UpdateDraft( buffer, source );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = Without( profile.AllowedElements, "p" )
            } );
            Pump( studio.NavigateProblemAsync( duplicate ) );
            Check( studio.GlobalStatus.Text!.Contains( "stale" ) );
            Execute( studio, "validation" );
            Pump( studio.NavigateProblemAsync( duplicate ) );
            Check( studio.GlobalStatus.Text!.Contains( "stale" ) );
            var removed = list.Items.OfType<InspectionRow>().Single( row => row is { Name: "Page marker removed", Value: "ProblemPage" } );
            var bytes = Snapshot( original );
            Pump( studio.NavigateProblemAsync( removed ) );
            var editor = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            Check( studio.State.ActiveSide == BookSide.Original && editor.IsReadOnly && editor.SelectedText.Contains( "id='removed-problem-page'" ) && Preserved( original, bytes ) && buffer.Draft == source );
        } );
        // Issue #470: a Validation result must not reclaim the editor after the reader activates another source.
        Test( "Opening a Validation finding keeps the source activated during refresh",
            () =>
        {
            using var gate = new ValidationGate();
            var source = AuditedSource.Replace( "<h1>Title</h1><p>", "<h1 id='duplicate'>Title</h1><p id='duplicate'>", StringComparison.Ordinal );
            var studio = OpenFindingsNavigationStudio( gate.Analysis, source );
            var row = Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().Single( item => item.Name == "Duplicate ID" );
            var session = studio.Session;
            var originalPath = session.Project.Before!.Documents[ 0 ].Path;
            gate.Blocked = true;
            // Hold the analysis worker. A comparison-only refresh reuses the published Validation rows once it acquires it.
            var inspection = gate.Analysis.PrepareAsync( session.Project, session.ChangeVersion, forceValidation: true );
            var navigation = Task.CompletedTask;
            gate.WhilePaused( inspection,
                () =>
            {
                var options = session.Project.Options;
                session.ChangeComparisonOptions( options with
                {
                    IgnoreWhitespace = !options.IgnoreWhitespace
                } );
                navigation = studio.NavigateProblemAsync( row );
                Check( !navigation.IsCompleted, "Validation navigation did not wait for the analysis worker" );
                studio.ActivateBookSource( BookSide.Original, originalPath );
            } );
            Pump( navigation );
            var status = studio.GlobalStatus.Text ?? "";
            Check( studio.State.ActiveSide == BookSide.Original && studio.State.ActivePath == originalPath && studio.State.Editor == EditorView.Design &&
                status != UiText.ThisElementHasNoVisibleDesignBlockUseCode &&
                status != UiText.Format( UiText.LocationSelected, BookSide.Revision, "book.xhtml", "" ) &&
                !status.EndsWith( UiText.CheckedSourceSelectedSuffix, StringComparison.Ordinal ),
                "The superseded Validation finding restored its location or reclaimed the editor" );
            studio.CloseTestSession();
        } );
        Test( "Validation failure clears result counters and a successful retry restores the real result",
            () =>
        {
            var studio = OpenStudio( "edit" );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = null!
            } );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var scope = Find<TextBlock>( studio, "StudioValidationScope" );
            var summary = Find<TextBlock>( studio, "StudioInspectorValidation" );
            Check( scope.Text!.StartsWith( "Validation failed", StringComparison.Ordinal ) && scope.Text.Contains( "AllowedElements" ) && !scope.Text.Contains( "0 errors" ) && summary.Text == "Validation failed · results unavailable" && Find<TextBlock>( studio, "StudioProblemCounts" ).Text == "Validation failed · results unavailable" );
            Check( Find<ListBox>( studio, "StudioProblems" ).ItemCount == 0 && studio.Commands[ "export" ].All( c => !c.IsEnabled ) && studio.SearchCommandsFor( "export" ).Single( c => c.Id == "export" ).DisabledReason!.Contains( "Validation failed" ) );
            studio.Session.ChangeValidationProfile( new ValidationProfile() );
            Execute( studio, "validation" );
            Check( scope.Text!.Contains( "Committed revision" ) && !scope.Text.Contains( "failed" ) && !scope.Classes.Contains( "studio-validation-stale" ) && studio.Commands[ "export" ].All( c => c.IsEnabled ) );
        } );
        Test( "Validation includes original semantic audit and marks profile changes stale before retry",
            () =>
        {
            var original = Sample( "revision.epub" );
            var revision = Task.Run( () => Book.LoadBytesAsync( "changed.epub", [ .. original.OriginalContent ] ) ).GetAwaiter().GetResult();
            var document = revision.Documents[ 0 ];
            document.Dom.QuerySelectorAll( "[role='doc-pagebreak']" ).First().Remove();
            Check( document.Dirty );
            var studio = OpenBooks( original, revision );
            var scope = Find<TextBlock>( studio, "StudioValidationScope" );
            Check( scope.Text!.Contains( "original semantic audit" ) && ListsProblem( r => r is { Name: "Page marker removed", Severity: "Error" } ) );
            ChangeProfile( studio, profile => profile with
            {
                AllowedElements = Without( profile.AllowedElements, "p" )
            } );
            Check( scope.Text!.Contains( "Stale results" ) && scope.Classes.Contains( "studio-validation-stale" ) );
            Execute( studio, "validation" );
            Check( !scope.Text!.Contains( "Stale results" ) && ListsProblem( r => r is { Name: "Unapproved element", Value: "<p>" } ) );
            Check( original.Resources[ "book.xhtml" ].SequenceEqual( Sample( "revision.epub" ).Resources[ "book.xhtml" ] ) );
            return;

            // Shared by the audit and retry checks of this test: one owner for asking whether the Problems list holds a
            // row the caller describes, required by the duplicate-code gate (scripts/check_clones.py);
            // owner request 2026-12-06 to refactor instead of extending the test clone list.
            bool ListsProblem( Func<InspectionRow, bool> describes ) => Find<ListBox>( studio, "StudioProblems" ).Items.OfType<InspectionRow>().Any( describes );
        } );

        Test( "Find scopes distinguish the current original from complete revision drafts and open the actual source",
            () =>
        {
            var studio = OpenStudio();
            var original = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            RunFind( studio, "Shared title", 0 );
            var results = Find<ListBox>( studio, "StudioFindResults" );
            Check( results.ItemCount == 2 && results.Items.OfType<FindPanelResult>().All( r => r.Target is SourceSearchMatch { Document: { Side: BookSide.Original, ReadOnly: true } } ) );
            Check( Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "Current document · Original · second.xhtml" ) );
            Execute( studio, "find-next" );
            Check( studio.Views[ BookSide.Original ].Editors.ContainsKey( "second.xhtml" ),
                $"Find navigation: {studio.GlobalStatus.Text}; {studio.State.ActiveSide}/{studio.State.ActivePath}/{studio.State.Editor}; selected={results.SelectedIndex}" );
            var editor = studio.Views[ BookSide.Original ].Editors[ "second.xhtml" ];
            Check( editor.IsReadOnly && editor.Text.Substring( editor.SelectionStart, editor.SelectionLength ) == "Shared title" );
            var buffer = RewriteDraft( studio, "second.xhtml", "Shared title", "Revision draft target" );
            var draft = buffer.Draft;
            RunFind( studio, "Revision draft target", 1 );
            Check( results.ItemCount == 2 && results.Items.OfType<FindPanelResult>().All( r => r.Target is SourceSearchMatch { Document: { Side: BookSide.Revision, Path: "second.xhtml" } } ) );
            Check( studio.State.ActiveSide == BookSide.Original && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.StartsWith( "Revision EPUB", StringComparison.Ordinal ) );
            Execute( studio, "find-next" );
            editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( !editor.IsReadOnly && editor.Text.Substring( editor.SelectionStart, editor.SelectionLength ) == "Revision draft target" && buffer.Modified && buffer.Draft == draft && studio.State.Scope == BookViewScope.CurrentHtml );
            Check( original.Resources[ "second.xhtml" ].SequenceEqual( NavigationBook().Resources[ "second.xhtml" ] ) );
            studio.UpdateLayout();
            Check( results.Bounds.Height >= 64, "The Find result list is not tall enough to read its rows" );
            SaveLaidOutCapture( studio, "find-source-scopes.png" );
        } );
        Test( "Find Changes scope uses committed excerpts and the visible review filter",
            () =>
        {
            var studio = StartupDemo();
            RunFind( studio, "error", 2 );
            var results = Find<ListBox>( studio, "StudioFindResults" );
            Check( results.ItemCount > 0 && results.Items.OfType<FindPanelResult>().All( r => r.Target is TextChange ) );
            var change = ( TextChange ) results.Items.OfType<FindPanelResult>().First().Target;
            Find<ListBox>( studio, "StudioChanges" ).SelectedItem = null;
            Execute( studio, "find-next" );
            Check( Find<ListBox>( studio, "StudioChanges" ).SelectedItem is TextChange selected && selected.Fingerprint == change.Fingerprint );
            studio.Session.MarkReviewed( change, true );
            Find<ComboBox>( studio, "StudioReviewFilter" ).SelectedIndex = 2;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.FindTask );
            Check( Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "Reviewed filter" ) && results.Items.OfType<FindPanelResult>().All( r => r.Target is TextChange c && studio.Session.Project.Reviewed.Contains( c.Fingerprint ) ) );
            Find<TextBox>( studio, "StudioFind" ).Text = "";
            Dispatcher.UIThread.RunJobs();
            Pump( studio.FindTask );
            Check( string.IsNullOrEmpty( Find<TextBox>( studio, "StudioChangeSearch" ).Text ) );
            Check( !studio.Session.HasDrafts && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "OCR error" ) );
            studio.CloseTestSession();
        } );
        Test( "Find keeps only the newest query and searches malformed drafts without applying them",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "find" );
            Find<ComboBox>( studio, "StudioFindScope" ).SelectedIndex = 1;
            var query = Find<TextBox>( studio, "StudioFind" );
            query.Text = "Paragraph";
            Dispatcher.UIThread.RunJobs();
            query.Text = "No such needle";
            Dispatcher.UIThread.RunJobs();
            Pump( studio.FindTask );
            Check( Find<ListBox>( studio, "StudioFindResults" ).ItemCount == 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "0 results" ) );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html><broken>needle draft" );
            RunFind( studio, "needle draft", 0 );
            Check( Find<ListBox>( studio, "StudioFindResults" ).ItemCount == 1 );
            Execute( studio, "find-next" );
            Check( studio.Views[ BookSide.Revision ].Editors.ContainsKey( "book.xhtml" ),
                $"Find draft navigation: {studio.GlobalStatus.Text}; {studio.State.ActivePath}/{studio.State.Editor}" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( editor.Text.Substring( editor.SelectionStart, editor.SelectionLength ) == "needle draft" && buffer is { Draft: "<html><broken>needle draft", Error: not null, Modified: true } );
        } );
        Test( "Find identifies PDF context and reports unreadable revision resources without losing valid results",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way" );
            studio.ActivatePdfSource();
            RunFind( studio, "error", 0 );
            Check( Find<ListBox>( studio, "StudioFindResults" ).ItemCount == 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "PDF is not a text search target" ) );
            studio.Session.Project.After!.Resources[ "unreadable.css" ] = [ 0xff, 0xff ];
            RunFind( studio, "error", 1 );
            Check( Find<ListBox>( studio, "StudioFindResults" ).ItemCount > 0 && Find<TextBlock>( studio, "StudioFindStatus" ).Text!.Contains( "1 unreadable resources" ) && studio.State.PdfFocused );
        } );

        // MODE-05 (67d4e7a0, semantic locations and directional selections): a backward Code selection survives reopen.
        // Issue #537 gave opening the sample revision in Code one owner, OpenSampleRevisionCode.
        Test( "Directional Code selections retain semantic and source locations through project reopen",
            () =>
        {
            var ( studio, editor ) = OpenSampleRevisionCode();
            editor.TextArea.Focus();
            var start = editor.Text.IndexOf( "judgement", StringComparison.Ordinal );
            var end = start + "judgement".Length;
            editor.TextArea.Selection = Selection.Create( editor.TextArea, end, start );
            editor.CaretOffset = start;
            Dispatcher.UIThread.RunJobs();
            var view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            Check( view.Selection?.Direction == SelectionDirection.Backward && view.Selection.Anchor.SourceOffset == end && view.Selection.Active.SourceOffset == start && view.Position?.BlockIndex is not null );
            AppendToDraft( studio, "book.xhtml", "<!-- source update -->" );
            Check( editor.Document.GetOffset( editor.TextArea.Selection.StartPosition.Location ) == end && editor.CaretOffset == start, "A shared buffer update reversed the selection anchor" );
            var path = Path.Combine( TempDirectory, "reverse-selection.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            view = studio.State.ViewFor( BookSide.Revision, "book.xhtml" );
            Check( editor.CaretOffset == start && editor.SelectionStart == start && editor.SelectionLength == end - start && view.Selection?.Direction == SelectionDirection.Backward );
        } );
        Test( "Design and read-only original selections record semantic anchors without editing book data",
            () =>
        {
            var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
            studio.Session.MarkSaved();
            studio.UpdateLayout();
            var edit = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().First( t => t.Text?.Contains( "OCR error" ) == true );
            edit.CaretIndex = 7;
            edit.SelectionStart = 18;
            edit.SelectionEnd = 7;
            edit.CaretIndex = 7;
            Dispatcher.UIThread.RunJobs();
            var selection = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection;
            Check( selection is { Direction: SelectionDirection.Backward, Anchor: { BlockIndex: not null, TextOffset: 18 }, Active: { TextOffset: 7, SourceOffset: null } } );
            var display = studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().First( t => t.Tag is DocumentLocation { Side: BookSide.Original } && t.Inlines!.OfType<Run>().Sum( r => r.Text?.Length ?? 0 ) > 20 );
            display.SelectionStart = 18;
            display.SelectionEnd = 7;
            Dispatcher.UIThread.RunJobs();
            var original = studio.State.ViewFor( BookSide.Original, "original.html" ).Selection;
            Check( original is { Direction: SelectionDirection.Backward, Anchor.Side: BookSide.Original, Active.Path: "original.html" } && studio.Session is { Dirty: false, HasDrafts: false } );
        } );

        Test( "View continuity maps a reverse selection between Code Design and Split without applying its draft",
            () =>
        {
            var studio = OpenNavigationRevisionAt( "second.xhtml", "view-code" );
            var buffer = RewriteDraft( studio, "second.xhtml", "Target <span", "Pending target <span" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            editor.TextArea.Focus();
            var start = editor.Text.IndexOf( "inline anchor", StringComparison.Ordinal );
            var end = start + 6;
            editor.TextArea.Selection = Selection.Create( editor.TextArea, end, start );
            editor.CaretOffset = start;
            editor.ScrollToLine( editor.Document.GetLineByOffset( start ).LineNumber );
            Dispatcher.UIThread.RunJobs();
            var semantic = studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Selection!;
            var draft = buffer.Draft;
            Execute( studio, "view-design" );
            studio.UpdateLayout();
            var edit = studio.EditorHost.GetVisualDescendants().OfType<TextBox>().Single( t => t.IsVisible && t.Text?.StartsWith( "Pending target inline anchor", StringComparison.Ordinal ) == true );
            Check( edit.IsKeyboardFocusWithin && edit.CaretIndex == semantic.Active.TextOffset && Math.Min( edit.SelectionStart, edit.SelectionEnd ) == semantic.Active.TextOffset );
            Execute( studio, "view-code" );
            editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
            Check( editor.CaretOffset == start && editor.SelectionLength == 6 && buffer.Modified && buffer.Draft == draft && studio.State.ActivePath == "second.xhtml" );
            Execute( studio, "view-split" );
            Check( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].CaretOffset == start && buffer.Draft == draft );
        } );
        Test( "View continuity retains the visible second resource through flow and scope changes",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Execute( studio, "entire-epub" );
            var tree = Find<TreeView>( studio, "StudioBookTree" );
            tree.SelectedItem = TreeNodes( tree ).Single( n => n.Tag is ExplorerHeading { Location: { Path: "second.xhtml", ElementId: "target-heading" } } );
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Execute( studio, "continuous" );
            studio.UpdateLayout();
            Check( studio.State.ReadingResources[ BookSide.Revision ] == "second.xhtml" && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Reading?.Location.BlockIndex is not null );
            Execute( studio, "current-html" );
            studio.UpdateLayout();
            Check( studio.State.ActivePath == "second.xhtml" );
            var target = studio.EditorHost.GetVisualDescendants().OfType<Grid>().Single( c => c.Tag is DocumentLocation { Path: "second.xhtml", ElementId: "target-heading" } );
            var scroll = target.GetVisualAncestors().OfType<ScrollViewer>().First();
            Check( scroll.Offset.Y > 0 );
            Execute( studio, "entire-epub", "pages" );
            studio.UpdateLayout();
            Check( studio.State.ReadingResources[ BookSide.Revision ] == "second.xhtml" && !studio.Session.HasDrafts );
        } );
        Test( "View continuity preserves independent book zoom and PDF viewport across modes and project reopen",
            () =>
        {
            var studio = StartupDemo();
            studio.State.FollowPdf = false;
            var originalBytes = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var revisionBytes = studio.Session.Project.After!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
            var pdfBytes = studio.Session.Project.PdfContent;
            Execute( studio, "three-way" );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            studio.ZoomSlider.Value = 150;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            Check( studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.5 && studio.State.ViewFor( BookSide.Original, "original.html" ).Zoom == 1 );
            studio.ActivatePdfSource();
            studio.ZoomSlider.Value = 200;
            Dispatcher.UIThread.RunJobs();
            studio.UpdateLayout();
            var pdf = studio.EditorHost.GetVisualDescendants().OfType<Control>().Single( c => Equals( c.Tag, "pdf-reference" ) );
            var viewport = pdf.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            viewport.Offset = new( 0, 400 );
            Dispatcher.UIThread.RunJobs();
            var page = studio.Session.Project.PdfPage;
            var beforeY = viewport.Offset.Y;
            var beforeStored = studio.State.PdfView.ViewportY;
            Execute( studio, "mode-edit" );
            var hiddenStored = studio.State.PdfView.ViewportY;
            Execute( studio, "mode-compare" );
            studio.UpdateLayout();
            pdf = studio.EditorHost.GetVisualDescendants().OfType<Control>().Single( c => Equals( c.Tag, "pdf-reference" ) );
            viewport = pdf.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            Check( studio.State.PdfView.Zoom == 2 && Math.Abs( viewport.Offset.Y - 400 ) < 3 && studio.Session.Project.PdfPage == page && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.5,
                $"PDF restore: zoom={studio.State.PdfView.Zoom}, y={viewport.Offset.Y}, savedY={studio.State.PdfView.ViewportY}, before={beforeY}/{beforeStored}, hidden={hiddenStored}, page={studio.Session.Project.PdfPage}/{page}, bookZoom={studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom}" );
            var path = Path.Combine( TempDirectory, "view-continuity.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            studio.ActivatePdfSource();
            studio.ZoomSlider.Value = 50;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.LoadProjectLiveAsync( path ) );
            studio.UpdateLayout();
            pdf = studio.EditorHost.GetVisualDescendants().OfType<Control>().Single( c => Equals( c.Tag, "pdf-reference" ) );
            viewport = pdf.GetVisualDescendants().OfType<ScrollViewer>().Single( s => s.Content is Image );
            Check( studio.State.PdfView.Zoom == 2 && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Zoom == 1.5 && studio.Session.Project.PdfPage == page );
            Check( Math.Abs( viewport.Offset.Y - 400 ) < 3, $"Project reopen lost the saved physical PDF viewport: {viewport.Offset}" );
            Check( originalBytes.All( r => studio.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && revisionBytes.All( r => studio.Session.Project.After!.Resources[ r.Key ].SequenceEqual( r.Value ) ) && studio.Session.Project.PdfContent.SequenceEqual( pdfBytes ) );
            SaveCapture( studio, "three-source-view-continuity.png" );
        } );
        Test( "View continuity enters Edit on the revision when the original was active",
            () =>
        {
            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Revision, NavigationBook() ) );
            Pump( studio.LoadBookAsync( BookSide.Original, NavigationBook() ) );
            studio.ActivateBookSource( BookSide.Original, "second.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            Execute( studio, "mode-edit" );
            Check( studio.State.ActiveSide == BookSide.Revision && studio.DocumentStatus.Text!.StartsWith( "Revision", StringComparison.Ordinal ) && ( ( Grid ) studio.EditorHost.Content! ).ColumnDefinitions.Count == 1 );
        } );
    }

    /// <summary>A shown Studio window whose validation runs through <paramref name="analysis"/>.</summary>
    private StudioWindow ShowValidationStudio( ReviewAnalysis analysis )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "edit" ) );
        studio.Show();
        return studio;
    }

    /// <summary>An empty Edit workspace whose validation runs the real inspection.</summary>
    private ( StudioWindow Studio, ReviewAnalysis Analysis ) ShowInspectingStudio()
    {
        var analysis = new ReviewAnalysis( ReviewAnalysis.Inspect );
        return ( ShowValidationStudio( analysis ), analysis );
    }

    /// <summary>The menu button of <paramref name="tab"/> that offers the command <paramref name="id"/>, with its menu open.</summary>
    private static Button OpenRibbonMenu( TabItem tab, string id )
    {
        var menu = tab.GetLogicalDescendants().OfType<Button>().Single( button => button.Flyout is MenuFlyout choices
            && choices.Items.OfType<MenuItem>().Any( item => Equals( item.Tag, id ) ) );
        menu.Flyout!.ShowAt( menu );
        Dispatcher.UIThread.RunJobs();
        return menu;
    }

    /// <summary>Appends <paramref name="marker"/> to the Revision's book.xhtml draft and leaves it pending.</summary>
    private static ( SourceBuffer Buffer, string Draft ) AppendPendingDraft( StudioWindow studio, string marker )
    {
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var draft = buffer.Draft + marker;
        studio.Session.UpdateDraft( buffer, draft );
        return ( buffer, draft );
    }

    /// <summary>Opens a navigation book whose second chapter ends with <paramref name="paragraphs"/> as the revision.</summary>
    private Book LoadSecondChapterProblems( StudioWindow studio, string paragraphs )
    {
        var book = NavigationBook();
        var source = book.GetDocumentSource( "second.xhtml" ).Replace( "</body>", paragraphs + "</body>" );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", source ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        return book;
    }

    /// <summary>
    /// Validation through the real inspection that, while blocked, signals <see cref="Entered"/> and waits for
    /// <see cref="Release"/>; a check that must hold a validation run open owns one gate.
    /// </summary>
    private sealed class ValidationGate : IDisposable
    {
        private const int ReleaseSeconds = 20;
        private int _blocked;

        internal ValidationGate() => Analysis = new( project =>
        {
            if ( Volatile.Read( ref _blocked ) != 1 )
            {
                return ReviewAnalysis.Inspect( project );
            }

            Entered.Set();
            return Release.Wait( TimeSpan.FromSeconds( ReleaseSeconds ) )
                ? ReviewAnalysis.Inspect( project )
                : throw new TimeoutException( "Validation was not released." );
        } );

        internal ManualResetEventSlim Entered { get; } = new();
        internal ManualResetEventSlim Release { get; } = new();
        internal ReviewAnalysis Analysis { get; }

        internal bool Blocked
        {
            set => Volatile.Write( ref _blocked, value ? 1 : 0 );
        }

        internal void WhilePaused( Task operation, Action change )
        {
            try
            {
                WaitForUi( () => Entered.IsSet || operation.IsCompleted );
                Check( Entered.IsSet && !operation.IsCompleted, "Navigation did not pause during validation" );
                change();
            }
            finally
            {
                Release.Set();
                Pump( operation );
            }
        }

        /// <summary>
        /// Changes the validation profile, so the committed result turns stale, and starts a validation that this gate holds
        /// until <see cref="Release"/>. Issue #602 gave this blocked run one owner for the cancel checks of #470 and #602.
        /// </summary>
        internal Task StartOutdatedValidation( StudioWindow studio )
        {
            studio.Session.ChangeValidationProfile( studio.Session.Project.Profile with
            {
                Ruleset = EpubRuleset.Epub2
            } );
            Blocked = true;
            return studio.ExecuteAsync( "validation" );
        }

        public void Dispose()
        {
            Entered.Dispose();
            Release.Dispose();
        }
    }
}
