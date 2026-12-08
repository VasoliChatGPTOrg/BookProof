using Avalonia.Automation;

namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>What every kind of transform rule has: its identity, its name, whether it runs and the documents it reads.</summary>
internal sealed record RuleHead( string Id, string Name, bool Enabled, TransformScope Scope );

/// <summary>
/// Edits ordered transform rules of one kind, lists the changes a dry run proposes, compares each change in its source
/// and lets the reviewer accept or reject them one by one (#454, #455). Nothing changes while the dialog is open: a dry
/// run reads copies of the Revision, Cancel keeps nothing, and only the explicit Apply returns the accepted changes of a
/// dry run that is current for the rules shown, which the owner writes as one undoable step after checking its sources again.
/// A kind of rule states its own fields, how a rule is created, checked and run, and how its changes read.
/// </summary>
internal abstract class OrderedRulesDialog<TRule, TSelection> : TransformReviewDialog<TSelection>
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
    private readonly Button _remove, _moveUp, _moveDown;
    private Control _editor = new Panel();
    private string? _selectedId;
    private readonly bool _forStage;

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
    protected OrderedRulesDialog( ImmutableArray<TRule> rules, ImmutableArray<string> documents, Func<ImmutableArray<TRule>, CancellationToken, Task<TSelection>> preview, bool forStage )
    {
        Rules = rules;
        _forStage = forStage;
        if ( forStage )
        {
            ApplyButton.Content = UiText.AutomationStageKeepRules;
            AutomationProperties.SetName( ApplyButton, UiText.AutomationStageKeepRules );
        }

        _preview = preview;
        _documentPaths = documents;
        Classes.Add( StudioClasses.TransformRulesDialog );
        _enabled = Toggle( "TransformRuleEnabled", UiText.TransformRuleEnabled );
        NameField = TextField( "TransformRuleName", "", UiText.TransformRuleName );
        NameField.MaxLength = TransformRuleSet.MaximumNameLength;
        _scope = ChoiceField( "TransformRuleScope",
            [ new( TransformScopeKind.AllContentDocuments, UiText.TransformRuleScopeAll ), new( TransformScopeKind.ListedResources, UiText.TransformRuleScopeListed ) ],
            TransformScopeKind.AllContentDocuments, UiText.TransformRuleScope );
        _documents.ItemsSource = documents;
        Register( "TransformRuleDocuments", _documents, UiText.TransformRuleDocuments );
        Register( "TransformRuleList", _ruleList, UiText.TransformRuleList );
        Register( "TransformRuleProblem", _problem );
        _remove = ActionButton( "TransformRuleRemove", UiText.TransformRuleRemove, RemoveSelected );
        _moveUp = ActionButton( "TransformRuleMoveUp", UiText.TransformRuleMoveUp, () => MoveSelected( - 1 ) );
        _moveDown = ActionButton( "TransformRuleMoveDown", UiText.TransformRuleMoveDown, () => MoveSelected( 1 ) );
    }

    protected override Task<TSelection> PreviewAsync( CancellationToken ct ) => _preview( Rules, ct );

    protected override bool RequiresAcceptedChanges => !_forStage;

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
        _editor = FormFields( [ _enabled, .. fields, Labeled( UiText.TransformRuleScope, _scope ), _documents ] );
        Content = PreviewForm( [ DialogTitle( title ), WrappedText( help ) ], ApplyButton, Body() );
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

    protected CheckBox Toggle( string name, string label ) => Register( name, new CheckBox
    {
        Content = label
    }, label );

    protected TextBox SourceField( string name, string label )
    {
        var field = TextField( name, "", label );
        field.MaxLength = TransformRuleSet.MaximumTextLength;
        field.FontFamily = Mono;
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
                Text( UiText.TransformRuleList, StudioClasses.Muted ), Wrap( ActionButton( "TransformRuleAdd", UiText.TransformRuleAdd, AddRule ), _remove, _moveUp, _moveDown )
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
        OnText( NameField, text => rule => WithHead( rule, Head( rule ) with
        {
            Name = text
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
        var rule = Create( UiText.Format( UiText.TransformRuleDefaultName, Rules.Length + 1 ) );
        Rules = Rules.Insert( IndexOf( _selectedId ) is var selected and >= 0 ? selected + 1 : Rules.Length, rule );
        Select( Head( rule ).Id );
        FirstField.Focus();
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
        var current = Selection is not null && PreviewCurrent;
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
        _problem.Text = Rules.IsEmpty ? UiText.TransformRuleNone
            : _fieldError ?? ( _selectedId is not null ? problems.GetValueOrDefault( _selectedId ) : null ) ?? "";
        _problem.IsVisible = _problem.Text.Length > 0;
    }

    private string RuleCaption( RuleHead rule, int index, bool invalid, bool current )
    {
        var caption = UiText.Format( UiText.TransformRuleRow, index + 1, rule.Name );
        if ( !rule.Enabled )
            return UiText.Format( UiText.TransformRuleRowOff, caption );
        if ( invalid )
            return UiText.Format( UiText.TransformRuleRowProblem, caption );
        return current && Selection!.Found( rule.Id ) is var ( changes, matches ) ? UiText.Format( UiText.TransformRuleRowFound, caption, changes, matches ) : caption;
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
