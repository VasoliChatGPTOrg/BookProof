using Avalonia.Controls.Templates;
using Vipl.BookProof.App.Dialogs.Transforms;

namespace Vipl.BookProof.App;

/// <summary>
/// The Automation panel of the Automation workspace (#598, the UI of the #469 plan): the ordered stages of the window's plan,
/// each one set of text, CSS or HTML rules edited in its own rule editor; a dry run over copies of the Revision with its
/// progress and Cancel; what each stage did, the documents the plan changes and each one's exact line comparison; and Apply
/// of the chosen stages as one undoable step through the session's guarded automation path. The plan is saved with the project
/// and exported or imported as a plan file; nothing changes the book before Apply.
/// </summary>
public sealed partial class StudioWindow
{
    private const string AutomationPane = "automation";
    private const string AutomationDryRunCommand = "automation-dry-run";
    private const string AutomationApplyCommand = "automation-apply";
    private const string AutomationImportCommand = "automation-import";
    private const string AutomationExportCommand = "automation-export";

    private ListBox? _automationStages;
    private ListBox? _automationResults;
    private ListBox? _automationScope;
    private TextBlock? _automationScopeHeading;

    /// <summary>Entered while the panel shows the chosen stage's scope, so showing it is not read back as an edit.</summary>
    private readonly SuppressionScope _showingAutomationScope = new();
    private ListBox? _automationFiles;
    private TextBlock? _automationState;
    private SelectableTextBlock? _automationComparison;
    private Button[] _automationStageButtons = [];
    private Button? _automationCancel;

    /// <summary>Cancels the dry run in progress; null while none runs. The run owns its token source.</summary>
    private Action? _cancelAutomationRun;
    private ( string? Text, AutomationPlan Plan )? _readAutomationPlan;

    /// <summary>The project's automation plan; it is saved with the project and travels as a plan file.</summary>
    internal AutomationPlan AutomationPlan
    {
        get
        {
            // The same plan is returned while its file text is unchanged, so a dry run can tell whether its plan is still the plan.
            var text = State.AutomationPlan;
            if ( _readAutomationPlan is not { } read || read.Text != text )
            {
                _readAutomationPlan = read = ( text, text is null ? new( [] ) : AutomationPlanFile.Parse( text ) );
            }

            return read.Plan;
        }
        private set
        {
            State.AutomationPlan = KeepRulesFile( State.AutomationPlan, value.Stages.IsEmpty ? null : AutomationPlanFile.Serialize( value ) );
            _readAutomationPlan = ( State.AutomationPlan, value );
        }
    }

    /// <summary>The dry run of the current plan, or null before one and once the plan changed.</summary>
    internal AutomationPreview? ShownAutomationPreview { get; private set; }

    private void RegisterAutomationCommands()
    {
        _commandRouter.Register( AutomationDryRunCommand, RunAutomationDryRunAsync, AutomationDryRunUnavailable );
        _commandRouter.Register( AutomationApplyCommand, ApplyAutomationPlanAsync, AutomationApplyUnavailable );
        _commandRouter.Register( AutomationImportCommand, ImportAutomationPlanAsync );
        _commandRouter.Register( AutomationExportCommand, ExportAutomationPlanAsync, () => AutomationPlan.Stages.IsEmpty ? UiText.AutomationPlanEmpty : null );
    }

    private string? AutomationDryRunUnavailable() => RevisionUnavailable()
        ?? ( AutomationPlan.Stages.IsEmpty ? UiText.AutomationPlanEmpty : null )
        ?? ( _cancelAutomationRun is not null ? UiText.AutomationDryRunRunning : null );

    private string? AutomationApplyUnavailable() => RevisionUnavailable()
        ?? ( _cancelAutomationRun is not null ? UiText.AutomationDryRunRunning : null )
        ?? ( ShownAutomationPreview is not { } preview ? UiText.AutomationDryRunFirst
            : preview.Refusal ?? ( ChosenAutomationStages().Length == 0 ? UiText.AutomationNoStageChosen : null ) );

