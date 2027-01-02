using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Automation;

/// <summary>
/// The Automation panel of the Automation workspace (#598, the UI of the #469 plan): the ordered stages of the window's plan,
/// each one set of text, CSS or HTML rules edited in its own rule editor; a dry run over copies of the Revision with its
/// progress and Cancel; what each stage did, the documents the plan changes and each one's exact line comparison; and Apply
/// of the chosen stages as one undoable step through the session's guarded automation path. The plan is saved with the project
/// and exported or imported as a plan file; nothing changes the book before Apply.
/// </summary>
public sealed partial class AutomationPanel( IAutomationPanelHost host, INameScope names, EventWork events )
{
    private ListBox? _automationStages;
    private ListBox? _automationResults;
    private ListBox? _automationScope;
    private TextBlock? _automationScopeHeading;

    /// <summary>Entered while the panel shows the chosen stage's scope, so showing it is not read back as an edit.</summary>
    private readonly SuppressionScope _showingAutomationScope = new();
    private ListBox? _automationFiles;
    private TextBlock? _automationState;
    private SelectableTextBlock? _automationComparison;
    private AutomationPreview? _listedPreview;
    private readonly SuppressionScope _showingPreview = new();

    private AutomationSession? Automation => host.Current;

    public AutomationPlan AutomationPlan => Automation?.Plan ?? new( [] );

    public AutomationPreview? ShownAutomationPreview => Automation?.Preview;

    public void Reset()
    {
        _automationState?.Text = "";
        Refresh();
    }

    public StackPanel Build()
    {
        _listedPreview = null;
        _automationStages = RegisterControl( names, "StudioAutomationStages", RowList() );
        Describe( _automationStages, AutomationText.AutomationStages );
        _automationStages.SelectionChanged += ( _, _ ) => Refresh();
        _automationScope = RegisterControl( names, "StudioAutomationScope", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        } );
        Describe( _automationScope, AutomationText.AutomationStageScope );
        _automationScope.SelectionChanged += ( _, _ ) => ScopeChosenAutomationStage();
        _automationScopeHeading = Heading( AutomationText.AutomationStageScope );
        _automationState = RegisterControl( names, "StudioAutomationState", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        _automationResults = RegisterControl( names, "StudioAutomationResults", RowList() );
        _automationResults.SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle;
        Describe( _automationResults, AutomationText.AutomationStageResults );
        _automationResults.SelectionChanged += ( _, _ ) => host.UpdateCommands();
        _automationFiles = RegisterControl( names, "StudioAutomationFiles", RowList() );
        Describe( _automationFiles, AutomationText.AutomationChangedDocuments );
        _automationFiles.SelectionChanged += ( _, _ ) =>
        {
            if ( !_showingPreview.Suppressed )
            {
                ShowAutomationComparison();
            }
        };
        _automationComparison = RegisterControl( names, "StudioAutomationComparison", new SelectableTextBlock
        {
            FontFamily = Mono,
            FlowDirection = FlowDirection.LeftToRight,
            TextWrapping = TextWrapping.NoWrap,
            Focusable = false
        } );
        Describe( _automationComparison, AutomationText.AutomationComparison );
        var ( changesHeading, changes, noLongerProposed ) = AutomationChangeControls();
        var panel = new StackPanel
        {
            Children =
            {
                // The buttons wrap in the narrow panel rather than being cut off.
                Heading( AutomationText.AutomationStages ),
                _automationStages,
                Wrap( StageButton( "StudioAutomationAddText", AutomationStageCommands.AddText, AutomationText.AutomationAddTextStage ),
                    StageButton( "StudioAutomationAddCss", AutomationStageCommands.AddCss, AutomationText.AutomationAddCssStage ),
                    StageButton( "StudioAutomationAddHtml", AutomationStageCommands.AddHtml, AutomationText.AutomationAddHtmlStage ),
                    StageButton( "StudioAutomationAddMove", AutomationStageCommands.AddMove, AutomationText.AutomationAddMoveStage ),
                    StageButton( "StudioAutomationEdit", AutomationStageCommands.Edit, AutomationText.AutomationEditStage ),
                    StageButton( "StudioAutomationUp", AutomationStageCommands.MoveUp, AutomationText.TransformRuleMoveUp ),
                    StageButton( "StudioAutomationDown", AutomationStageCommands.MoveDown, AutomationText.TransformRuleMoveDown ),
                    StageButton( "StudioAutomationToggle", AutomationStageCommands.Toggle, AutomationText.AutomationToggleStage ),
                    StageButton( "StudioAutomationRemove", AutomationStageCommands.Remove, AutomationText.AutomationRemoveStage ) ),
                _automationScopeHeading,
                _automationScope,
                Wrap( host.Command( AutomationCommands.DryRun, AutomationText.AutomationDryRun, "skip" ),
                    StageButton( "StudioAutomationCancel", AutomationStageCommands.Cancel, ControlsText.Cancel ),
                    host.Command( AutomationCommands.Apply, AutomationText.AutomationApply, "apply-next" ) ),
                _automationState,
                Heading( AutomationText.AutomationResultsHeading ),
                _automationResults,
                changesHeading,
                changes,
                noLongerProposed,
                Heading( AutomationText.AutomationChangedDocuments ),
                _automationFiles,
                new ScrollViewer
                {
                    Content = _automationComparison,
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                    MaxHeight = StudioLayout.Number( "Automation.ComparisonHeight" )
                },
                Wrap( host.Command( AutomationCommands.Import, AutomationText.AutomationImport, "download" ),
                    host.Command( AutomationCommands.Export, AutomationText.AutomationExport, "upload" ),
                    host.Command( AutomationCommands.Report, AutomationText.AutomationReport, "export-epub" ) )
            }
        };
        panel.AttachedToVisualTree += ( _, _ ) => Refresh();
        return panel;

        // The command decides when each button is available, so the panel and the ribbon agree.
        Button StageButton( string name, string command, string label ) => RegisterControl( names, name, host.Command( command, label ) );

        static ListBox RowList() => new()
        {
            ItemTemplate = new FuncDataTemplate<ViewChoice<int>?>( ( option, _ ) => new TextBlock
            {
                Text = option?.Caption ?? "",
                TextWrapping = TextWrapping.Wrap
            } )
        };
    }

