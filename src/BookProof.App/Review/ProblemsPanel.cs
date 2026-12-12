using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Review;

internal sealed class ProblemsPanel : ToolPanel
{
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
    private object[] _rows = [];
    private ImmutableArray<ValidationFinding> _findings = [];
    private FindingsSnapshot? _accessibility;
    private bool _accessibilityStale;
    private FindingCounts _findingCounts;
    private ValidationCheck _check = new();
    private bool _hasRevision;
    private bool _stale;
    private readonly SuppressionScope _setting = new();
    private readonly ConditionalWeakTable<WorkspaceState, Dictionary<( WorkspaceKind Kind, string? CustomId ), ProblemFilters>> _workspaceFilters = new();
    private ( WorkspaceState State, WorkspaceKind Kind, string? CustomId )? _filterContext;

    private readonly record struct ProblemFilters( FindingLevel? Severity, CategoryFilter? Category, string? Search );

    private sealed record SeverityFilter( string Caption, FindingLevel? Level )
    {
        public override string ToString() => Caption;
    }

    private sealed record CategoryFilter( string Caption, ValidationRuleFamily? Family, bool AccessibilityOnly = false )
    {
        public override string ToString() => Caption;
    }

    /// <summary>The rule families a reader can list on their own; findings without an internal rule are listed under all categories.</summary>
    internal static ValidationRuleFamily[] FilteredFamilies { get; } = [ .. Enum.GetValues<ValidationRuleFamily>().Where( family => family != ValidationRuleFamily.Other ) ];

