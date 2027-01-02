using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.Findings;

public sealed class ProblemsPanel : ToolPanel, IProblemFilterTarget
{
    private readonly Action<InspectionRow> _navigate;
    private readonly Action<AccessibilityAuditFinding>? _navigateAccessibility;
    private readonly ListBox _list;
    private readonly ComboBox _filter;
    private readonly ComboBox _category;
    private readonly TextBox _search;
    private readonly Button _open;
    private readonly TextBlock _counts;
    private readonly TextBlock _auditCounts = new()
    {
        Classes = { StudioClasses.Muted, StudioClasses.ProblemsCounts },
        TextWrapping = TextWrapping.Wrap,
        IsVisible = false
    };
    private readonly Action _listed;
    private ProblemFindings _results = new( null, null );
    private bool _accessibilityStale;
    private FindingCounts _findingCounts;
    private ValidationCheck _check = new();
    private bool _hasRevision;
    private bool _stale;
    private readonly SuppressionScope _setting = new();
    private readonly ProblemFilterHistory _workspaceFilters = new();

    private sealed record SeverityFilter( string Caption, FindingLevel? Level )
    {
        public override string ToString() => Caption;
    }

    private sealed record CategoryFilter( string Caption, ValidationRuleFamily? Family, bool AccessibilityOnly = false )
    {
        public override string ToString() => Caption;
    }

    /// <summary>The rule families a reader can list on their own; findings without an internal rule are listed under all categories.</summary>
    public static ImmutableArray<ValidationRuleFamily> FilteredFamilies => ValidationCategoryCommands.Families;

    public ProblemsPanel( NameScope names, Func<string, string?, Control> glyph, Action<InspectionRow> navigate, Action listed,
        Action<AccessibilityAuditFinding>? navigateAccessibility = null ) : base( names )
    {
        _listed = listed;
        _navigate = navigate;
        _navigateAccessibility = navigateAccessibility;
        RowDefinitions = new( "Auto,Auto,*" );
        Classes.Add( StudioClasses.Problems );
        _list = Named( "StudioProblems",
            new ListBox
            {
                Classes = { StudioClasses.ProblemsList },
                ItemTemplate = new FuncDataTemplate<object>( ( row, _ ) => row switch
                {
                    InspectionRow problem => ProblemRow( problem, _stale, glyph ),
                    AccessibilityAuditFinding audit => FindingsTable.Row( AccessibilityRow( audit, _accessibilityStale ), glyph ),
                    _ => new TextBlock()
                } )
            } );
        Describe( _list, FindingsText.ValidationProblems, FindingsText.ValidationProblemsHelp );
        _filter = BuildFilter();
        _category = BuildCategoryFilter();
        _search = Named( "StudioProblemsSearch", new TextBox
        {
            Classes = { StudioClasses.ProblemsFilter },
            PlaceholderText = FindingsText.SearchProblems
        } );
        Describe( _search, FindingsText.SearchProblems, FindingsText.SearchProblemsHelp );
        _open = Named( "StudioProblemOpenSource", new Button
        {
            Content = FindingsText.OpenSource,
            IsEnabled = false
        } );
        AutomationProperties.SetName( _open, FindingsText.OpenSelectedProblemSource );
        _counts = Named( "StudioProblemCounts", new TextBlock
        {
            Classes = { StudioClasses.Muted, StudioClasses.ProblemsCounts }
        } );
        AttachNavigation();
        Children.Add( new WrapPanel
        {
            Orientation = Orientation.Horizontal,
            Classes = { StudioClasses.ProblemsToolbar },
            Children =
            {
                _filter, _category, _search, _open, _counts, _auditCounts
            }
        } );
        Place( this, FindingsTable.Header(), 1 );
        Place( this, _list, 2 );
        _search.WhenTextChanges( () =>
        {
            if ( !_setting.Suppressed )
            {
                Render();
            }
        } );
    }

    private ComboBox BuildFilter()
    {
        SeverityFilter[] filters = [
            new( FindingsText.AllSeverities, null ),
            new( FindingsText.ErrorsFilter, FindingLevel.Error ),
            new( FindingsText.WarningsFilter, FindingLevel.Warning ),
            new( FindingsText.SuggestionsFilter, FindingLevel.Suggestion )
        ];
        var filter = Named( "StudioProblemFilter", new ComboBox
        {
            ItemsSource = filters,
            SelectedIndex = 0,
            Classes = { StudioClasses.ProblemsFilter }
        } );
        AutomationProperties.SetName( filter, FindingsText.FilterValidationProblemsBySeverity );
        return Rendering( filter );
    }

