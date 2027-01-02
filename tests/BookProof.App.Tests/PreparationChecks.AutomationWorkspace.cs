using System.Text;
using Vipl.BookProof.Automation.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PreparationChecks
{
    /// <summary>A text stage of literal rules, each named and run in the order given.</summary>
    private static AutomationStage LiteralStage( string name, params ( string Rule, string Find, string Replace )[] rules ) =>
        AutomationStage.Of( name, new TransformRuleSet( [ .. rules.Select( rule => TextTransformRule.Create( rule.Rule, TextMatchKind.Literal, rule.Find, rule.Replace ) ) ] ) );

    /// <summary>Opens the plan source with the given stages as the project's plan, dry runs it in the Automation panel and returns the Revision before.</summary>
    private ( StudioWindow Studio, Dictionary<string, byte[]> Before ) DryRunAutomationPlan( params AutomationStage[] stages )
    {
        var studio = OpenRevisionSource( AutomationSource );
        var before = Snapshot( studio.Session.Project.After! );
        studio.State.AutomationPlan = AutomationPlanFile.Serialize( new( [ .. stages ] ) );
        studio.Session.Touch();
        Execute( studio, "workspace-automation", "automation-dry-run" );
        Settle( studio );
        return ( studio, before );
    }

    // #709 acceptance ("Verify focus order, keyboard-only operation"): the comparison was a stop of the keyboard, with a name and no text, before a document had been chosen.
    [ AvaloniaFact( DisplayName = "The keyboard stops at the comparison of the automation panel only while it shows a document" ) ]
    public void EmptyAutomationComparisonIsNoStop()
    {
        var studio = OpenRevisionSource( AutomationSource );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        Assert.False( Find<SelectableTextBlock>( studio, "StudioAutomationComparison" ).Focusable );
        studio.CloseTestSession();

        ( studio, _ ) = DryRunAutomationPlan( LiteralStage( "First", ( "Gamma", "Alpha", "Gamma" ) ) );
        Assert.True( Find<SelectableTextBlock>( studio, "StudioAutomationComparison" ) is { Focusable: true, Text.Length: > 0 } );
        studio.CloseTestSession();
    }

    // #598 (per-change staged selection), owner decision of 2026-12-10: the panel lists the dry run's changes checked; unchecking
    // one runs the plan again so a later stage that read its text is no longer proposed and is listed as such, and Apply writes the
    // remaining changes only, as one undoable step.
    [ AvaloniaFact( DisplayName = "Unchecking an automation change re-runs the plan, lists what is no longer proposed and Apply writes the rest" ) ]
    public void AutomationChangeSelection()
    {
        var ( studio, _ ) = DryRunAutomationPlan( LiteralStage( "First", ( "Gamma", "Alpha", "Gamma" ), ( "Zeta", "Beta", "Zeta" ) ),
            LiteralStage( "Second", ( "Delta", "Gamma", "Delta" ) ) );
        try
        {
            var changes = Find<ListBox>( studio, "StudioAutomationChanges" );
            var files = Find<ListBox>( studio, "StudioAutomationFiles" );
            var fileLists = 0;
            files.PropertyChanged += ( _, change ) =>
            {
                if ( change.Property == ItemsControl.ItemsSourceProperty )
                {
                    fileLists ++;
                }
            };
            var rows = changes.Items.OfType<ViewChoice<AutomationChange>>().ToArray();
            Assert.True( rows.Length == 3 && changes.SelectedItems?.Count == 3, "The dry run did not list its three changes checked: " + string.Join( " | ", rows.Select( row => row.Caption ) ) );

            changes.SelectedItems!.Remove( rows.Single( row => row.Value.Before == "Alpha" ) );
            WaitForUi( () => studio.ShownAutomationPreview is { Rejected.Count: 1 }, () => studio.GlobalStatus.Text ?? "" );
            Settle( studio );
            var preview = studio.ShownAutomationPreview!;
            Assert.True( preview.NoLongerProposed is [ { Before: "Gamma", After: "Delta" } ] && Find<TextBlock>( studio, "StudioAutomationNoLongerProposed" ).IsVisible
                && changes.Items.Count == 2 && changes.SelectedItems!.Count == 1,
                "The reconsidered run did not drop the later change or list it: " + Find<TextBlock>( studio, "StudioAutomationNoLongerProposed" ).Text );
            Assert.Equal( 1, fileLists );
            Assert.True( files.SelectedItem is ViewChoice<int> { Caption: "book.xhtml" }
                && Find<SelectableTextBlock>( studio, "StudioAutomationComparison" ).Text?.Contains( "<p>Zeta two</p>", StringComparison.Ordinal ) == true );

            Execute( studio, "automation-apply" );
            Settle( studio );
            var written = studio.Session.Project.After!.GetDocumentSource( "book.xhtml" );
            Assert.True( written.Contains( "<p>Alpha one</p>", StringComparison.Ordinal ) && written.Contains( "<p>Zeta two</p>", StringComparison.Ordinal ) && studio.Session.CanUndo,
                "Apply did not write only the accepted change: " + written );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    // #648 and #598 (3a186129, 02112ee9). A partial Apply reruns the chosen rules on a worker.
    // Saving a different plan before that worker returns must retire the old transaction.
    [ AvaloniaFact( DisplayName = "Automation discards a pending partial Apply when another view replaces the plan" ) ]
    public void AutomationApplyRetirement()
    {
        var ( studio, before ) = DryRunAutomationPlan( LiteralStage( "First", ( "First", "Alpha", "Gamma" ) ), LiteralStage( "Second", ( "Second", "Beta", "Delta" ) ) );
        try
        {
            var results = Find<ListBox>( studio, "StudioAutomationResults" );
            Assert.Equal( 2, results.SelectedItems?.Count );
            results.Selection.Deselect( 1 );
            var applying = studio.ExecuteAsync( "automation-apply" );
            Assert.False( applying.IsCompleted, "Apply did not start the chosen stages" );

            studio.State.AutomationPlan = null;
            studio.Session.Touch();
            studio.Session.MarkSaved();
            var saved = studio.Session.ChangeVersion;
            Assert.True( studio.AutomationPlan.Stages.IsEmpty && studio.ShownAutomationPreview is null );
            Pump( applying );
            Settle( studio );
            Assert.True( Preserved( studio.Session.Project.After!, before ), "The replaced plan wrote its chosen stages into the book" );
            Assert.True( studio.Session.ChangeVersion == saved && studio.Session is { Dirty: false, CanUndo: false } );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    // #648 and #598 (2d15ab14, 3a186129). A real write can finish after the view receives a replacement plan.
    [ AvaloniaFact( DisplayName = "Automation export preserves the file and leaves a replacement plan's status alone" ) ]
    public void AutomationFileRetirement()
    {
        var path = Path.Combine( TempDirectory, "earlier.bpautomation" );
        var studio = OpenRevisionSource( AutomationSource );
        try
        {
            Execute( studio, "workspace-automation" );
            Settle( studio );
            AddAutomationTextStage( studio, "Beta", "Delta" );
            var saved = studio.State.AutomationPlan;
            studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
            studio.Files.AutomationPlanWritten = () =>
            {
                studio.State.AutomationPlan = null;
                studio.Session.Touch();
                studio.Session.MarkSaved();
                studio.GlobalStatus.Text = AutomationText.AutomationDryRunRequired;
            };

            Execute( studio, "automation-export" );
            Assert.True( File.ReadAllText( path ) == saved, "The file lost the original stages" );
            Assert.True( studio.AutomationPlan.Stages.IsEmpty && !studio.Session.Dirty );
            Assert.True( studio.GlobalStatus.Text == AutomationText.AutomationDryRunRequired, "The old export replaced the new plan's status" );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    // #648 and #598 (3a186129). Even reopening an identical plan starts a fresh session.
    // A read that ignores cancellation cannot replace that plan or restore the old dry run.
    [ AvaloniaFact( DisplayName = "Automation retires pending imports and previews when reopening the same project" ) ]
    public void AutomationSessionReplacement()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-plan-session-" );
        var studio = OpenRevisionSource( AutomationSource );
        try
        {
            Execute( studio, "workspace-automation" );
            Settle( studio );
            AddAutomationTextStage( studio, "Alpha", "Gamma" );
            var project = Path.Combine( directory.FullName, "same" + ReviewProject.FileExtension );
            Pump( studio.SaveProjectToAsync( project ) );
            Execute( studio, "automation-dry-run" );
            Assert.True( studio.ShownAutomationPreview is { Files.Length: 1 } && studio.CommandUnavailable( "automation-apply" ) is null );
            var saved = studio.State.AutomationPlan;
            var original = studio.Session;
            var read = new TaskCompletionSource<ImmutableArray<byte>>( TaskCreationOptions.RunContinuationsAsynchronously );
            var token = CancellationToken.None;
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( "late.bpautomation" );
            studio.Files.ReadResource = ( _, cancellation ) =>
            {
                token = cancellation;
                return read.Task;
            };
            var import = studio.ExecuteAsync( "automation-import" );
            Assert.False( import.IsCompleted );
            Pump( studio.LoadProjectLiveAsync( project ) );
            // Settle waits for the pending command itself. Finish the file read after the project has loaded.
            Assert.True( !ReferenceEquals( studio.Session, original ) && studio.State.AutomationPlan == saved );
            var status = studio.GlobalStatus.Text;
            read.SetResult( [ .. Encoding.UTF8.GetBytes( AutomationPlanFile.Serialize( new( [] ) ) ) ] );
            Pump( import );
            Settle( studio );
            Assert.True( studio.State.AutomationPlan == saved && !studio.Session.Dirty && studio.GlobalStatus.Text == status,
                "A delayed import changed the reopened project or its status" );
            Assert.True( token.IsCancellationRequested, "The retired view left a plan read running" );
            Assert.True( studio.ShownAutomationPreview is null && studio.CommandUnavailable( "automation-apply" ) == AutomationText.AutomationDryRunFirst,
                "The reopened project offered to apply the previous view's dry run" );
            Assert.True( Find<ListBox>( studio, "StudioAutomationFiles" ).ItemCount == 0 && Find<ListBox>( studio, "StudioAutomationResults" ).ItemCount == 0 );
            Execute( studio, "automation-dry-run" );
            Assert.True( studio.ShownAutomationPreview is { Files.Length: 1 } && studio.CommandUnavailable( "automation-apply" ) is null );

            // #648. Changing a stage supersedes an import within the same session, including a late I/O error.
            read = new( TaskCreationOptions.RunContinuationsAsynchronously );
            token = CancellationToken.None;
            import = studio.ExecuteAsync( "automation-import" );
            Assert.False( import.IsCompleted );
            Find<ListBox>( studio, "StudioAutomationStages" ).SelectedIndex = 0;
            ClickNamed( studio, "StudioAutomationToggle" );
            var edited = studio.GlobalStatus.Text;
            read.SetException( new IOException( "late read" ) );
            Pump( import );
            Assert.True( token.IsCancellationRequested && studio.GlobalStatus.Text == edited && !studio.AutomationPlan.Stages.Single().Enabled,
                "A retired read hid a more recent plan edit" );
        }
        finally
        {
            studio.CloseTestSession();
            directory.Delete( true );
        }
    }

    // Issue #598 (native stage list/reorder/enable, per-stage rule editors, before/after exact diff, plan files UI; preserve
    // the stale guard, atomic apply/Undo and source/print separation), the UI of #469: the Automation workspace opens on its
    // Automation ribbon, which places the panel, plan import/export, the dry run and Apply and fits from 480 to 1440 DIP.
    // Stages are added in their kind's rule editor, whose primary button keeps the rules without applying anything; the dry
    // run chains the stages and shows what each did and the exact changed lines; Apply writes only the chosen stages as one
    // undoable step; reordering or turning a stage off asks for a new dry run; a plan file exported and imported again
    // restores the plan, and the plan is saved with the project.
    [ AvaloniaFact( DisplayName = "The Automation workspace edits a staged plan in the rule editors, dry runs it with exact changed lines, applies chosen stages as one undoable step and exports and imports the plan" ) ]
    public void AutomationWorkspace()
    {
        var studio = OpenRevisionSource( AutomationSource );
        var revision = Snapshot( studio.Session.Project.After! );
        CheckWorkspaceRibbon( studio, "workspace-automation", StudioRibbonTab.Automation, [ StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ "panel-automation", "automation-import", "automation-export", "automation-dry-run", "automation-apply", "history", "automation-report" ] );
        Assert.True( studio.CommandUnavailable( "automation-dry-run" ) == AutomationText.AutomationPlanEmpty && studio.CommandUnavailable( "automation-export" ) == AutomationText.AutomationPlanEmpty
            && studio.CommandUnavailable( "automation-apply" ) == AutomationText.AutomationDryRunFirst && studio.CommandUnavailable( "automation-report" ) == AutomationText.AutomationDryRunFirst,
            "An empty plan offers a dry run, an export, Apply or a report" );

        // Each stage is edited in its kind's rule editor; keeping its rules applies nothing.
        // #421: the workspace opens with the panel, so its toggle is not needed to show it.
        Assert.True( studio.ToolDock!.IsSelected( "automation" ) && studio.InspectorHost.IsVisible, "The workspace opened without its plan" );
        Settle( studio );
        AddAutomationTextStage( studio, "Alpha", "Gamma" );
        AddAutomationTextStage( studio, "Gamma", "Delta" );
        string[] names = [ UiText.Format( ControlsText.NumberedName, ControlsText.Text, 1 ), UiText.Format( ControlsText.NumberedName, ControlsText.Text, 2 ) ];
        Assert.True( studio.AutomationPlan.Stages.Select( stage => ( stage.Name, stage.TextRules!.Rules.Single().Pattern ) ).SequenceEqual( [ ( names[ 0 ], "Alpha" ), ( names[ 1 ], "Gamma" ) ] )
            && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo,
            "The stage editors did not keep two stages, or they changed the book" );

        // The dry run chains the stages and shows what each did and the exact changed lines; nothing is applied.
        Execute( studio, "automation-dry-run" );
        Settle( studio );
        var results = Find<ListBox>( studio, "StudioAutomationResults" );
        Assert.True( Rows( results ).SequenceEqual( [ UiText.Format( AutomationText.AutomationResultRan, 1, names[ 0 ], 1, 1 ), UiText.Format( AutomationText.AutomationResultRan, 2, names[ 1 ], 1, 1 ) ] )
            && Rows( Find<ListBox>( studio, "StudioAutomationFiles" ) ).SequenceEqual( [ "book.xhtml" ] )
            && Find<SelectableTextBlock>( studio, "StudioAutomationComparison" ).Text
            == UiText.Format( AutomationText.AutomationLineRemoved, 2, "<p>Alpha one</p>" ) + "\n" + UiText.Format( AutomationText.AutomationLineAdded, 2, "<p>Delta one</p>" )
            && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo,
            "The dry run did not report both stages and the exact changed lines, or it changed the book: " + string.Join( " | ", Rows( results ) ) );
        SaveCapture( studio, "automation-panel.png" );

        // The approval captures of 2026-12-22 (#598) showed the heading of the chosen documents cut at the edge of the narrow panel.
        CheckNotCutOff( [ .. studio.GetVisualDescendants().OfType<TextBlock>().Where( text => text.Classes.Contains( StudioClasses.PanelHeading ) && text.IsEffectivelyVisible ) ],
            "A panel heading is cut off at the panel width" );

        // #429, the V17 reference's "Export report": the shown run goes to a file, and the book and the run stay as they are.
        var reportPath = Path.Combine( TempDirectory, "automation-report.json" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( reportPath );
        Execute( studio, "automation-report" );
        Assert.Equal( UiText.Format( AutomationText.AutomationReportExported, 2, "automation-report.json" ), studio.GlobalStatus.Text );
        Assert.Contains( "\"file\": \"book.xhtml\"", File.ReadAllText( reportPath ), StringComparison.Ordinal );
        Assert.True( studio.ShownAutomationPreview is not null && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo, "The report changed the run or the book" );

        // Apply writes only the chosen stage as one undoable step.
        results.Selection.Deselect( 1 );
        Assert.True( studio.CommandUnavailable( "automation-apply" ) is null, "Apply is not offered for a chosen stage" );
        Assert.True( AppliesPlanAsOneStep( studio, "<p>Gamma one</p>" )
            && studio.GlobalStatus.Text == UiText.Format( AutomationText.AutomationApplied, 1, 1 ) && studio.ShownAutomationPreview is null,
            "Apply did not write only the chosen stage as one step: " + studio.GlobalStatus.Text );
        Execute( studio, "undo" );
        Assert.True( !studio.Session.CanUndo && Preserved( studio.Session.Project.After!, revision ), "Undo did not restore the book" );

        // Reordering or turning a stage off changes the plan, which needs a new dry run.
        var stages = Find<ListBox>( studio, "StudioAutomationStages" );
        stages.SelectedIndex = 1;
        ClickNamed( studio, "StudioAutomationUp" );
        ClickNamed( studio, "StudioAutomationToggle" );
        Assert.True( studio.AutomationPlan.Stages.Select( stage => ( stage.Name, stage.Enabled ) ).SequenceEqual( [ ( names[ 1 ], false ), ( names[ 0 ], true ) ] )
            && Rows( stages )[ 0 ] == UiText.Format( AutomationText.AutomationStageRowOff, 1, names[ 1 ], ControlsText.Text, 1 )
            && studio.CommandUnavailable( "automation-apply" ) == AutomationText.AutomationDryRunFirst,
            "Moving or turning off a stage did not change the plan or left Apply offered: " + string.Join( " | ", Rows( stages ) ) );

        // A plan file exported and imported again restores the plan.
        var directory = Directory.CreateTempSubdirectory( "bookproof-automation-" ).FullName;
        var path = Path.Combine( directory, "plan.bpautomation" );
        var exported = AutomationPlanFile.Serialize( studio.AutomationPlan );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( path );
        Execute( studio, "automation-export" );
        stages.SelectedIndex = 0;
        ClickNamed( studio, "StudioAutomationRemove" );
        ClickNamed( studio, "StudioAutomationRemove" );
        Assert.True( File.Exists( path ) && studio.AutomationPlan.Stages.IsEmpty, "The plan was not exported or its stages were not removed" );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.bpautomation" ) ? path : null );
        Execute( studio, "automation-import" );
        Assert.True( AutomationPlanFile.Serialize( studio.AutomationPlan ) == exported && studio.GlobalStatus.Text == UiText.Format( AutomationText.AutomationImported, 2, "plan.bpautomation" ),
            "The imported plan is not the exported one: " + studio.GlobalStatus.Text );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Dirty, "Editing, exporting or importing the plan changed the book, or the project was not marked unsaved" );

        // The plan is saved with the project and comes back with it (#598 plan persistence, #585 project persistence).
        var project = Path.Combine( directory, "plan-project" + ReviewProject.FileExtension );
        Pump( studio.SaveProjectToAsync( project ) );
        studio.CloseTestSession();
        var reopened = OpenStudio( "edit" );
        Pump( reopened.LoadProjectLiveAsync( project ) );
        Assert.True( AutomationPlanFile.Serialize( reopened.AutomationPlan ) == exported && reopened.State.AutomationPlan is not null,
            "The plan did not come back with the saved project" );
        reopened.CloseTestSession();
        Directory.Delete( directory, true );
        return;

        static string[] Rows( ListBox list ) => [ .. list.Items.OfType<ViewChoice<int>>().Select( row => row.Caption ) ];
    }

    // #709. V18 puts a new rule, its order and its removal on the Automation page. The page, the panel and the palette run the same
    // commands on the stage chosen in the panel, so they are refused for the same reason and never touch the book.
    [ AvaloniaFact( DisplayName = "The Automation page edits the plan's stages with the commands of the panel" ) ]
    public void AutomationStageCommandsOnTheRibbon()
    {
        var studio = OpenRevisionSource( AutomationSource );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        Assert.Equal( AutomationText.AutomationPlanEmpty, studio.CommandUnavailable( "automation-edit" ) );
        Assert.Equal( AutomationText.AutomationNotRunning, studio.CommandUnavailable( "automation-cancel" ) );
        AddAutomationTextStage( studio, "Alpha", "Gamma" );
        AddAutomationTextStage( studio, "Beta", "Delta" );
        var stages = Find<ListBox>( studio, "StudioAutomationStages" );

        stages.SelectedIndex = - 1;
        Assert.Equal( AutomationText.AutomationChooseStage, studio.CommandUnavailable( "automation-remove" ) );
        stages.SelectedIndex = 1;
        Assert.Equal( AutomationText.AutomationStageCannotMove, studio.CommandUnavailable( "automation-move-down" ) );
        CheckPlacements( "automation-move-down", false );
        CheckPlacements( "automation-move-up", true );

        Execute( studio, "automation-move-up" );
        Assert.Equal( [ "Beta", "Alpha" ], Patterns() );
        Assert.Equal( 0, stages.SelectedIndex );
        CheckPlacements( "automation-move-up", false );
        CheckPlacements( "automation-move-down", true );
        Execute( studio, "automation-toggle" );
        Assert.False( studio.AutomationPlan.Stages[ 0 ].Enabled );
        Execute( studio, "automation-remove" );
        Assert.Equal( [ "Alpha" ], Patterns() );

        var editing = studio.ExecuteAsync( "automation-edit" );
        WaitForUi( () => ViewWindows<TransformRulesDialog>( studio ).Any() );
        ViewWindows<TransformRulesDialog>( studio ).Single().Close();
        Pump( editing );
        Assert.Equal( [ "Alpha" ], Patterns() );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo, "Editing the plan changed the book" );
        studio.CloseTestSession();
        return;

        string[] Patterns() => [ .. studio.AutomationPlan.Stages.Select( stage => stage.TextRules!.Rules.Single().Pattern ) ];

        // One button is on the ribbon and one is in the panel.
        void CheckPlacements( string command, bool enabled )
        {
            var buttons = studio.Commands[ command ].OfType<Button>().ToArray();
            Assert.Equal( 2, buttons.Length );
            Assert.All( buttons, button => Assert.Equal( enabled, button.IsEnabled ) );
        }
    }

    // Issues #598 (structural operations as stages; per-stage editors) and #601 (scoped automation of the move): Add move stage
    // opens the move editor in stage mode, whose Use in stage keeps the move without applying it; the plan's dry run moves the
    // elements and Apply writes them as one undoable step.
    [ AvaloniaFact( DisplayName = "A move stage is edited in the move editor, kept without applying, and the plan moves the elements as one undoable step" ) ]
    public void AutomationMoveStage()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Move</title></head><body><section id='s'><h2>Title</h2></section><aside><p id='a'>Alpha</p></aside></body></html>" );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        ClickNamed( studio, "StudioAutomationAddMove" );
        WaitForUi( () => ViewWindows<MoveElementsDialog>( studio ).Any() );
        var dialog = ViewWindows<MoveElementsDialog>( studio ).Single();
        PreviewMove( dialog, "aside p", "section#s" );
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, AutomationText.AutomationStageKeepRules ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.AutomationPlan.Stages.Length == 1 );
        Assert.True( studio.AutomationPlan.Stages.Single() is { Kind: AutomationStageKind.Move, MoveRule: { Source: "aside p", Destination: "section#s" } }
               && Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo,
            "The move editor did not keep the move as a stage, or it changed the book" );

        Execute( studio, "automation-dry-run" );
        Settle( studio );
        Assert.True( AppliesPlanAsOneStep( studio, "<section id='s'><h2>Title</h2><p id='a'>Alpha</p></section><aside></aside>" ),
            "The plan did not move the elements as one step: " + studio.GlobalStatus.Text );
        UndoRestoresBookAndCloses( studio, revision, "Undo did not restore the book" );
    }

    /// <summary>Applies the shown dry run and says whether the book now holds <paramref name="expected"/> after one history step.</summary>
    private static bool AppliesPlanAsOneStep( StudioWindow studio, string expected )
    {
        Execute( studio, "automation-apply" );
        Settle( studio );
        return studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( expected, StringComparison.Ordinal ) && studio.Session.HistoryCount == 1;
    }

    // #648 and #598 (3a186129). Another view can replace the plan while a new stage is being edited.
    // Returning from the editor must leave the other view's saved rules and clean state intact.
    [ AvaloniaFact( DisplayName = "Automation discards an unfinished stage when another view replaces the plan" ) ]
    public void AutomationStageRetirement()
    {
        var studio = OpenRevisionSource( AutomationSource );
        try
        {
            Execute( studio, "workspace-automation" );
            Settle( studio );
            var keep = PrepareAutomationTextStage( studio, "Alpha", "Gamma" );
            TransformRuleSet rules = new( [ TextTransformRule.Create( "Other rule", TextMatchKind.Literal, "Beta", "Delta" ) ] );
            var saved = AutomationPlanFile.Serialize( new( [ AutomationStage.Of( "Other stage", rules ) ] ) );
            studio.State.AutomationPlan = saved;
            studio.Session.Touch();
            studio.Session.MarkSaved();
            var version = studio.Session.ChangeVersion;
            Assert.True( studio.AutomationPlan.Stages is [ { Name: "Other stage" } ] );

            keep.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => !ViewWindows<TransformRulesDialog>( studio ).Any() );
            Settle( studio );
            Assert.True( studio.State.AutomationPlan == saved && studio.Session.ChangeVersion == version && !studio.Session.Dirty,
                "A delayed stage editor wrote into the replacement plan" );
            Assert.True( studio.AutomationPlan.Stages is [ { Name: "Other stage" } ] && !studio.Session.CanUndo );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }

    // #598 (3a186129). Drive the original rule editor and require a successful dry run before keeping a stage.
    private static void AddAutomationTextStage( StudioWindow studio, string pattern, string replacement )
    {
        var count = studio.AutomationPlan.Stages.Length;
        var keep = PrepareAutomationTextStage( studio, pattern, replacement );
        keep.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => studio.AutomationPlan.Stages.Length == count + 1 );
        Settle( studio );
    }

    private static Button PrepareAutomationTextStage( StudioWindow studio, string pattern, string replacement )
    {
        ClickNamed( studio, "StudioAutomationAddText" );
        WaitForUi( () => ViewWindows<TransformRulesDialog>( studio ).Any() );
        var dialog = ViewWindows<TransformRulesDialog>( studio ).Single();
        EnterTransformRule( dialog, pattern, pattern, replacement );
        RunTransformDryRun( dialog );
        var keep = Find<Button>( dialog, "TransformApply" );
        Assert.True( Equals( keep.Content, AutomationText.AutomationStageKeepRules ) && keep.IsEnabled, "The stage editor does not offer to keep its rules after a dry run" );
        return keep;
    }

    // Issue #598 (scoped batch; per-stage scope in the native stage list): the chosen stage's scope list limits it to the chosen
    // content documents, so its dry run changes only them; clearing the choice runs it on every content document again.
    [ AvaloniaFact( DisplayName = "A stage limited to chosen documents in the panel changes only them, and clearing the choice runs it on every document" ) ]
    public void AutomationStageScope()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        AddAutomationTextStage( studio, "Paragraph", "Passage" );
        var scope = Find<ListBox>( studio, "StudioAutomationScope" );
        Assert.True( scope.IsVisible && scope.Items.OfType<string>().Contains( "second.xhtml" ) && scope.SelectedItems!.Count == 0,
            "The chosen stage does not list the content documents it may be limited to" );
        scope.SelectedItems!.Add( "second.xhtml" );
        Settle( studio );
        Assert.True( studio.AutomationPlan.Stages.Single().Scope.SequenceEqual( [ "second.xhtml" ] ), "Choosing a document did not limit the stage" );
        Execute( studio, "automation-dry-run" );
        Settle( studio );
        Assert.True( studio.ShownAutomationPreview?.Files.Select( file => file.Path ).SequenceEqual( [ "second.xhtml" ] ), "The limited stage changed other documents" );
        scope.SelectedItems!.Clear();
        Settle( studio );
        Assert.True( studio.AutomationPlan.Stages.Single().Scope.IsEmpty && studio.ShownAutomationPreview is null, "Clearing the choice did not run the stage on every document again" );
    }

    // #760. Scope and per-hit decisions must survive recomputation without changing a third chapter.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A two-chapter batch can be cancelled or applied selectively and undone in one step" ) ]
    public void ScopedAutomationReview()
    {
        var draft = NavigationBook();
        string[] chapters = [ "north", "south", "outside" ];
        foreach ( var chapter in chapters )
        {
            AddSpineDocument( draft, chapter, chapter + ".xhtml",
                $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>{chapter}</title></head><body>\n<p>Alpha one</p>\n<p>Alpha two</p>\n</body></html>" );
        }
        // The scope lists the documents that the book read, so the book with the added chapters is read again.
        var book = Task.Run( async () => await Book.LoadBytesAsync( draft.Name, await draft.ExportBytesAsync() ) ).GetAwaiter().GetResult();
        var studio = OpenRevision( book );
        var original = Snapshot( book );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        AddAutomationTextStage( studio, "Alpha", "Gamma" );
        var scope = Find<ListBox>( studio, "StudioAutomationScope" );
        foreach ( var chapter in chapters.Take( 2 ) )
        {
            scope.SelectedItems!.Add( chapter + ".xhtml" );
            Settle( studio );
        }
        var version = studio.Session.ChangeVersion;
        Execute( studio, "automation-dry-run" );
        Assert.Equal( 2, studio.ShownAutomationPreview!.Files.Length );
        Execute( studio, "automation-cancel" );
        Assert.Null( studio.ShownAutomationPreview );
        Assert.Equal( version, studio.Session.ChangeVersion );
        Assert.True( Preserved( book, original ) );
        Execute( studio, "automation-dry-run" );
        Settle( studio );
        var changes = Find<ListBox>( studio, "StudioAutomationChanges" );
        var south = changes.Items.OfType<ViewChoice<AutomationChange>>()
            .Where( row => row.Value.Path == "south.xhtml" )
            .OrderBy( row => row.Value.Occurrence )
            .ToArray();
        Assert.Equal( 2, south.Length );
        changes.SelectedItems!.Remove( south[ 0 ] );
        WaitForUi( () => studio.ShownAutomationPreview is { Rejected.Count: 1 } );
        Settle( studio );
        var files = Find<ListBox>( studio, "StudioAutomationFiles" );
        files.SelectedItem = files.Items.OfType<ViewChoice<int>>().Single( row => row.Caption == "south.xhtml" );
        var diff = Find<SelectableTextBlock>( studio, "StudioAutomationComparison" ).Text;
        Assert.Contains( "Gamma two", diff, StringComparison.Ordinal );
        Assert.DoesNotContain( "Gamma one", diff, StringComparison.Ordinal );
        SaveCapture( studio, "win19-760-scoped-automation-preview.png" );
        Execute( studio, "automation-apply" );
        Settle( studio );
        var result = studio.Session.Project.After!;
        Assert.Contains( "Gamma one", result.GetDocumentSource( "north.xhtml" ), StringComparison.Ordinal );
        Assert.Contains( "Alpha one", result.GetDocumentSource( "south.xhtml" ), StringComparison.Ordinal );
        Assert.Contains( "Gamma two", result.GetDocumentSource( "south.xhtml" ), StringComparison.Ordinal );
        Assert.Equal( book.GetDocumentSource( "outside.xhtml" ), result.GetDocumentSource( "outside.xhtml" ) );
        UndoRestoresBookAndCloses( studio, original, "Undo failed to restore the scoped automation changes" );
    }

    // Issue #598 (large-book GUI coverage; progress, atomic apply/Undo, per-change staged selection), on the #469 large-book Core
    // check: a two-stage plan over a book of two hundred added chapters dry runs through the panel and reports every changed
    // chapter; unchecking the first stage's change of the last chapter also drops the second stage's change that read it; the rest
    // applies as one undoable step and is undone whole.
    [ AvaloniaFact( DisplayName = "A two-stage plan over two hundred chapters dry runs in the panel, applies as one step and is undone whole" ) ]
    public void AutomationLargeBook()
    {
        const int chapters = 200;
        var book = Task.Run( () => Book.LoadAsync( Path.Combine( RepositoryRoot, "samples/revision.epub" ) ) ).GetAwaiter().GetResult();
        for ( var number = 1; number <= chapters; number ++ )
        {
            AddSpineDocument( book, $"large{number}", $"large{number}.xhtml",
                $"<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Chapter {number}</title></head><body>\n<p>Alpha of chapter {number}.</p>\n<p>Plain line.</p>\n</body></html>" );
        }

        var studio = OpenRevision( book );
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "workspace-automation" );
        Settle( studio );
        AddAutomationTextStage( studio, "Alpha", "Gamma" );
        AddAutomationTextStage( studio, "Gamma of", "Delta of" );
        Execute( studio, "automation-dry-run" );
        Settle( studio );
        var preview = studio.ShownAutomationPreview;
        Assert.True( preview is { Refusal: null } && preview.Files.Count( file => file.Path.StartsWith( "large", StringComparison.Ordinal ) ) == chapters
               && preview.Stages.All( stage => stage.Ran ) && Find<ListBox>( studio, "StudioAutomationFiles" ).ItemCount == preview.Files.Length,
            "The dry run did not report every changed chapter: " + studio.GlobalStatus.Text );

        var changes = Find<ListBox>( studio, "StudioAutomationChanges" );
        var last = changes.Items.OfType<ViewChoice<AutomationChange>>().Single( row => row.Value.Path == $"large{chapters}.xhtml" && row.Value.Before == "Alpha" );
        changes.SelectedItems!.Remove( last );
        WaitForUi( () => studio.ShownAutomationPreview is { Rejected.Count: 1 }, () => studio.GlobalStatus.Text ?? "" );
        Settle( studio );
        Assert.True( studio.ShownAutomationPreview!.NoLongerProposed is [ { Before: "Gamma of" } dropped ] && dropped.Path == last.Value.Path,
            "Unchecking a change of the last chapter did not drop the change that read it: " + studio.GlobalStatus.Text );

        Execute( studio, "automation-apply" );
        Settle( studio );
        Assert.True( studio.Session.HistoryCount == 1 && Chapter( 1 ) && Chapter( chapters - 1 ) && !Chapter( chapters ),
            "The plan was not applied to every chapter but the last as one step: " + studio.GlobalStatus.Text );
        UndoRestoresBookAndCloses( studio, revision, "Undo did not restore every chapter" );
        return;

        bool Chapter( int number ) =>
            studio.Session.Project.After!.GetDocumentSource( $"large{number}.xhtml" ).Contains( $"Delta of chapter {number}.", StringComparison.Ordinal );
    }

    /// <summary>Undoes the one written step, checks that every byte of the Revision and the empty history came back, and closes the window.</summary>
    private static void UndoRestoresBookAndCloses( StudioWindow studio, Dictionary<string, byte[]> revision, string failure )
    {
        Execute( studio, "undo" );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && !studio.Session.CanUndo, failure );
        studio.CloseTestSession();
    }
}