    internal ProblemsPanel( NameScope names, Func<string, string?, Control> glyph, Action<InspectionRow> navigate, Action listed,
        Action<AccessibilityAuditFinding>? navigateAccessibility = null ) : base( names )
    {
        _listed = listed;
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
        Describe( _list, UiText.ValidationProblems, UiText.ValidationProblemsHelp );
        _filter = BuildFilter();
        _category = BuildCategoryFilter();
        _search = Named( "StudioProblemsSearch", new TextBox
        {
            Classes = { StudioClasses.ProblemsFilter },
            PlaceholderText = UiText.SearchProblems
        } );
        Describe( _search, UiText.SearchProblems, UiText.SearchProblemsHelp );
        _open = Named( "StudioProblemOpenSource", new Button
        {
            Content = UiText.OpenSource,
            IsEnabled = false
        } );
        AutomationProperties.SetName( _open, UiText.OpenSelectedProblemSource );
        _counts = Named( "StudioProblemCounts", new TextBlock
        {
            Classes = { StudioClasses.Muted, StudioClasses.ProblemsCounts }
        } );
        AttachNavigation( navigate, navigateAccessibility );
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
            new( UiText.AllSeverities, null ),
            new( UiText.ErrorsFilter, FindingLevel.Error ),
            new( UiText.WarningsFilter, FindingLevel.Warning ),
            new( UiText.SuggestionsFilter, FindingLevel.Suggestion )
        ];
        var filter = Named( "StudioProblemFilter", new ComboBox
        {
            ItemsSource = filters,
            SelectedIndex = 0,
            Classes = { StudioClasses.ProblemsFilter }
        } );
        AutomationProperties.SetName( filter, UiText.FilterValidationProblemsBySeverity );
        return Rendering( filter );
    }

    private ComboBox BuildCategoryFilter()
    {
        CategoryFilter[] filters = [
            new( UiText.AllCategories, null ),
            .. FilteredFamilies.Select( family => new CategoryFilter( UiText.Caption( family ), family ) ),
            new( UiText.RibbonAccessibilityAudit, null, AccessibilityOnly: true )
        ];
        var filter = Named( "StudioProblemCategoryFilter", new ComboBox
        {
            ItemsSource = filters,
            SelectedIndex = 0,
            Classes = { StudioClasses.ProblemsFilter }
        } );
        AutomationProperties.SetName( filter, UiText.FilterValidationProblemsByCategory );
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

    private void AttachNavigation( Action<InspectionRow> navigate, Action<AccessibilityAuditFinding>? navigateAccessibility )
    {
        _list.KeyDown += ( _, args ) =>
        {
            if ( args is not { Key: Key.Enter, KeyModifiers: KeyModifiers.None } || _list.SelectedItem is null )
                return;
            args.Handled = true;
            Navigate();
        };
        _list.DoubleTapped += ( _, args ) =>
        {
            if ( _list.SelectedItem is not { } selected ||
                args.Source is not Visual hit ||
                hit.FindAncestorOfType<ListBoxItem>( includeSelf: true ) is not { IsSelected: true } row ||
                !ReferenceEquals( row.DataContext, selected ) )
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
        return;

        void Navigate()
        {
            switch ( _list.SelectedItem )
            {
                case InspectionRow row:
                    navigate( row );
                    break;
                case AccessibilityAuditFinding audit:
                    navigateAccessibility?.Invoke( audit );
                    break;
            }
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
            Header = UiText.Details,
            Content = new SelectableTextBlock
            {
                Text = detail,
                TextWrapping = TextWrapping.Wrap
            }
        } );
    }

    private static FindingsTableRow ValidationRow( InspectionRow row, bool stale ) => new( row.Level,
        UiText.Caption( row.Family ),
        stale ? UiText.FindingStatusStale : UiText.FindingStatusCurrent,
        row.DisplayValue,
        row.Source?.Location ?? UiText.Format( UiText.ValidationBookWideLocation, row.DisplayLocation ),
        UiText.Format( UiText.ValidationRule, row.DisplayName ) );

    private static FindingsTableRow AccessibilityRow( AccessibilityAuditFinding finding, bool stale ) => new( finding.Severity,
        UiText.RibbonAccessibilityAudit,
        stale ? UiText.FindingStatusStale : UiText.FindingStatusCurrent,
        finding.Message,
        finding.Audit.Path,
        UiText.Caption( finding.Audit.Rule ) );

    internal void SelectError( InspectionRow row )
    {
        using ( _setting.Enter() )
        {
            Filter = FindingLevel.Error;
            SetCategory( null );
            _search.Text = "";
        }
        Render();
        _list.SelectedItem = row;
    }

    /// <summary>The severity the list shows, or null for every severity; setting it lists that severity at once.</summary>
    internal FindingLevel? Filter
    {
        get => ( _filter.SelectedItem as SeverityFilter )?.Level;
        set => _filter.SelectedItem = _filter.Items.OfType<SeverityFilter>().Single( filter => filter.Level == value );
    }

    private CategoryFilter? SelectedCategory => _category.SelectedItem as CategoryFilter;

    /// <summary>Selects one validation family, or every category when the ribbon selects All.</summary>
    internal void SetCategory( ValidationRuleFamily? family ) => _category.SelectedItem = _category.Items.OfType<CategoryFilter>()
        .Single( filter => filter.Family == family && !filter.AccessibilityOnly );

    internal bool IsCategorySelected( ValidationRuleFamily? family ) => SelectedCategory is { AccessibilityOnly: false } filter && filter.Family == family;

    /// <summary>Keeps each workspace's filters on the shared result, using all findings on its first visit.</summary>
    internal void SetContext( WorkspaceState state, string? customId )
    {
        var context = ( State: state, Kind: state.ActiveWorkspace, CustomId: customId );
        if ( _filterContext == context )
            return;
        var previous = _filterContext;
        _filterContext = context;
        if ( previous is not { } leaving )
            return;

        _workspaceFilters.GetValue( leaving.State, static _ => [] )[ ( leaving.Kind, leaving.CustomId ) ] = new( Filter, SelectedCategory, _search.Text );
        var filters = _workspaceFilters.GetValue( state, static _ => [] ).GetValueOrDefault( ( context.Kind, context.CustomId ) );
        using ( _setting.Enter() )
        {
            Filter = filters.Severity;
            _category.SelectedItem = filters.Category ?? _category.Items.OfType<CategoryFilter>().First();
            _search.Text = filters.Search;
            _list.SelectedItem = null;
        }

        Render();
    }

    /// <summary>Whether the filtered list has a problem for the selected check.</summary>
    internal bool HasListedProblems => _rows.Any( CanStepTo );

    internal bool StepsThroughAccessibility => SelectedCategory?.AccessibilityOnly == true;

    private bool CanStepTo( object row ) => StepsThroughAccessibility ? row is AccessibilityAuditFinding : row is InspectionRow;

    internal bool HasAccessibilityFindings => _accessibility?.Findings.IsEmpty == false;

    /// <summary>
    /// Selects the listed problem after the selected one, or before it when <paramref name="direction"/> is negative,
    /// wrapping at either end; without a selection it starts at the first or the last. Null when nothing is listed.
    /// </summary>
    internal object? Step( int direction )
    {
        if ( FindingNavigation.Step( _rows.Length, _list.SelectedIndex, direction, index => CanStepTo( _rows[ index ] ) ) is not { } next )
            return null;
        _list.SelectedIndex = next;
        _list.ScrollIntoView( next );
        return _rows[ next ];
    }

    /// <summary>
    /// Marks the listed problems as stale while drafts or changes are not validated, or as current again; the status column
    /// of each row says so, and the rows are listed again only when that state changes.
    /// </summary>
    internal void MarkStale( bool stale )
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
    internal void Show( FindingsSnapshot? results, ValidationCheck check, bool hasRevision )
    {
        _findings = results is { Failure: null } ? [ .. results.Findings.OfType<ValidationFinding>() ] : [];
        _findingCounts = results?.Counts ?? default;
        _check = check;
        _hasRevision = hasRevision;
        Render();
    }

    internal void ShowAccessibility( FindingsSnapshot? results, bool stale )
    {
        if ( ReferenceEquals( results, _accessibility ) && stale == _accessibilityStale )
            return;
        _accessibility = results;
        _accessibilityStale = stale;
        Render();
    }

    private void Render()
    {
        var selected = _list.SelectedItem;
        var level = Filter;
        var category = SelectedCategory;
        var family = category?.Family;
        var search = _search.Text?.Trim() ?? "";
        IEnumerable<Finding> validationFindings = category?.AccessibilityOnly == true ? [] : _findings.Where( finding => family is null || finding.Row.Family == family );
        _rows =
        [
            .. validationFindings
                .Concat( family is null ? _accessibility?.Findings ?? [] : [] )
                .Where( finding => level is null || finding.Severity == level )
                .Where( finding => search.Length == 0 || MatchesSearch( finding, search ) )
                .OrderBy( finding => finding.Severity )
                .Select( finding => finding is ValidationFinding validation ? ( object ) validation.Row : finding )
        ];
        using ( _setting.Enter() )
        {
            _list.SelectedItem = null;
            _list.ItemsSource = _rows;
            _list.SelectedItem = _rows.FirstOrDefault( row => Equals( row, selected ) );
            UpdateOpenButton();
            _counts.Text = ValidationStatusText.ProblemCounts( _check, _findingCounts, _hasRevision );
            AutomationProperties.SetName( _counts, _counts.Text );
            _auditCounts.IsVisible = _accessibility is not null;
            if ( _accessibility is { Counts: var counts } )
            {
                _auditCounts.Text = UiText.Format( UiText.AccessibilityAuditSummary, counts.Errors, counts.Warnings );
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