    /// <summary>Shows the plan and the last dry run, and lets the commands follow the chosen stage.</summary>
    public void Refresh()
    {
        if ( _automationStages is null || _automationResults is null || _automationFiles is null || _automationState is null )
            return;
        var chosen = _automationStages.SelectedIndex;
        var stages = AutomationPlan.Stages;
        if ( !stages.Select( AutomationStageRow ).SequenceEqual( _automationStages.Items.OfType<ViewChoice<int>>() ) )
        {
            using ListFocus keyboard = new( _automationStages );
            _automationStages.ItemsSource = stages.Select( AutomationStageRow ).ToArray();
            _automationStages.SelectedIndex = Math.Min( chosen, stages.Length - 1 );
        }

        var selected = _automationStages.SelectedIndex;
        ShowAutomationScope( selected >= 0 ? stages[ selected ] : null );
        ShowPreview( ShownAutomationPreview );
        host.UpdateCommands();
    }

    private void ShowAutomationResults( AutomationPreview? preview )
    {
        var list = _automationResults!;
        var results = preview?.Stages.Select( stage => new ViewChoice<int>( stage.Number, AutomationResultRow( stage ) ) ).ToArray() ?? [];
        if ( results.SequenceEqual( list.Items.OfType<ViewChoice<int>>() ) )
            return;
        using ListFocus keyboard = new( list );
        list.ItemsSource = results;
        foreach ( var stage in preview?.Stages ?? [] )
        {
            if ( stage is { Ran: true, Changes: > 0 } )
            {
                list.Selection.Select( stage.Number - 1 );
            }
        }
    }

    private static ViewChoice<int> AutomationStageRow( AutomationStage stage, int index ) => new( index,
        ControlsText.Format( stage.Enabled ? AutomationText.AutomationStageRow : AutomationText.AutomationStageRowOff,
            index + 1,
            stage.Name,
            AutomationCommands.StageTitle( stage.Kind ),
            stage.Kind switch
            {
                AutomationStageKind.Css => stage.CssRules!.Rules.Length,
                AutomationStageKind.Html => stage.HtmlRules!.Rules.Length,
                AutomationStageKind.Move => 1,
                _ => stage.TextRules!.Rules.Length
            } ) );

    private static string AutomationResultRow( AutomationStageResult stage ) => stage switch
    {
        { Refusal: { } refusal } => ControlsText.Format( AutomationText.AutomationResultRefused, stage.Number, stage.Name, refusal ),
        { Ran: false } => ControlsText.Format( AutomationText.AutomationResultSkipped, stage.Number, stage.Name ),
        _ => ControlsText.Format( AutomationText.AutomationResultRan, stage.Number, stage.Name, stage.Changes, stage.ChangedPaths.Length )
    };

    /// <summary>The changed lines of the chosen document as the whole plan leaves it, with their line numbers before and after.</summary>
    private void ShowAutomationComparison()
    {
        if ( _automationComparison is null )
            return;
        var chosen = _automationFiles?.SelectedItem is ViewChoice<int> row ? ShownAutomationPreview?.Files.ElementAtOrDefault( row.Value ) : null;
        _automationComparison.Text = chosen is null ? "" : ChangedLines.Of( chosen );

        // Without a document there is nothing to read, so the keyboard does not stop here.
        _automationComparison.Focusable = chosen is not null;
    }