    private ComboBox BuildCategoryFilter()
    {
        CategoryFilter[] filters = [
            new( FindingsText.AllCategories, null ),
            .. FilteredFamilies.Select( family => new CategoryFilter( FindingCaptions.Caption( family ), family ) ),
            new( FindingsText.RibbonAccessibilityAudit, null, AccessibilityOnly: true )
        ];
        var filter = Named( "StudioProblemCategoryFilter", new ComboBox
        {
            ItemsSource = filters,
            SelectedIndex = 0,
            Classes = { StudioClasses.ProblemsFilter }
        } );
        AutomationProperties.SetName( filter, FindingsText.FilterValidationProblemsByCategory );
        return Rendering( filter );
    }

    /// <summary>Lists the problems again when a filter changes, once its drop-down has closed.</summary>
    private ComboBox Rendering( ComboBox filter )
    {
        filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting.Suppressed )
            {
                filter.AfterDropDownCloses( Render );
            }
        };
        return filter;
    }

    private void AttachNavigation()
    {
        _list.KeyDown += ( _, args ) =>
        {
            if ( !FindingsTable.OpensSelection( _list, args ) )
                return;
            args.Handled = true;
            Navigate();
        };
        _list.DoubleTapped += ( _, args ) =>
        {
            if ( !FindingsTable.OpensSelection( _list, args ) )
                return;
            args.Handled = true;
            Navigate();
        };
        _open.Click += ( _, _ ) => Navigate();
        _list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting.Suppressed )
            {
                UpdateOpenButton();
            }
        };
    }

    /// <summary>Stepping alone only selects. A navigation command also opens the selected row, just like Enter.</summary>
    public bool OpenStep( int direction )
    {
        if ( Step( direction ) is null )
            return false;
        Navigate();
        return true;
    }

    private void Navigate()
    {
        switch ( _list.SelectedItem )
        {
            case InspectionRow row:
                _navigate( row );
                break;
            case AccessibilityAuditFinding audit:
                _navigateAccessibility?.Invoke( audit );
                break;
        }
    }

    private void UpdateOpenButton() => _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null } or AccessibilityAuditFinding;

    /// <summary>A problem as a row of the shared findings table; its status says whether the validation is still current.</summary>
    private static StackPanel ProblemRow( InspectionRow row, bool stale, Func<string, string?, Control> glyph )
    {
        var table = ValidationRow( row, stale );
        var detail = row.DisplayDetail;
        if ( detail.Length == 0 )
            return FindingsTable.Row( table, glyph );
        return FindingsTable.Row( table, glyph, new Expander
        {
            Header = FindingsText.Details,
            Content = new SelectableTextBlock
            {
                Text = detail,
                TextWrapping = TextWrapping.Wrap
            }
        } );
    }

    private static FindingsTableRow ValidationRow( InspectionRow row, bool stale ) => new( row.Level,
        FindingCaptions.Caption( row.Family ),
        stale ? FindingsText.FindingStatusStale : FindingsText.FindingStatusCurrent,
        row.DisplayValue,
        row.Source?.Location ?? ControlsText.Format( FindingsText.ValidationBookWideLocation, row.DisplayLocation ),
        ControlsText.Format( FindingsText.ValidationRule, row.DisplayName ) );

    private static FindingsTableRow AccessibilityRow( AccessibilityAuditFinding finding, bool stale ) => new( finding.Severity,
        FindingsText.RibbonAccessibilityAudit,
        stale ? FindingsText.FindingStatusStale : FindingsText.FindingStatusCurrent,
        finding.Message,
        finding.Audit.Path,
        FindingCaptions.Caption( finding.Audit.Rule ) );

    public void SelectError( InspectionRow row )
    {
        using ( _setting.Enter() )
        {
            Filter = FindingLevel.Error;
            SetCategory( null );
            _search.Text = "";
        }
        Render();
        _list.SelectedIndex = DisplayedRows.IndexOf( row );
    }

    /// <summary>The severity the list shows, or null for every severity; setting it lists that severity at once.</summary>
    public FindingLevel? Filter
    {
        get => ( _filter.SelectedItem as SeverityFilter )?.Level;
        set => _filter.SelectedItem = _filter.Items.OfType<SeverityFilter>().Single( filter => filter.Level == value );
    }

    private CategoryFilter? SelectedCategory => _category.SelectedItem as CategoryFilter;

    private ProblemFilters DisplayedFilters => new( Filter, SelectedCategory?.Family, StepsThroughAccessibility, _search.Text );

    /// <summary>Selects one validation family, or every category when the ribbon selects All.</summary>
    public void SetCategory( ValidationRuleFamily? family ) => SetCategory( family, false );

    private void SetCategory( ValidationRuleFamily? family, bool accessibilityOnly ) => _category.SelectedItem = _category.Items.OfType<CategoryFilter>()
        .Single( filter => filter.Family == family && filter.AccessibilityOnly == accessibilityOnly );

    public bool IsCategorySelected( ValidationRuleFamily? family ) => SelectedCategory is { AccessibilityOnly: false } filter && filter.Family == family;

    /// <summary>Keeps each workspace's filters on the shared result, using all findings on its first visit.</summary>
    public void SetContext( WorkspaceState state, string? customId )
    {
        if ( _workspaceFilters.SwitchTo( state, customId, DisplayedFilters ) is not { } filters )
            return;
        using ( _setting.Enter() )
        {
            Filter = filters.Severity;
            SetCategory( filters.Family, filters.AccessibilityOnly );
            _search.Text = filters.Search;
            _list.SelectedItem = null;
        }

        Render();
    }

    /// <summary>Whether the filtered list has a problem for the selected check.</summary>
    public bool HasListedProblems => DisplayedRows.HasNavigableRows;

    public ProblemList DisplayedRows { get; private set; } = new( new( null, null ), null, null, false, null );

    private bool StepsThroughAccessibility => SelectedCategory?.AccessibilityOnly == true;

    public bool HasAccessibilityFindings => _results.Accessibility?.Findings.IsEmpty == false;

    /// <summary>
    /// Selects the listed problem after the selected one, or before it when <paramref name="direction"/> is negative,
    /// wrapping at either end; without a selection it starts at the first or the last. Null when nothing is listed.
    /// </summary>
    public object? Step( int direction )
    {
        if ( DisplayedRows.Step( _list.SelectedIndex, direction ) is not { } next )
            return null;
        _list.SelectedIndex = next;
        _list.ScrollIntoView( next );
        return _list.Items[ next ];
    }

    /// <summary>
    /// Marks the listed problems as stale while drafts or changes are not validated, or as current again; the status column
    /// of each row says so, and the rows are listed again only when that state changes.
    /// </summary>
    public void MarkStale( bool stale )
    {
        if ( _stale == stale )
            return;
        _stale = stale;
        Render();
    }

    /// <summary>
    /// Lists the findings of the registry's validation result, or none without one, with the committed check that says
    /// whether validation failed or is still pending.
    /// </summary>
    public void Show( FindingsSnapshot? results, ValidationCheck check, bool hasRevision )
    {
        _results = new( results, _results.Accessibility );
        _findingCounts = _results.Validation?.Counts ?? default;
        _check = check;
        _hasRevision = hasRevision;
        Render();
    }

    public void ShowAccessibility( FindingsSnapshot? results, bool stale )
    {
        if ( ReferenceEquals( results, _results.Accessibility ) && stale == _accessibilityStale )
            return;
        _results = new( _results.Validation, results );
        _accessibilityStale = stale;
        Render();
    }

    private void Render()
    {
        var previous = DisplayedRows;
        var selected = _list.SelectedIndex;
        DisplayedRows = DisplayedFilters.Apply( _results, MatchesSearch );
        using ( _setting.Enter() )
        {
            using ListFocus keyboard = new( _list );
            _list.SelectedItem = null;
            _list.ItemsSource = DisplayedRows.Items.Select( finding => finding is ValidationFinding validation ? ( object ) validation.Row : finding ).ToArray();
            _list.SelectedIndex = DisplayedRows.SelectionFrom( previous, selected );
            UpdateOpenButton();
            _counts.Text = ValidationStatusText.ProblemCounts( _check, _findingCounts, _hasRevision );
            AutomationProperties.SetName( _counts, _counts.Text );
            _auditCounts.IsVisible = _results.Accessibility is not null;
            if ( _results.Accessibility is { } audit )
            {
                _auditCounts.Text = ValidationStatusText.AuditSummary( audit );
                AutomationProperties.SetName( _auditCounts, _auditCounts.Text );
            }
        }

        _listed();
    }

    private bool MatchesSearch( Finding finding, string search ) => finding switch
    {
        ValidationFinding validation => FindingsTable.Matches( ValidationRow( validation.Row, _stale ), search ) ||
            validation.Row.DisplayDetail.Contains( search, StringComparison.CurrentCultureIgnoreCase ),
        AccessibilityAuditFinding audit => FindingsTable.Matches( AccessibilityRow( audit, _accessibilityStale ), search ),
        _ => false
    };
}
