namespace Vipl.BookProof.App.Dialogs.Transforms;

/// <summary>What the transform rule editor starts from: the rules, whether to add one, the content documents a scope may list and the dry run.</summary>
/// <param name="Preview">Runs the rules over copies of the Revision and changes nothing; it is refused with the reason when the rules cannot run.</param>
internal sealed record TransformRulesRequest( TransformRuleSet Rules, bool AddRule, ImmutableArray<string> Documents,
    Func<TransformRuleSet, CancellationToken, Task<TextTransformPreview>> Preview );

/// <summary>The rules as the editor leaves them and the changes of their current dry run the reviewer accepted.</summary>
internal sealed record TransformRulesChoice( TransformRuleSet Rules, TextTransformSelection Changes );

/// <summary>
/// Edits ordered text transform rules, lists the changes a dry run proposes, compares each change in its source and lets
/// the reviewer accept or reject them one by one (#454). Nothing changes while the dialog is open: a dry run reads copies
/// of the Revision, Cancel keeps nothing, and only the explicit Apply returns the accepted changes of a dry run that is
/// current for the rules shown, which the owner writes as one undoable step after checking its sources again.
/// </summary>
internal sealed partial class TransformRulesDialog : StudioDialog, IDisposable
{
    private readonly TransformRulesRequest _request;
    private readonly ListBox _ruleList = new()
    {
        Classes = { "studio-transform-rule-list" }
    };
    private readonly CheckBox _enabled, _matchCase, _wholeWord;
    private readonly TextBox _name, _pattern, _replacement;
    private readonly ComboBox _kind, _scope;
    private readonly ListBox _documents = new()
    {
        SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle,
        Classes = { "studio-transform-documents" }
    };
    private readonly TextBlock _problem = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Classes = { "studio-file-error" }
    };
    private readonly Button _remove, _moveUp, _moveDown;
    private readonly Control _editor;
    private TransformRuleSet _rules;
    private string? _selectedId;

    /// <summary>Why the last field edit was refused, shown until the rule is edited again or another is selected.</summary>
    private string? _fieldError;

    /// <summary>Entered while the editor shows a rule, so the field changes it makes are not read back as edits.</summary>
    private readonly SuppressionScope _showing = new();

    internal TransformRulesDialog( TransformRulesRequest request )
    {
        _request = request;
        _rules = request.Rules;
        Classes.Add( "studio-transform-rules-dialog" );
        Title = UiText.PrintCommandTextRules;
        _enabled = Toggle( "TransformRuleEnabled", UiText.TransformRuleEnabled );
        _matchCase = Toggle( "TransformRuleMatchCase", UiText.TransformRuleMatchCase );
        _wholeWord = Toggle( "TransformRuleWholeWord", UiText.TransformRuleWholeWord );
        _name = TextField( "TransformRuleName", "", UiText.TransformRuleName );
        _name.MaxLength = TransformRuleSet.MaximumNameLength;
        _pattern = SourceField( "TransformRulePattern", UiText.TransformRulePattern );
        _replacement = SourceField( "TransformRuleReplacement", UiText.TransformRuleReplacement );
        _kind = ChoiceField<TextMatchKind>( "TransformRuleKind", [ new( TextMatchKind.Literal, UiText.TransformRuleLiteral ), new( TextMatchKind.Regex, UiText.TransformRuleRegex ) ],
            TextMatchKind.Literal, UiText.TransformRuleKind );
        _scope = ChoiceField<TransformScopeKind>( "TransformRuleScope",
            [ new( TransformScopeKind.AllContentDocuments, UiText.TransformRuleScopeAll ), new( TransformScopeKind.ListedResources, UiText.TransformRuleScopeListed ) ],
            TransformScopeKind.AllContentDocuments, UiText.TransformRuleScope );
        _documents.ItemsSource = request.Documents;
        Register( "TransformRuleDocuments", _documents, UiText.TransformRuleDocuments );
        Register( "TransformRuleList", _ruleList, UiText.TransformRuleList );
        Register( "TransformRuleProblem", _problem );
        _remove = ActionButton( "TransformRuleRemove", UiText.TransformRuleRemove, RemoveSelected );
        _moveUp = ActionButton( "TransformRuleMoveUp", UiText.TransformRuleMoveUp, () => MoveSelected( - 1 ) );
        _moveDown = ActionButton( "TransformRuleMoveDown", UiText.TransformRuleMoveDown, () => MoveSelected( 1 ) );
        _editor = FormFields( _enabled,
            Pair( UiText.TransformRuleName, _name, UiText.TransformRuleKind, _kind ),
            Labeled( UiText.TransformRulePattern, _pattern ),
            Labeled( UiText.TransformRuleReplacement, _replacement ),
            Row( _matchCase, _wholeWord ),
            Labeled( UiText.TransformRuleScope, _scope ),
            _documents );
        _accept = ActionButton( "TransformAccept", UiText.TransformAccept, () => Decide( ( selection, number ) => selection.Accept( number ) ) );
        _reject = ActionButton( "TransformReject", UiText.TransformReject, () => Decide( ( selection, number ) => selection.Reject( number ) ) );
        _acceptAll = ActionButton( "TransformAcceptAll", UiText.TransformAcceptAll, () => Choose( TextTransformSelection.All ) );
        _rejectAll = ActionButton( "TransformRejectAll", UiText.TransformRejectAll, () => Choose( TextTransformSelection.None ) );
        _apply = PrimaryButton( UiText.TransformApply, () => new TransformRulesChoice( _rules, _selection! ) );
        Register( "TransformApply", _apply, UiText.TransformApply );
        Content = PreviewForm( [ DialogTitle( UiText.PrintCommandTextRules ), WrappedText( UiText.TransformRulesHelp ) ], _apply, Body() );
        ObserveEditor();
        if ( request.AddRule )
        {
            AddRule();
        }
        else
        {
            _selectedId = _rules.Rules.FirstOrDefault()?.Id;
            ShowRules( true );
        }

        ShowReview();
    }

    private CheckBox Toggle( string name, string label ) => Register( name, new CheckBox
    {
        Content = label
    }, label );

    private TextBox SourceField( string name, string label )
    {
        var field = TextField( name, "", label );
        field.MaxLength = TransformRuleSet.MaximumTextLength;
        field.FontFamily = Mono;
        return field;
    }

    /// <summary>The rules on the left, with their editor below them, and the dry run's changes and comparison on the right.</summary>
    private Grid Body()
    {
        var rules = new Grid
        {
            RowDefinitions = new( "Auto,*,2*" ),
            Classes = { "studio-transform-rules-panel" }
        };
        rules.Children.Add( new StackPanel
        {
            Classes = { "studio-field-label" },
            Children =
            {
                Text( UiText.TransformRuleList, "muted" ), Wrap( ActionButton( "TransformRuleAdd", UiText.TransformRuleAdd, AddRule ), _remove, _moveUp, _moveDown )
            }
        } );
        Place( rules, _ruleList, 1 );
        Place( rules, new ScrollViewer
        {
            Classes = { "studio-transform-rule-editor" },
            Content = new StackPanel
            {
                Classes = { "studio-dialog-form" },
                Children = { _editor, _problem }
            }
        }, 2 );
        var body = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            Classes = { "studio-transform-rules-body" }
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
        _enabled.IsCheckedChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            Enabled = _enabled.IsChecked == true
        } );
        _matchCase.IsCheckedChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            MatchCase = _matchCase.IsChecked == true
        } );
        _wholeWord.IsCheckedChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            WholeWord = _wholeWord.IsChecked == true
        } );
        OnText( _name, text => rule => rule with
        {
            Name = text
        } );
        OnText( _pattern, text => rule => rule with
        {
            Pattern = text
        } );
        OnText( _replacement, text => rule => rule with
        {
            Replacement = text
        } );
        _kind.SelectionChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            Kind = Chosen<TextMatchKind>( _kind )
        } );
        _scope.SelectionChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            Scope = EditedScope()
        } );
        _documents.SelectionChanged += ( _, _ ) => EditSelected( rule => rule with
        {
            Scope = EditedScope()
        } );
    }

    /// <summary>Edits the selected rule from a field's text as soon as the text changes, before any later input is read.</summary>
    private void OnText( TextBox field, Func<string, Func<TextTransformRule, TextTransformRule>> edit ) => field.PropertyChanged += ( _, change ) =>
    {
        if ( change.Property == TextBox.TextProperty )
        {
            EditSelected( edit( field.Text ?? "" ) );
        }
    };

    private static T Chosen<T>( ComboBox choice ) => ( ( DialogOption<T> ) choice.SelectedItem! ).Value;

    /// <summary>The scope the scope field and the document list state, listing the chosen documents in book order.</summary>
    private TransformScope EditedScope() => Chosen<TransformScopeKind>( _scope ) == TransformScopeKind.AllContentDocuments
        ? TransformScope.AllContentDocuments
        : TransformScope.Listed( _request.Documents.Where( path => _documents.SelectedItems!.Contains( path ) ) );

    private TextTransformRule? SelectedRule() => _selectedId is null ? null : _rules.Find( _selectedId );

    /// <summary>Replaces the selected rule by its edited copy; an edit the rule set refuses is explained and leaves the rule as it was.</summary>
    private void EditSelected( Func<TextTransformRule, TextTransformRule> edit )
    {
        if ( _showing.Suppressed || SelectedRule() is not { } rule )
            return;
        try
        {
            _rules = _rules.Replace( edit( rule ) );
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
        var rule = TextTransformRule.Create( UiText.Format( UiText.TransformRuleDefaultName, _rules.Rules.Length + 1 ), TextMatchKind.Literal, "", "" );
        var index = SelectedRule() is { } selected ? _rules.Rules.IndexOf( selected ) + 1 : _rules.Rules.Length;
        _rules = _rules.Insert( index, rule );
        _selectedId = rule.Id;
        _fieldError = null;
        ShowRules( true );
        ShowReview();
        _pattern.Focus();
    }

    private void RemoveSelected()
    {
        if ( SelectedRule() is not { } rule )
            return;
        var index = _rules.Rules.IndexOf( rule );
        _rules = _rules.Remove( rule.Id );
        _selectedId = _rules.Rules.IsEmpty ? null : _rules.Rules[ Math.Min( index, _rules.Rules.Length - 1 ) ].Id;
        _fieldError = null;
        ShowRules( true );
        ShowReview();
    }

    private void MoveSelected( int step )
    {
        if ( SelectedRule() is not { } rule )
            return;
        var index = _rules.Rules.IndexOf( rule ) + step;
        if ( index < 0 || index >= _rules.Rules.Length )
            return;
        _rules = _rules.Move( rule.Id, index );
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
        var problems = _rules.Validate().ToDictionary( problem => problem.RuleId, problem => problem.Message, StringComparer.Ordinal );
        var found = CurrentPreview()?.RuleSummaries.ToDictionary( summary => summary.RuleId, StringComparer.Ordinal );
        using ( _showing.Enter() )
        {
            ViewChoice<string>[] rows = [ .. _rules.Rules.Select( ( rule, index ) => new ViewChoice<string>( rule.Id, RuleCaption( rule, index, problems.ContainsKey( rule.Id ),
                found?.GetValueOrDefault( rule.Id ) ) ) ) ];
            _ruleList.ItemsSource = rows;
            _ruleList.SelectedItem = rows.FirstOrDefault( row => row.Value == _selectedId );
            var rule = SelectedRule();
            _editor.IsEnabled = rule is not null;
            if ( fill && rule is not null )
            {
                Fill( rule );
            }
        }

        // The documents a rule may list are offered only while its scope lists documents.
        _documents.IsVisible = SelectedRule()?.Scope.Kind == TransformScopeKind.ListedResources;
        var position = SelectedRule() is { } selected ? _rules.Rules.IndexOf( selected ) : - 1;
        _remove.IsEnabled = position >= 0;
        _moveUp.IsEnabled = position > 0;
        _moveDown.IsEnabled = position >= 0 && position < _rules.Rules.Length - 1;
        _problem.Text = _rules.Rules.IsEmpty ? UiText.TransformRuleNone
            : _fieldError ?? ( _selectedId is not null ? problems.GetValueOrDefault( _selectedId ) : null ) ?? "";
        _problem.IsVisible = _problem.Text.Length > 0;
    }

    private static string RuleCaption( TextTransformRule rule, int index, bool invalid, TextTransformRuleSummary? found )
    {
        var caption = UiText.Format( UiText.TransformRuleRow, index + 1, rule.Name );
        if ( !rule.Enabled )
        {
            caption = UiText.Format( UiText.TransformRuleRowOff, caption );
        }
        else if ( invalid )
        {
            caption = UiText.Format( UiText.TransformRuleRowProblem, caption );
        }
        else if ( found is not null )
        {
            caption = UiText.Format( UiText.TransformRuleRowFound, caption, found.Changes, found.Matches );
        }

        return caption;
    }

    private void Fill( TextTransformRule rule )
    {
        _enabled.IsChecked = rule.Enabled;
        _name.Text = rule.Name;
        _pattern.Text = rule.Pattern;
        _replacement.Text = rule.Replacement;
        _matchCase.IsChecked = rule.MatchCase;
        _wholeWord.IsChecked = rule.WholeWord;
        Select( _kind, rule.Kind );
        Select( _scope, rule.Scope.Kind );
        _documents.SelectedItems!.Clear();
        foreach ( var path in rule.Scope.Paths.Where( _request.Documents.Contains ) )
        {
            _documents.SelectedItems.Add( path );
        }
    }

    private static void Select<T>( ComboBox choice, T value ) =>
        choice.SelectedItem = choice.Items.OfType<DialogOption<T>>().First( option => EqualityComparer<T>.Default.Equals( option.Value, value ) );
}
