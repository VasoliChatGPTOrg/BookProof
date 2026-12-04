using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace Vipl.BookProof.App.Review;

internal sealed class ProblemsPanel : ToolPanel
{
    private const string ErrorIcon = "error", WarningIcon = "warning", InformationIcon = "info";
    private const string DangerTone = "danger", WarningTone = "warning";
    private readonly ListBox _list;
    private readonly ComboBox _filter;
    private readonly ComboBox _category;
    private readonly Button _open;
    private readonly TextBlock _counts;
    private readonly Action _listed;
    private InspectionRow[] _rows = [];
    private ValidationCheck _check = new();
    private bool _hasRevision;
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
        RowDefinitions = new( "Auto,*" );
        Classes.Add( "studio-problems" );
        _list = Named( "StudioProblems",
            new ListBox
            {
                Classes = { "studio-problems-list" },
                ItemTemplate = new FuncDataTemplate<InspectionRow?>( ( row, _ ) => row is null ? new TextBlock() : ProblemRow( row, glyph ) )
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
            Classes = { "studio-muted", "studio-problems-counts" }
        } );
        AttachNavigation( navigate );
        Children.Add( new WrapPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Classes = { "studio-problems-toolbar" },
            Children = { _filter, _category, _open, _counts }
        } );
        Place( this, _list, 1 );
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
            Classes = { "studio-problems-filter" }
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
            Classes = { "studio-problems-filter" }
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
        void Navigate()
        {
            if ( _list.SelectedItem is InspectionRow row )
            {
                navigate( row );
            }
        }
        _list.KeyDown += ( _, args ) =>
        {
            if ( args.Key == Key.Enter )
            {
                args.Handled = true;
                Navigate();
            }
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
    }

    private static StackPanel ProblemRow( InspectionRow row, Func<string, string?, Control> glyph )
    {
        var ( label, icon, tone ) = row.Level switch
        {
            FindingLevel.Error => ( UiText.ErrorLabel, ErrorIcon, DangerTone ),
            FindingLevel.Warning => ( UiText.WarningLabel, WarningIcon, WarningTone ),
            _ => ( UiText.SuggestionLabel, InformationIcon, ( string? ) null )
        };
        var panel = new StackPanel
        {
            Classes = { "studio-problems-row" },
            Children =
            {
                Row( glyph( icon, tone ), Text( label, "strong" ) ),
                Wrapped( row.DisplayValue ),
                Wrapped( UiText.Format( UiText.ValidationCategoryAndRule, row.Family, row.DisplayName ) ),
                Wrapped( row.Source?.Location ?? UiText.Format( UiText.ValidationBookWideLocation, row.DisplayLocation ), true )
            }
        };
        var detail = row.DisplayDetail;
        if ( detail.Length > 0 )
        {
            panel.Children.Add( new Expander
            {
                Header = UiText.Details,
                Content = new SelectableTextBlock
                {
                    Text = detail,
                    TextWrapping = TextWrapping.Wrap
                }
            } );
        }
        Describe( panel, UiText.Format( UiText.ValidationProblemDescription, label, row.DisplayValue, row.Family, row.DisplayName, row.Source?.Location ?? row.DisplayLocation ) );
        return panel;
    }

    private static TextBlock Wrapped( string text, bool muted = false )
    {
        var block = WrappedText( text );
        if ( muted )
        {
            block.Classes.Add( "studio-muted" );
        }
        return block;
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
        if ( _rows.Length == 0 )
            return null;
        var index = _list.SelectedIndex;
        var next = index < 0 ? ( direction < 0 ? _rows.Length - 1 : 0 ) : ( index + direction + _rows.Length ) % _rows.Length;
        _list.SelectedIndex = next;
        _list.ScrollIntoView( next );
        return _rows[ next ];
    }

    internal void Show( ValidationCheck check, bool hasRevision )
    {
        _check = check;
        _hasRevision = hasRevision;
        Render();
    }

    private void Render()
    {
        var selected = _list.SelectedItem as InspectionRow;
        var level = Filter;
        var family = Category;
        _rows = _check.Issues
            .Where( row => ( level is null || row.Level == level ) && ( family is null || row.Family == family ) )
            .OrderBy( row => row.Level )
            .ToArray();
        using ( _setting.Enter() )
        {
            _list.SelectedItem = null;
            _list.ItemsSource = _rows;
            _list.SelectedItem = _rows.FirstOrDefault( row => row == selected );
            _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            _counts.Text = ValidationStatusText.ProblemCounts( _check, _hasRevision );
            AutomationProperties.SetName( _counts, _counts.Text );
        }

        _listed();
    }
}