    private StackPanel AutomationPanelContent()
    {
        _automationStages = RegisterControl( _names, "StudioAutomationStages", RowList() );
        Describe( _automationStages, UiText.AutomationStages );
        _automationStages.SelectionChanged += ( _, _ ) => ShowAutomationPanel();
        _automationStageButtons =
        [
            PanelButton( "StudioAutomationAddText", UiText.AutomationAddTextStage, () => _ = EditAutomationStageAsync( null, AutomationStageKind.Text ) ),
            PanelButton( "StudioAutomationAddCss", UiText.AutomationAddCssStage, () => _ = EditAutomationStageAsync( null, AutomationStageKind.Css ) ),
            PanelButton( "StudioAutomationAddHtml", UiText.AutomationAddHtmlStage, () => _ = EditAutomationStageAsync( null, AutomationStageKind.Html ) ),
            PanelButton( "StudioAutomationAddMove", UiText.AutomationAddMoveStage, () => _ = EditAutomationStageAsync( null, AutomationStageKind.Move ) ),
            PanelButton( "StudioAutomationEdit", UiText.AutomationEditStage, () => _ = EditChosenAutomationStageAsync() ),
            PanelButton( "StudioAutomationUp", UiText.TransformRuleMoveUp, () => MoveChosenAutomationStage( - 1 ) ),
            PanelButton( "StudioAutomationDown", UiText.TransformRuleMoveDown, () => MoveChosenAutomationStage( 1 ) ),
            PanelButton( "StudioAutomationToggle", UiText.AutomationToggleStage, ToggleChosenAutomationStage ),
            PanelButton( "StudioAutomationRemove", UiText.AutomationRemoveStage, RemoveChosenAutomationStage )
        ];
        _automationScope = RegisterControl( _names, "StudioAutomationScope", new ListBox
        {
            SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle
        } );
        Describe( _automationScope, UiText.AutomationStageScope );
        _automationScope.SelectionChanged += ( _, _ ) => ScopeChosenAutomationStage();
        _automationScopeHeading = Heading( UiText.AutomationStageScope );
        _automationState = RegisterControl( _names, "StudioAutomationState", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        _automationCancel = PanelButton( "StudioAutomationCancel", UiText.Cancel, () => _cancelAutomationRun?.Invoke() );
        _automationResults = RegisterControl( _names, "StudioAutomationResults", RowList() );
        _automationResults.SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle;
        Describe( _automationResults, UiText.AutomationStageResults );
        _automationResults.SelectionChanged += ( _, _ ) => UpdateAutomationCommands();
        _automationFiles = RegisterControl( _names, "StudioAutomationFiles", RowList() );
        Describe( _automationFiles, UiText.AutomationChangedDocuments );
        _automationFiles.SelectionChanged += ( _, _ ) => ShowAutomationComparison();
        _automationComparison = RegisterControl( _names, "StudioAutomationComparison", new SelectableTextBlock
        {
            FontFamily = Mono,
            TextWrapping = TextWrapping.NoWrap
        } );
        Describe( _automationComparison, UiText.AutomationComparison );
        var panel = new StackPanel
        {
            Children =
            {
                // The buttons wrap in the narrow panel rather than being cut off.
                Heading( UiText.AutomationStages ),
                _automationStages,
                Wrap( _automationStageButtons ),
                _automationScopeHeading,
                _automationScope,
                Wrap( Cmd( AutomationDryRunCommand, UiText.AutomationDryRun, "skip" ), _automationCancel, Cmd( AutomationApplyCommand, UiText.AutomationApply, "apply-next" ) ),
                _automationState,
                Heading( UiText.AutomationResultsHeading ),
                _automationResults,
                Heading( UiText.AutomationChangedDocuments ),
                _automationFiles,
                new ScrollViewer
                {
                    Content = _automationComparison,
                    HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                    MaxHeight = StudioLayout.Number( "Automation.ComparisonHeight" )
                },
                Wrap( Cmd( AutomationImportCommand, UiText.AutomationImport, "download" ), Cmd( AutomationExportCommand, UiText.AutomationExport, "upload" ) )
            }
        };
        panel.AttachedToVisualTree += ( _, _ ) => ShowAutomationPanel();
        return panel;

        static ListBox RowList() => new()
        {
            ItemTemplate = new FuncDataTemplate<ViewChoice<int>?>( ( option, _ ) => new TextBlock
            {
                Text = option?.Caption ?? "",
                TextWrapping = TextWrapping.Wrap
            } )
        };
    }

    /// <summary>Shows the plan, the last dry run and which stage buttons apply to the chosen stage.</summary>
    private void ShowAutomationPanel()
    {
        if ( _automationStages is null || _automationResults is null || _automationFiles is null || _automationState is null )
            return;
        var chosen = _automationStages.SelectedIndex;
        var stages = AutomationPlan.Stages;
        if ( !stages.Select( ( stage, index ) => AutomationStageRow( stage, index ) ).SequenceEqual( _automationStages.Items.OfType<ViewChoice<int>>() ) )
        {
            _automationStages.ItemsSource = stages.Select( ( stage, index ) => new ViewChoice<int>( index, AutomationStageRow( stage, index ).Caption ) ).ToArray();
            _automationStages.SelectedIndex = Math.Min( chosen, stages.Length - 1 );
        }

        var selected = _automationStages.SelectedIndex;
        var running = _cancelAutomationRun is not null;
        var room = stages.Length < AutomationPlan.MaximumStages;
        bool[] enabled = [ room, room, room, room, selected >= 0, selected > 0, selected >= 0 && selected < stages.Length - 1, selected >= 0, selected >= 0 ];
        foreach ( var ( button, on ) in _automationStageButtons.Zip( enabled ) )
        {
            button.IsEnabled = on && !running;
        }

        _automationCancel!.IsEnabled = running;
        ShowAutomationScope( selected >= 0 ? stages[ selected ] : null );
        var preview = ShownAutomationPreview;
        var results = preview?.Stages.Select( stage => new ViewChoice<int>( stage.Number, AutomationResultRow( stage ) ) ).ToArray() ?? [];
        if ( !results.SequenceEqual( _automationResults.Items.OfType<ViewChoice<int>>() ) )
        {
            _automationResults.ItemsSource = results;
            foreach ( var row in results.Where( row => preview!.Stages[ row.Value - 1 ] is { Ran: true, Changes: > 0 } ) )
            {
                _automationResults.Selection.Select( row.Value - 1 );
            }

            _automationFiles.ItemsSource = preview?.Files.Select( ( file, index ) => new ViewChoice<int>( index, file.Path ) ).ToArray() ?? [];
            _automationFiles.SelectedIndex = preview?.Files.IsEmpty == false ? 0 : - 1;
        }

        ShowAutomationComparison();
        UpdateAutomationCommands();
    }

    /// <summary>Enables each automation command wherever it is placed while it is available.</summary>
    private void UpdateAutomationCommands()
    {
        foreach ( var id in new[]
        {
            AutomationDryRunCommand, AutomationApplyCommand, AutomationImportCommand, AutomationExportCommand
        } )
        {
            foreach ( var control in Commands.GetValueOrDefault( id ) ?? [] )
            {
                control.IsEnabled = CommandUnavailable( id ) is null;
            }
        }
    }

    private static ViewChoice<int> AutomationStageRow( AutomationStage stage, int index ) => new( index,
        UiText.Format( stage.Enabled ? UiText.AutomationStageRow : UiText.AutomationStageRowOff,
            index + 1,
            stage.Name,
            AutomationKindTitle( stage.Kind ),
            stage.Kind switch
            {
                AutomationStageKind.Css => stage.CssRules!.Rules.Length,
                AutomationStageKind.Html => stage.HtmlRules!.Rules.Length,
                AutomationStageKind.Move => 1,
                _ => stage.TextRules!.Rules.Length
            } ) );

    private static string AutomationResultRow( AutomationStageResult stage ) => stage switch
    {
        { Refusal: { } refusal } => UiText.Format( UiText.AutomationResultRefused, stage.Number, stage.Name, refusal ),
        { Ran: false } => UiText.Format( UiText.AutomationResultSkipped, stage.Number, stage.Name ),
        _ => UiText.Format( UiText.AutomationResultRan, stage.Number, stage.Name, stage.Changes, stage.ChangedPaths.Length )
    };

    private static string AutomationKindTitle( AutomationStageKind kind ) => kind switch
    {
        AutomationStageKind.Css => UiText.AutomationKindCss,
        AutomationStageKind.Html => UiText.AutomationKindHtml,
        AutomationStageKind.Move => UiText.AutomationKindMove,
        _ => UiText.AutomationKindText
    };

    /// <summary>The changed lines of the chosen document as the whole plan leaves it, with their line numbers before and after.</summary>
    private void ShowAutomationComparison()
    {
        if ( _automationComparison is null )
            return;
        if ( ShownAutomationPreview is not { } preview || _automationFiles?.SelectedItem is not ViewChoice<int> row || row.Value >= preview.Files.Length )
        {
            _automationComparison.Text = "";
            return;
        }

        _automationComparison.Text = ChangedLines.Of( preview.Files[ row.Value ] );
    }

    /// <summary>The one-based numbers of the chosen stages that ran.</summary>
    private int[] ChosenAutomationStages() => ShownAutomationPreview is not { } preview || _automationResults is null
        ? []
        : [ .. _automationResults.Selection.SelectedIndexes.Where( index => index < preview.Stages.Length && preview.Stages[ index ].Ran ).Select( index => index + 1 ).Order() ];

    /// <summary>Replaces the plan; its dry run no longer describes it.</summary>
    private void ChangeAutomationPlan( AutomationPlan plan, int selected, string status )
    {
        AutomationPlan = plan;
        ShownAutomationPreview = null;
        _automationState?.Text = UiText.AutomationDryRunRequired;
        ShowAutomationPanel();
        _automationStages?.SelectedIndex = selected;
        GlobalStatus.Text = status;
    }

    private Task EditChosenAutomationStageAsync() => _automationStages?.SelectedIndex is >= 0 and var index
        ? EditAutomationStageAsync( index, AutomationPlan.Stages[ index ].Kind )
        : Task.CompletedTask;

    /// <summary>
    /// Edits the rules of a stage, or of a new stage of a kind, in that kind's rule editor. Its dry run reads the Revision as it
    /// stands; the rules it returns replace the stage's and nothing is applied.
    /// </summary>
    private async Task EditAutomationStageAsync( int? index, AutomationStageKind kind )
    {
        if ( RevisionUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        ImmutableArray<string> documents = [ .. session.Project.After!.AllDocuments.Select( document => document.Path ) ];
        var stage = index is { } at ? AutomationPlan.Stages[ at ] : null;
        var name = stage?.Name ?? UiText.Format( UiText.NumberedName, AutomationKindTitle( kind ), AutomationPlan.Stages.Length + 1 );
        var edited = kind switch
        {
            AutomationStageKind.Css => await Dialogs.CssRulesAsync( this, new( stage?.CssRules ?? CssTransformRuleSet.Empty, documents, session.PreviewCssTransformsAsync, true, RuleFiles,
                !session.Project.Profile.AllowInlineStyles ) ) is { } css
                ? AutomationStage.Of( name, css.Rules )
                : null,
            AutomationStageKind.Move => await Dialogs.MoveElementsAsync( this, new( session.PreviewHtmlMoveAsync, stage?.MoveRule, true ) ) is { } move
                ? AutomationStage.Of( name, move.Rule with
                {
                    Name = name
                } )
                : null,
            AutomationStageKind.Html => await Dialogs.HtmlRulesAsync( this, new( stage?.HtmlRules ?? HtmlTransformRuleSet.Empty, documents, session.PreviewHtmlTransformsAsync, true, RuleFiles ) ) is { } html
                ? AutomationStage.Of( name, html.Rules )
                : null,
            _ => await Dialogs.TransformRulesAsync( this, new( stage?.TextRules ?? TransformRuleSet.Empty, stage is null, documents, session.PreviewTextTransformsAsync, true, RuleFiles ) ) is { } text
                ? AutomationStage.Of( name, text.Rules )
                : null
        };
        if ( edited is null || _closed || !ReferenceEquals( session, Session ) || stage is not null && !ReferenceEquals( AutomationPlan.Stages.ElementAtOrDefault( index!.Value ), stage ) )
            return;
        edited = edited with
        {
            Enabled = stage?.Enabled ?? true,
            Scope = stage?.Scope ?? []
        };
        var stages = index is { } position ? AutomationPlan.Stages.SetItem( position, edited ) : AutomationPlan.Stages.Add( edited );
        ChangeAutomationPlan( new( stages ), index ?? stages.Length - 1, UiText.Format( UiText.AutomationStageKept, edited.Name ) );
    }

    private void MoveChosenAutomationStage( int step )
    {
        var index = _automationStages?.SelectedIndex ?? - 1;
        if ( index < 0 || index + step < 0 || index + step >= AutomationPlan.Stages.Length )
            return;
        ChangeAutomationPlan( AutomationPlan.Moved( index, index + step ), index + step, UiText.Format( UiText.AutomationStageMoved, AutomationPlan.Stages[ index ].Name, index + step + 1 ) );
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
            string[] documents = [ .. Session.Project.After?.Documents.Select( document => document.Path ) ?? [] ];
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
        var index = _automationStages?.SelectedIndex ?? - 1;
        if ( _showingAutomationScope.Suppressed || index < 0 )
            return;
        ImmutableArray<string> scope = [ .. _automationScope!.SelectedItems!.OfType<string>().Order( StringComparer.Ordinal ) ];
        var stage = AutomationPlan.Stages[ index ];
        if ( stage.Scope.SequenceEqual( scope ) )
            return;
        ChangeAutomationPlan( AutomationPlan.With( index, current => current with
        {
            Scope = scope
        } ),
            index,
            scope.IsEmpty ? UiText.Format( UiText.AutomationStageEveryDocument, stage.Name ) : UiText.Format( UiText.AutomationStageScoped, stage.Name, scope.Length ) );
    }

    private void ToggleChosenAutomationStage()
    {
        var index = _automationStages?.SelectedIndex ?? - 1;
        if ( index < 0 )
            return;
        var plan = AutomationPlan.With( index, stage => stage with
        {
            Enabled = !stage.Enabled
        } );
        var stage = plan.Stages[ index ];
        ChangeAutomationPlan( plan, index, UiText.Format( stage.Enabled ? UiText.AutomationStageOn : UiText.AutomationStageOff, stage.Name ) );
    }

    private void RemoveChosenAutomationStage()
    {
        var index = _automationStages?.SelectedIndex ?? - 1;
        if ( index < 0 )
            return;
        var name = AutomationPlan.Stages[ index ].Name;
        ChangeAutomationPlan( new( AutomationPlan.Stages.RemoveAt( index ) ), Math.Min( index, AutomationPlan.Stages.Length - 2 ), UiText.Format( UiText.AutomationStageRemoved, name ) );
    }

    /// <summary>
    /// Runs the enabled stages over copies of the Revision with its valid drafts, reporting each stage as it starts; Cancel stops
    /// the run between stages or inside one. The book, its drafts and the history stay as they were whatever the outcome.
    /// </summary>
    private async Task RunAutomationDryRunAsync()
    {
        if ( CommandRefused( AutomationDryRunCommand ) )
            return;
        using var run = new CancellationTokenSource();
        Action cancel = run.Cancel;
        _cancelAutomationRun = cancel;
        var session = Session;
        var plan = AutomationPlan;
        ShownAutomationPreview = null;
        _automationState!.Text = UiText.AutomationDryRunStarting;
        ShowAutomationPanel();
        var progress = new Progress<AutomationProgress>( step =>
        {
            if ( ReferenceEquals( _cancelAutomationRun, cancel ) )
            {
                _automationState.Text = UiText.Format( UiText.AutomationDryRunStage, step.Stage, step.StageCount, step.Name );
            }
        } );
        string outcome;
        try
        {
            var preview = await session.PreviewAutomationAsync( plan, progress, run.Token );
            if ( ReferenceEquals( session, Session ) && ReferenceEquals( plan, AutomationPlan ) )
            {
                ShownAutomationPreview = preview;
            }

            outcome = !ReferenceEquals( plan, AutomationPlan ) ? UiText.AutomationDryRunRequired
                : preview.Refusal is { } refusal ? UiText.Format( UiText.AutomationDryRunRefused, refusal )
                : UiText.Format( UiText.AutomationDryRunSummary, preview.Stages.Count( stage => stage.Ran ), preview.Stages.Sum( stage => stage.Changes ), preview.Files.Length );
        }
        catch ( OperationCanceledException ) when ( run.IsCancellationRequested )
        {
            outcome = UiText.AutomationDryRunCanceled;
        }
        catch ( BookOperationRefusedException refused )
        {
            outcome = refused.Message;
        }
        finally
        {
            _cancelAutomationRun = null;
        }

        _automationState.Text = outcome;
        GlobalStatus.Text = outcome;
        ShowAutomationPanel();
    }

    /// <summary>
    /// Writes the chosen stages of the shown dry run as one undoable step. The session reruns a choice that leaves stages out,
    /// and refuses a preview of another session or of a Revision changed since, writing nothing.
    /// </summary>
    private Task ApplyAutomationPlanAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( AutomationApplyCommand ) )
            return;
        var preview = ShownAutomationPreview!;
        var chosen = ChosenAutomationStages();
        var every = preview.Stages.Where( stage => stage.Ran ).Select( stage => stage.Number ).SequenceEqual( chosen );
        try
        {
            var written = await Session.ApplyAutomationAsync( preview, every ? null : chosen, work.Token );
            ShownAutomationPreview = null;
            _automationState!.Text = UiText.AutomationDryRunRequired;
            if ( written.IsEmpty )
            {
                GlobalStatus.Text = UiText.TransformRulesNothingWritten;
                return;
            }

            await RefreshLiveAsync( false );
            GlobalStatus.Text = UiText.Format( UiText.AutomationApplied, chosen.Length, written.Length );
        }
        catch ( BookOperationRefusedException refused )
        {
            GlobalStatus.Text = refused.Message;
        }
        finally
        {
            ShowAutomationPanel();
        }
    } );

    /// <summary>Reads a plan file in place of the window's plan; a file that is not a usable plan changes nothing and is explained.</summary>
    private async Task ImportAutomationPlanAsync()
    {
        if ( await PickLiveAsync( UiText.AutomationImport, [ FilePatterns.AutomationPlanPattern ] ) is not { } path || _closed )
            return;
        try
        {
            var bytes = await Storage.ReadResourceAsync( path, CancellationToken.None );
            if ( _closed )
                return;
            var plan = AutomationPlanFile.Parse( System.Text.Encoding.UTF8.GetString( bytes.AsSpan() ) );
            ChangeAutomationPlan( plan, plan.Stages.IsEmpty ? - 1 : 0, UiText.Format( UiText.AutomationImported, plan.Stages.Length, Path.GetFileName( path ) ) );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            GlobalStatus.Text = UiText.Format( UiText.AutomationNotImported, Path.GetFileName( path ), refused.Message );
        }
    }

    /// <summary>Writes the window's plan as a portable versioned plan file. Neither the project nor a book changes.</summary>
    private async Task ExportAutomationPlanAsync()
    {
        if ( CommandRefused( AutomationExportCommand ) )
            return;
        var plan = AutomationPlan;
        if ( await SaveLivePathAsync( FilePatterns.AutomationPlanFileName, FilePatterns.AutomationPlanPattern ) is not { } path || _closed )
            return;
        try
        {
            await Storage.WriteAutomationPlanAsync( plan, path, ProtectedFileInputs() );
            GlobalStatus.Text = UiText.Format( UiText.AutomationExported, plan.Stages.Length, Path.GetFileName( path ) );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or BookOperationRefusedException or IOException or UnauthorizedAccessException )
        {
            GlobalStatus.Text = refused.Message;
        }
    }
}