    public IReadOnlyList<int> SelectedResultRows => _automationResults?.Selection.SelectedIndexes ?? [];

    /// <summary>The stage the commands act on, or -1 while none is chosen or the panel was never shown.</summary>
    public int SelectedAutomationStage => _automationStages?.SelectedIndex ?? - 1;

    /// <summary>Runs one edit of the plan. The command router has checked its availability.</summary>
    public Task RunStageCommandAsync( string command )
    {
        switch ( command )
        {
            case AutomationStageCommands.AddText:
                return EditAutomationStageAsync( null, AutomationStageKind.Text );
            case AutomationStageCommands.AddCss:
                return EditAutomationStageAsync( null, AutomationStageKind.Css );
            case AutomationStageCommands.AddHtml:
                return EditAutomationStageAsync( null, AutomationStageKind.Html );
            case AutomationStageCommands.AddMove:
                return EditAutomationStageAsync( null, AutomationStageKind.Move );
            case AutomationStageCommands.Edit:
                return EditChosenAutomationStageAsync();
            case AutomationStageCommands.MoveUp:
                MoveChosenAutomationStage( - 1 );
                break;
            case AutomationStageCommands.MoveDown:
                MoveChosenAutomationStage( 1 );
                break;
            case AutomationStageCommands.Toggle:
                ToggleChosenAutomationStage();
                break;
            case AutomationStageCommands.Remove:
                RemoveChosenAutomationStage();
                break;
            case AutomationStageCommands.Cancel:
                CancelAutomationRun();
                break;
        }

        return Task.CompletedTask;
    }

    private void ShowAutomationChange( AutomationPlan plan, int selected, string status )
    {
        if ( host.Closed || !ReferenceEquals( Automation?.Plan, plan ) )
            return;
        _automationState?.Text = AutomationText.AutomationDryRunRequired;
        Refresh();
        _automationStages?.SelectedIndex = selected;
        host.Report( status );
    }

    private Task EditChosenAutomationStageAsync() => SelectedAutomationStage is >= 0 and var index && index < AutomationPlan.Stages.Length
        ? EditAutomationStageAsync( index, AutomationPlan.Stages[ index ].Kind )
        : Task.CompletedTask;

    /// <summary>
    /// Edits the rules of a stage, or of a new stage of a kind, in that kind's rule editor. Its dry run reads the Revision as it
    /// stands; the rules it returns replace the stage's and nothing is applied.
    /// </summary>
    private async Task EditAutomationStageAsync( int? index, AutomationStageKind kind )
    {
        if ( host.RevisionUnavailable() is { } reason )
        {
            host.Report( reason );
            return;
        }

        if ( Automation is not { } automation )
            return;
        var change = await automation.EditStageAsync( index, stage => host.Reviews.ChooseStageRulesAsync( kind, stage, automation.Plan.Stages.Length ) );
        if ( change is not null )
        {
            ShowAutomationChange( change.Plan, change.Selected, ControlsText.Format( AutomationText.AutomationStageKept, change.Stage.Name ) );
        }
    }

    private void MoveChosenAutomationStage( int step )
    {
        if ( Automation?.MoveStage( SelectedAutomationStage, step ) is { } change )
        {
            ShowAutomationChange( change.Plan, change.Selected, ControlsText.Format( AutomationText.AutomationStageMoved, change.Stage.Name, change.Selected + 1 ) );
        }
    }

    /// <summary>
    /// Lists the content documents the chosen stage may be limited to (#598), its scope chosen; none chosen means every content
    /// document. The list is hidden while no stage is chosen.
    /// </summary>
    private void ShowAutomationScope( AutomationStage? stage )
    {
        _automationScope!.IsVisible = _automationScopeHeading!.IsVisible = stage is not null;
        if ( stage is null )
            return;
        using ( _showingAutomationScope.Enter() )
        {
            string[] documents = [ .. host.Editing.Project.After?.Documents.Select( document => document.Path ) ?? [] ];
            if ( !documents.SequenceEqual( _automationScope.Items.OfType<string>() ) )
            {
                _automationScope.ItemsSource = documents;
            }

            _automationScope.SelectedItems!.Clear();
            foreach ( var path in stage.Scope.Where( documents.Contains ) )
            {
                _automationScope.SelectedItems.Add( path );
            }
        }
    }

