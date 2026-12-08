using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace Vipl.BookProof.App.Review;

internal sealed class ProblemsPanel : ToolPanel
{
    private readonly ListBox _list;
    private readonly ComboBox _filter;
    private readonly ComboBox _category;
    private readonly Button _open;
    private readonly TextBlock _counts;
    private readonly Action _listed;
    private InspectionRow[] _rows = [];
    private ImmutableArray<ValidationFinding> _findings = [];
    private FindingCounts _findingCounts;
    private ValidationCheck _check = new();
    private bool _hasRevision;
    private bool _stale;
    private readonly SuppressionScope _setting = new();

    private sealed record SeverityFilter( string Caption, FindingLevel? Level )
    {
        public override string ToString() => Caption;
    }

    private sealed record CategoryFilter( string Caption, ValidationRuleFamily? Family )
    {
        public override string ToString() => Caption;
    }

    /// <summary>The rule families a reader can list on their own; findings without an internal rule are listed under all categories.</summary>
    internal static ValidationRuleFamily[] FilteredFamilies { get; } = [ .. Enum.GetValues<ValidationRuleFamily>().Where( family => family != ValidationRuleFamily.Other ) ];

    internal ProblemsPanel( NameScope names, Func<string, string?, Control> glyph, Action<InspectionRow> navigate, Action listed ) : base( names )
    {
        _listed = listed;
        RowDefinitions = new( "Auto,Auto,*" );
        Classes.Add( StudioClasses.Problems );
        _list = Named( "StudioProblems",
            new ListBox
            {
                Classes = { StudioClasses.ProblemsList },
                ItemTemplate = new FuncDataTemplate<InspectionRow?>( ( row, _ ) => row is null ? new TextBlock() : ProblemRow( row, _stale, glyph ) )
            } );
        Describe( _list, UiText.ValidationProblems, UiText.ValidationProblemsHelp );
        _filter = BuildFilter();
        _category = BuildCategoryFilter();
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
        AttachNavigation( navigate );
        Children.Add( new WrapPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Classes = { StudioClasses.ProblemsToolbar },
            Children = { _filter, _category, _open, _counts }
        } );
        Place( this, FindingsTable.Header(), 1 );
        Place( this, _list, 2 );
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
            .. FilteredFamilies.Select( family => new CategoryFilter( UiText.Caption( family ), family ) )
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

    private void AttachNavigation( Action<InspectionRow> navigate )
    {
        _list.KeyDown += ( _, args ) =>
        {
            if ( args.Key != Key.Enter )
                return;
            args.Handled = true;
            Navigate();
        };
        _list.DoubleTapped += ( _, args ) =>
        {
            args.Handled = true;
            Navigate();
        };
        _open.Click += ( _, _ ) => Navigate();
        _list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting.Suppressed )
            {
                _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            }
        };
        return;

        void Navigate()
        {
            if ( _list.SelectedItem is InspectionRow row )
            {
                navigate( row );
            }
        }
    }

    /// <summary>A problem as a row of the shared findings table; its status says whether the validation is still current.</summary>
    private static StackPanel ProblemRow( InspectionRow row, bool stale, Func<string, string?, Control> glyph )
    {
        var table = new FindingsTableRow( row.Level,
            UiText.Caption( row.Family ),
            stale ? UiText.FindingStatusStale : UiText.FindingStatusCurrent,
            row.DisplayValue,
            row.Source?.Location ?? UiText.Format( UiText.ValidationBookWideLocation, row.DisplayLocation ),
            UiText.Format( UiText.ValidationRule, row.DisplayName ) );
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

    internal void SelectError( InspectionRow row )
    {
        Filter = FindingLevel.Error;
        Category = null;
        _list.SelectedItem = row;
    }

    /// <summary>The severity the list shows, or null for every severity; setting it lists that severity at once.</summary>
    internal FindingLevel? Filter
    {
        get => ( _filter.SelectedItem as SeverityFilter )?.Level;
        set => _filter.SelectedItem = _filter.Items.OfType<SeverityFilter>().Single( filter => filter.Level == value );
    }

    /// <summary>The rule family the list shows, or null for every family; it combines with the severity filter.</summary>
    internal ValidationRuleFamily? Category
    {
        get => ( _category.SelectedItem as CategoryFilter )?.Family;
        set => _category.SelectedItem = _category.Items.OfType<CategoryFilter>().Single( filter => filter.Family == value );
    }

    /// <summary>Whether the severity and category filters list any problem.</summary>
    internal bool HasListedProblems => _rows.Length > 0;

    /// <summary>
    /// Selects the listed problem after the selected one, or before it when <paramref name="direction"/> is negative,
    /// wrapping at either end; without a selection it starts at the first or the last. Null when nothing is listed.
    /// </summary>
    internal InspectionRow? Step( int direction )
    {
        if ( FindingNavigation.Step( _rows.Length, _list.SelectedIndex, direction, _ => true ) is not { } next )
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
        _findings = results is null ? [] : [ .. results.Findings.OfType<ValidationFinding>() ];
        _findingCounts = results?.Counts ?? default;
        _check = check;
        _hasRevision = hasRevision;
        Render();
    }

    private void Render()
    {
        var selected = _list.SelectedItem as InspectionRow;
        var level = Filter;
        var family = Category;
        _rows =
        [
            .. _findings
                .Where( finding => ( level is null || finding.Severity == level ) && ( family is null || finding.Row.Family == family ) )
                .OrderBy( finding => finding.Severity )
                .Select( finding => finding.Row )
        ];
        using ( _setting.Enter() )
        {
            _list.SelectedItem = null;
            _list.ItemsSource = _rows;
            _list.SelectedItem = _rows.FirstOrDefault( row => row == selected );
            _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            _counts.Text = ValidationStatusText.ProblemCounts( _check, _findingCounts, _hasRevision );
            AutomationProperties.SetName( _counts, _counts.Text );
        }

        _listed();
    }
}
