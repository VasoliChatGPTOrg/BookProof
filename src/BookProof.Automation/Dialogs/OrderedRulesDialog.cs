using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.Automation;

/// <summary>What every kind of transform rule has: its identity, its name, whether it runs and the documents it reads.</summary>
public sealed record RuleHead( string Id, string Name, bool Enabled, TransformScope Scope );

/// <summary>
/// Edits ordered transform rules of one kind, lists the changes a dry run proposes, compares each change in its source
/// and lets the reviewer accept or reject them one by one (#454, #455). Nothing changes while the dialog is open: a dry
/// run reads copies of the Revision, Cancel keeps nothing, and only the explicit Apply returns the accepted changes of a
/// dry run that is current for the rules shown, which the owner writes as one undoable step after checking its sources again.
/// A kind of rule states its own fields, how a rule is created, checked and run, and how its changes read.
/// </summary>
public abstract class OrderedRulesDialog<TRule, TSelection> : TransformReviewDialog<TSelection>
    where TRule : class
    where TSelection : class, ITransformSelection<TSelection>
{
    private readonly ImmutableArray<string> _documentPaths;
    private readonly Func<ImmutableArray<TRule>, CancellationToken, Task<TSelection>> _preview;
    private readonly ListBox _ruleList = new()
    {
        Classes = { StudioClasses.TransformRuleList }
    };
    private readonly CheckBox _enabled;
    private readonly ComboBox _scope;
    private readonly ListBox _documents = new()
    {
        SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
        Classes = { StudioClasses.TransformDocuments }
    };
    private readonly TextBlock _problem = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.FileError }
    };
    private readonly Button _remove, _moveUp, _moveDown, _dryRunSelected;

    /// <summary>The rule a per-rule dry run runs alone (#585), or null when the dry run runs every rule.</summary>
    private string? _soloRuleId;
    private Control _editor = new Panel();
    private string? _selectedId;
    private readonly RuleKindTabs? _tabs;
    private readonly Button? _import, _export;
    private readonly TextBlock _fileStatus = new()
    {
        TextWrapping = TextWrapping.Wrap,
        IsVisible = false
    };

    /// <summary>Why the last field edit was refused, shown until the rule is edited again or another is selected.</summary>
    private string? _fieldError;

    /// <summary>Entered while the editor shows a rule, so the field changes it makes are not read back as edits.</summary>
    private readonly SuppressionScope _showing = new();

    /// <summary>The rules in the order they run, as the editor holds them now.</summary>
    protected ImmutableArray<TRule> Rules { get; private set; }

    protected TextBox NameField { get; }

    /// <param name="rules">The rules in the order they run when the editor opens.</param>
    /// <param name="documents">The documents of the Revision the rules can be limited to.</param>
    /// <param name="preview">Runs rules over copies of the Revision; the selection it returns starts with every change accepted.</param>
    /// <param name="forStage">
    /// The rules belong to an automation stage (#598): the primary button keeps them for the stage once a dry run of them is current,
    /// and no change is applied, accepted or rejected here.
    /// </param>
    /// <param name="files">Imports and exports rules files of this kind (#585), or null when the editor offers neither.</param>
    /// <param name="tabs">The Text, CSS and HTML tab strip (#585), or null when the editor edits one kind only.</param>
    protected OrderedRulesDialog( ImmutableArray<TRule> rules, ImmutableArray<string> documents, Func<ImmutableArray<TRule>, CancellationToken, Task<TSelection>> preview, bool forStage,
        RuleFiles? files, RuleKindTabs? tabs )
    {
        _tabs = tabs;
        Rules = rules;
        RequiresAcceptedChanges = !forStage;
        if ( forStage )
        {
            ApplyButton.Content = AutomationText.AutomationStageKeepRules;
            AutomationProperties.SetName( ApplyButton, AutomationText.AutomationStageKeepRules );
        }

        _preview = preview;
        _documentPaths = documents;
        Classes.Add( StudioClasses.TransformRulesDialog );
        _enabled = Toggle( "TransformRuleEnabled", AutomationText.TransformRuleEnabled );
        NameField = Forms.TextField( "TransformRuleName", "", AutomationText.TransformRuleName );
        NameField.MaxLength = TransformRuleSet.MaximumNameLength;
        _scope = Forms.ChoiceField( "TransformRuleScope",
            [ new( TransformScopeKind.AllContentDocuments, AutomationText.TransformRuleScopeAll ), new( TransformScopeKind.ListedResources, AutomationText.TransformRuleScopeListed ) ],
            TransformScopeKind.AllContentDocuments, AutomationText.TransformRuleScope );
        _documents.ItemsSource = documents;
        Forms.Register( "TransformRuleDocuments", _documents, AutomationText.TransformRuleDocuments );
        Forms.Register( "TransformRuleList", _ruleList, AutomationText.TransformRuleList );
        Forms.Register( "TransformRuleProblem", _problem );
        _remove = Forms.ActionButton( "TransformRuleRemove", AutomationText.TransformRuleRemove, RemoveSelected );
        _moveUp = Forms.ActionButton( "TransformRuleMoveUp", AutomationText.TransformRuleMoveUp, () => MoveSelected( - 1 ) );
        _moveDown = Forms.ActionButton( "TransformRuleMoveDown", AutomationText.TransformRuleMoveDown, () => MoveSelected( 1 ) );
        _dryRunSelected = Forms.ActionButton( "TransformRuleDryRunSelected", AutomationText.TransformDryRunSelectedRule, () =>
        {
            _soloRuleId = _selectedId;
            StartDryRun();
        } );
        Forms.Register( "TransformRuleFileStatus", _fileStatus );
        if ( files is null )
            return;

        _import = Forms.ActionButton( "TransformRuleImport", AutomationText.TransformRulesImport, () => FileTask = ImportRulesAsync( files ) );
        _export = Forms.ActionButton( "TransformRuleExport", AutomationText.TransformRulesExport, () => FileTask = ExportRulesAsync( files ) );
    }

    /// <summary>The import or export in progress, if any; a test waits for it.</summary>
    public Task FileTask { get; private set; } = Task.CompletedTask;

    protected override Task<TSelection> PreviewAsync( CancellationToken ct ) => _preview( PreviewedRules, ct );

    protected override void DryRunRequested() => _soloRuleId = null;

    protected override string? SummaryNote => SoloRule is { } rule ? ControlsText.Format( AutomationText.TransformDryRunSelectedOnly, Head( rule ).Name ) : null;

    /// <summary>The rule a per-rule dry run runs alone while it is still listed.</summary>
    private TRule? SoloRule => _soloRuleId is { } id ? Rules.FirstOrDefault( rule => Head( rule ).Id == id ) : null;

    /// <summary>
    /// The rules the dry run runs: every rule, or for a per-rule dry run the same rules with every other one off, so the rule
    /// reads the text the rules before it leave unchanged. Apply then writes only that rule's accepted changes; the rules kept
    /// are those shown.
    /// </summary>
    protected ImmutableArray<TRule> PreviewedRules => SoloRule is { } solo
        ? [ .. Rules.Select( rule => ReferenceEquals( rule, solo ) ? rule : WithHead( rule, Head( rule ) with
        {
            Enabled = false
        } ) ) ]
        : Rules;

    /// <summary>The ordered rules the preview actually ran must still match the editor and its selected-run scope.</summary>
    protected bool MatchesPreviewRules( ImmutableArray<TRule> previewed ) => previewed.SequenceEqual( PreviewedRules );

    protected override bool RequiresAcceptedChanges { get; }

    protected override void PreviewEnded() => ShowRules( false );

    /// <summary>What the rule shares with every kind of rule.</summary>
    protected abstract RuleHead Head( TRule rule );

    /// <summary>The rule with another name, state or scope and its own fields as they are.</summary>
    protected abstract TRule WithHead( TRule rule, RuleHead head );

    /// <summary>A new enabled rule of this kind with nothing to do yet.</summary>
    protected abstract TRule Create( string name );

    /// <summary>Refuses rules that a rules file could not hold.</summary>
    /// <exception cref="InvalidDataException">A rule is unusable, with the reason.</exception>
    protected abstract void Require( ImmutableArray<TRule> rules );

    /// <summary>Why each rule that cannot run cannot, by rule id.</summary>
    protected abstract IEnumerable<TransformRuleProblem> Problems();

    /// <summary>The rules as a rules file of this kind states them.</summary>
    /// <exception cref="InvalidDataException">A rule cannot be stated in a rules file.</exception>
    protected abstract string Serialize( ImmutableArray<TRule> rules );

    /// <summary>The rules a rules file of this kind holds.</summary>
    /// <exception cref="InvalidDataException">The text is not a usable rules file of this kind.</exception>
    protected abstract ImmutableArray<TRule> Parse( string text );

    /// <summary>Loads the kind's own fields from a rule.</summary>
    protected abstract void Fill( TRule rule );

    /// <summary>The field a new rule is first typed into.</summary>
    protected abstract Control FirstField { get; }

    /// <summary>
    /// Lays the dialog out once the kind's own fields exist: the rules on the left with their editor below them, and the
    /// dry run's changes and comparison on the right. <paramref name="fields"/> are the editor's rows between the
    /// enabled switch and the scope.
    /// </summary>
    protected void Compose( string title, string help, bool addRule, params Control[] fields )
    {
        Title = title;
        _editor = FormFields( [ _enabled, .. fields, Labeled( AutomationText.TransformRuleScope, _scope ), _documents ] );
        Content = Forms.PreviewForm( [ .. KindTabs(), DialogTitle( title ), WrappedText( help ) ], ApplyButton, Body() );
        ObserveEditor();
        if ( addRule )
        {
            AddRule();
        }
        else
        {
            _selectedId = Rules.Select( rule => Head( rule ).Id ).FirstOrDefault();
            ShowRules( true );
        }

        ShowReview();
    }

    /// <summary>
    /// The tab strip: one toggle per kind, the shown kind checked. Choosing another kind keeps the rules shown with the project,
    /// as the owner keeps a confirmed editor's rules, closes this editor without applying anything and opens that kind's editor.
    /// </summary>
    private IEnumerable<Control> KindTabs()
    {
        if ( _tabs is null )
        {
            yield break;
        }
        ( AutomationStageKind Kind, string Name )[] kinds =
                [
                    ( AutomationStageKind.Text, "TransformRuleKindText" ),
                    ( AutomationStageKind.Css, "TransformRuleKindCss" ),
                    ( AutomationStageKind.Html, "TransformRuleKindHtml" )
                ];
        var strip = new WrapPanel();
        foreach ( var ( kind, name ) in kinds )
        {
            var label = AutomationCommands.StageTitle( kind );
            var tab = Forms.Register( name, new ToggleButton
            {
                Content = label,
                IsChecked = kind == _tabs.Current,
                Classes = { StudioClasses.Command }
            }, label );
            tab.Click += ( _, _ ) => SwitchKind( kind, tab );
            strip.Children.Add( tab );
        }

        yield return strip;
    }

    private void SwitchKind( AutomationStageKind kind, ToggleButton tab )
    {
        tab.IsChecked = kind == _tabs!.Current;
        if ( kind == _tabs.Current )
            return;
        try
        {
            _tabs.Switch( kind, Serialize( Rules ) );
            Close();
        }
        catch ( InvalidDataException refused )
        {
            ShowFileStatus( refused.Message, true );
        }
    }

    protected CheckBox Toggle( string name, string label ) => Forms.Register( name, new CheckBox
    {
        Content = label
    }, label );

    protected TextBox SourceField( string name, string label )
    {
        var field = Forms.TextField( name, "", label );
        field.MaxLength = TransformRuleSet.MaximumTextLength;
        field.FontFamily = Mono;
        field.FlowDirection = FlowDirection.LeftToRight;
        return field;
    }

    private Grid Body()
    {
        var rules = new Grid
        {
            RowDefinitions = new( "Auto,*,2*" ),
            Classes = { StudioClasses.TransformRulesPanel }
        };
        rules.Children.Add( new StackPanel
        {
            Classes = { StudioClasses.FieldLabel },
            Children =
            {
                Text( AutomationText.TransformRuleList, StudioClasses.Muted ),
                Wrap( [ Forms.ActionButton( "TransformRuleAdd", AutomationText.TransformRuleAdd, AddRule ), _remove, _moveUp, _moveDown, _dryRunSelected, .. new[] { _import, _export }.OfType<Button>() ] ),
                _fileStatus
            }
        } );
        Place( rules, _ruleList, 1 );
        Place( rules, new ScrollViewer
        {
            Classes = { StudioClasses.TransformRuleEditor },
            Content = new StackPanel
            {
                Classes = { StudioClasses.DialogForm },
                Children = { _editor, _problem }
            }
        }, 2 );
        var body = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.TransformRulesBody }
        };
        body.Children.Add( rules );
        Place( body, Review(), 0, 1 );
        return body;
    }

    private void ObserveEditor()
    {
        _ruleList.SelectionChanged += ( _, _ ) =>
        {
            if ( _showing.Suppressed || _ruleList.SelectedItem is not ViewChoice<string> chosen )
                return;
            _selectedId = chosen.Value;
            _fieldError = null;
            ShowRules( true );
        };
        _enabled.IsCheckedChanged += ( _, _ ) => EditHead( head => head with
        {
            Enabled = _enabled.IsChecked == true
        } );
        NameField.WhenTextChanges( () => EditHead( head => head with
        {
            Name = NameField.Text ?? ""
        } ) );
        _scope.SelectionChanged += ( _, _ ) => EditScope();
        _documents.SelectionChanged += ( _, _ ) => EditScope();
    }

    private void EditScope() => EditHead( head => head with
    {
        Scope = Chosen<TransformScopeKind>( _scope ) == TransformScopeKind.AllContentDocuments
            ? TransformScope.AllContentDocuments
            : TransformScope.Listed( _documentPaths.Where( path => _documents.SelectedItems!.Contains( path ) ) )
    } );

    private void EditHead( Func<RuleHead, RuleHead> edit ) => EditSelected( rule => WithHead( rule, edit( Head( rule ) ) ) );

    /// <summary>Edits the selected rule from a field's text as soon as the text changes, before any later input is read.</summary>
    protected void OnText( TextBox field, Func<string, Func<TRule, TRule>> edit ) => field.WhenTextChanges( () => EditSelected( edit( field.Text ?? "" ) ) );

    protected static T Chosen<T>( ComboBox choice ) => ( ( DialogOption<T> ) choice.SelectedItem! ).Value;

    protected static void Select<T>( ComboBox choice, T value ) =>
        choice.SelectedItem = choice.Items.OfType<DialogOption<T>>().First( option => EqualityComparer<T>.Default.Equals( option.Value, value ) );

    private int IndexOf( string? id ) => id is null ? - 1 : Rules.IndexOf( Rules.FirstOrDefault( rule => Head( rule ).Id == id )! );

    private TRule? SelectedRule() => IndexOf( _selectedId ) is var index and >= 0 ? Rules[ index ] : null;

    /// <summary>Replaces the selected rule by its edited copy; an edit the rule set refuses is explained and leaves the rule as it was.</summary>
    protected void EditSelected( Func<TRule, TRule> edit )
    {
        if ( _showing.Suppressed || SelectedRule() is not { } rule )
            return;
        try
        {
            var edited = Rules.Replace( rule, edit( rule ) );
            Require( edited );
            Rules = edited;
            _fieldError = null;
        }
        catch ( InvalidDataException refused )
        {
            _fieldError = refused.Message;
        }

        ShowRules( false );
        ShowReview();
    }

    private void AddRule()
    {
        var rule = Create( ControlsText.Format( AutomationText.TransformRuleDefaultName, Rules.Length + 1 ) );
        Rules = Rules.Insert( IndexOf( _selectedId ) is var selected and >= 0 ? selected + 1 : Rules.Length, rule );
        Select( Head( rule ).Id );
        FirstField.Focus();
    }

    /// <summary>
    /// Replaces the rules by those of a chosen rules file of this kind. A file that cannot be read, or that holds another kind of
    /// rule, changes nothing and says why; the dry run of the rules shown before is no longer current either way the rules change.
    /// </summary>
    private async Task ImportRulesAsync( RuleFiles files )
    {
        try
        {
            if ( await files.Open() is not { } file )
                return;
            var rules = Parse( file.Text );
            Rules = rules;
            ShowFileStatus( ControlsText.Format( AutomationText.TransformRulesImported, rules.Length, file.Name ), false );
            Select( rules.IsEmpty ? null : Head( rules[ 0 ] ).Id );
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or IOException or UnauthorizedAccessException )
        {
            ShowFileStatus( ControlsText.Format( AutomationText.TransformRulesNotImported, FailureReason.Of( refused ) ), true );
        }
    }

    /// <summary>Writes the rules shown, in order and with their state and scope, as a rules file of this kind; nothing else changes.</summary>
    private async Task ExportRulesAsync( RuleFiles files )
    {
        try
        {
            if ( await files.Save( Serialize( Rules ) ) is { } name )
            {
                ShowFileStatus( ControlsText.Format( AutomationText.TransformRulesExported, Rules.Length, name ), false );
            }
        }
        catch ( Exception refused ) when ( refused is InvalidDataException or BookOperationRefusedException or IOException or UnauthorizedAccessException )
        {
            ShowFileStatus( ControlsText.Format( AutomationText.TransformRulesNotExported, FailureReason.Of( refused ) ), true );
        }
    }

    private void ShowFileStatus( string text, bool refused )
    {
        _fileStatus.Text = text;
        _fileStatus.IsVisible = true;
        _fileStatus.Classes.Set( StudioClasses.FileError, refused );
        _fileStatus.Classes.Set( StudioClasses.Muted, !refused );
    }

    private void RemoveSelected()
    {
        if ( IndexOf( _selectedId ) is not ( var index and >= 0 ) )
            return;
        Rules = Rules.RemoveAt( index );
        Select( Rules.IsEmpty ? null : Head( Rules[ Math.Min( index, Rules.Length - 1 ) ] ).Id );
    }

    private void Select( string? id )
    {
        _selectedId = id;
        _fieldError = null;
        ShowRules( true );
        ShowReview();
    }

    private void MoveSelected( int step )
    {
        var from = IndexOf( _selectedId );
        var index = from + step;
        if ( from < 0 || index < 0 || index >= Rules.Length )
            return;
        Rules = Rules.RemoveAt( from ).Insert( index, Rules[ from ] );
        ShowRules( false );
        ShowReview();
    }

    /// <summary>
    /// Lists the rules in order, each with whether it is off or cannot run and what the current dry run found for it, and
    /// shows the selected rule's problem. <paramref name="fill"/> also loads the selected rule into the editor, which an edit
    /// made in the editor itself does not, so the field being typed in keeps its caret.
    /// </summary>
    private void ShowRules( bool fill )
    {
        var problems = Problems().ToDictionary( problem => problem.RuleId, problem => problem.Message, StringComparer.Ordinal );
        var current = CurrentSelection is not null;
        using ( _showing.Enter() )
        {
            ViewChoice<string>[] rows = [ .. Rules.Select( Head ).Select( ( head, index ) => new ViewChoice<string>( head.Id, RuleCaption( head, index, problems.ContainsKey( head.Id ), current ) ) ) ];
            _ruleList.ItemsSource = rows;
            _ruleList.SelectedItem = rows.FirstOrDefault( row => row.Value == _selectedId );
            var rule = SelectedRule();
            _editor.IsEnabled = rule is not null;
            if ( fill && rule is not null )
            {
                FillHead( Head( rule ) );
                Fill( rule );
            }
        }

        // The documents a rule may list are offered only while its scope lists documents.
        var position = IndexOf( _selectedId );
        _documents.IsVisible = position >= 0 && Head( Rules[ position ] ).Scope.Kind == TransformScopeKind.ListedResources;
        _remove.IsEnabled = position >= 0;
        _moveUp.IsEnabled = position > 0;
        _moveDown.IsEnabled = position >= 0 && position < Rules.Length - 1;
        _export?.IsEnabled = !Rules.IsEmpty;
        _dryRunSelected.IsEnabled = position >= 0 && Head( Rules[ position ] ).Enabled;
        _problem.Text = Rules.IsEmpty ? AutomationText.TransformRuleNone
            : _fieldError ?? ( _selectedId is not null ? problems.GetValueOrDefault( _selectedId ) : null ) ?? "";
        _problem.IsVisible = _problem.Text.Length > 0;
    }

    private string RuleCaption( RuleHead rule, int index, bool invalid, bool current )
    {
        var caption = ControlsText.Format( AutomationText.TransformRuleRow, index + 1, rule.Name );
        if ( !rule.Enabled )
            return ControlsText.Format( AutomationText.TransformRuleRowOff, caption );
        if ( invalid )
            return ControlsText.Format( AutomationText.TransformRuleRowProblem, caption );
        return current && Selection!.Found( rule.Id ) is var ( changes, matches ) ? ControlsText.Format( AutomationText.TransformRuleRowFound, caption, changes, matches ) : caption;
    }

    private void FillHead( RuleHead head )
    {
        _enabled.IsChecked = head.Enabled;
        NameField.Text = head.Name;
        Select( _scope, head.Scope.Kind );
        _documents.SelectedItems!.Clear();
        foreach ( var path in head.Scope.Paths.Where( _documentPaths.Contains ) )
        {
            _documents.SelectedItems.Add( path );
        }
    }
}