    /// <summary>Limits the chosen stage to the documents chosen in its scope list, or to every content document when none is chosen.</summary>
    private void ScopeChosenAutomationStage()
    {
        if ( _showingAutomationScope.Suppressed || _automationScope?.SelectedItems is not { } selected )
            return;
        if ( Automation?.ScopeStage( SelectedAutomationStage, selected.OfType<string>() ) is not { } change )
            return;
        var ( plan, index, stage ) = change;
        ShowAutomationChange( plan,
            index,
            stage.Scope.IsEmpty ? ControlsText.Format( AutomationText.AutomationStageEveryDocument, stage.Name )
            : ControlsText.Format( AutomationText.AutomationStageScoped, stage.Name, stage.Scope.Length ) );
    }

    private void ToggleChosenAutomationStage()
    {
        if ( Automation?.ToggleStage( SelectedAutomationStage ) is not { } change )
            return;
        var ( plan, index, stage ) = change;
        ShowAutomationChange( plan, index, ControlsText.Format( stage.Enabled ? AutomationText.AutomationStageOn : AutomationText.AutomationStageOff, stage.Name ) );
    }

    private void RemoveChosenAutomationStage()
    {
        if ( Automation?.RemoveStage( SelectedAutomationStage ) is { } change )
        {
            ShowAutomationChange( change.Plan, change.Selected, ControlsText.Format( AutomationText.AutomationStageRemoved, change.Stage.Name ) );
        }
    }

    /// <summary>
    /// Runs the enabled stages over copies of the Revision with its valid drafts, reporting each stage as it starts; Cancel stops
    /// the run between stages or inside one. The book, its drafts and the history stay as they were whatever the outcome.
    /// </summary>
    public async Task DryRunAsync()
    {
        if ( host.CommandRefused( AutomationCommands.DryRun ) || Automation is not { } automation )
            return;
        string outcome;
        try
        {
            var preview = await automation.PreviewAsync( Started, step =>
                _automationState!.Text = ControlsText.Format( AutomationText.AutomationDryRunStage, step.Stage, step.StageCount, step.Name ) );
            if ( preview is null || !ReferenceEquals( preview, ShownAutomationPreview ) )
                return;
            outcome = preview.Refusal is { } refusal ? ControlsText.Format( AutomationText.AutomationDryRunRefused, refusal )
                : ControlsText.Format( AutomationText.AutomationDryRunSummary, preview.Stages.Count( stage => stage.Ran ), preview.Stages.Sum( stage => stage.Changes ), preview.Files.Length );
        }
        catch ( BookOperationRefusedException refused )
        {
            outcome = refused.Message;
        }

        if ( ReferenceEquals( automation, Automation ) )
        {
            ShowAutomationOutcome( outcome );
        }
        return;

        void Started()
        {
            _automationState!.Text = AutomationText.AutomationDryRunStarting;
            Refresh();
        }
    }

    private void CancelAutomationRun()
    {
        if ( Automation is not { CanCancel: true } automation )
            return;
        automation.Cancel();
        ShowAutomationOutcome( AutomationText.AutomationDryRunCanceled );
    }

    private void ShowAutomationOutcome( string outcome )
    {
        _automationState!.Text = outcome;
        host.Report( outcome );
        Refresh();
    }

    /// <summary>
    /// Writes the chosen stages of the shown dry run as one undoable step. The session reruns a choice that leaves stages out,
    /// and refuses a preview of another session or of a Revision changed since, writing nothing.
    /// </summary>
    public async Task ApplyAsync( LatestOperation.Ticket work )
    {
        if ( host.CommandRefused( AutomationCommands.Apply ) || Automation is not { } automation )
            return;
        try
        {
            var result = await automation.ApplyAsync( SelectedResultRows, work.Token );
            if ( result is not { } applied || !work.IsCurrent || !ReferenceEquals( automation, Automation ) )
                return;
            _automationState!.Text = AutomationText.AutomationDryRunRequired;
            if ( applied.Files == 0 )
            {
                host.Report( AutomationText.TransformRulesNothingWritten );
                return;
            }

            // Rebuilding the editors cancels the completed source workflow. The document view
            // still owns the confirmation unless it or the plan was replaced during refresh.
            await host.RefreshEditorsAsync();
            if ( ReferenceEquals( automation, Automation ) && ReferenceEquals( applied.Plan, automation.Plan ) )
            {
                host.Report( ControlsText.Format( AutomationText.AutomationApplied, applied.Stages, applied.Files ) );
            }
        }
        catch ( BookOperationRefusedException refused )
        {
            if ( work.IsCurrent && ReferenceEquals( automation, Automation ) )
            {
                host.Report( refused.Message );
            }
        }
        finally
        {
            if ( ReferenceEquals( automation, Automation ) )
            {
                Refresh();
            }
        }
    }
}
