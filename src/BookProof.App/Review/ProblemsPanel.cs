using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace BookProof.App.Review;

internal sealed class ProblemsPanel : ToolPanel
{
    private const int MinimumPanelHeight = 130;
    private const int MaximumPanelHeight = 320;
    private const int MinimumListHeight = 80;
    private const int MaximumListHeight = 260;
    private const int FindingSpacing = 4;
    private const int RowInset = 8;
    private const int FilterWidth = 145;
    private const int CounterTopInset = 7;
    private const string ErrorIcon = "error", WarningIcon = "warning", InformationIcon = "info";
    private const string DangerTone = "danger", WarningTone = "warning";
    private readonly ListBox _list;
    private readonly ComboBox _filter;
    private readonly Button _open;
    private readonly TextBlock _counts;
    private ValidationCheck _check = new();
    private bool _hasRevision, _setting;

    private sealed record SeverityFilter( string Caption, FindingLevel? Level )
    {
        public override string ToString() => Caption;
    }

    internal ProblemsPanel( NameScope names, Func<string, string?, Control> glyph, Action<InspectionRow> navigate ) : base( names )
    {
        RowDefinitions = new( "Auto,*" );
        MinHeight = MinimumPanelHeight;
        MaxHeight = MaximumPanelHeight;
        _list = Named( "StudioProblems",
            new ListBox
            {
                MinHeight = MinimumListHeight,
                MaxHeight = MaximumListHeight,
                ItemTemplate = new FuncDataTemplate<InspectionRow>( ( row, _ ) => row is null ? new TextBlock() : ProblemRow( row, glyph ) )
            } );
        Describe( _list, UiText.ValidationProblems, UiText.ValidationProblemsHelp );
        _filter = BuildFilter();
        _open = Named( "StudioProblemOpenSource", new Button
        {
            Content = UiText.OpenSource,
            IsEnabled = false
        } );
        AutomationProperties.SetName( _open, UiText.OpenSelectedProblemSource );
        _counts = Named( "StudioProblemCounts", new TextBlock
        {
            Margin = new Thickness( RowInset, CounterTopInset, 0, 0 ),
            Classes = { "studio-muted" }
        } );
        AttachNavigation( navigate );
        Children.Add( new WrapPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Margin = new Thickness( RowInset, 0, RowInset, FindingSpacing ),
            Children = { _filter, _open, _counts }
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
            Width = FilterWidth
        } );
        AutomationProperties.SetName( filter, UiText.FilterValidationProblemsBySeverity );
        filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting )
            {
                Render();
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
            if ( !_setting )
            {
                _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            }
        };
    }

    private static Control ProblemRow( InspectionRow row, Func<string, string?, Control> glyph )
    {
        var ( label, icon, tone ) = row.Level switch
        {
            FindingLevel.Error => ( UiText.ErrorLabel, ErrorIcon, DangerTone ),
            FindingLevel.Warning => ( UiText.WarningLabel, WarningIcon, WarningTone ),
            _ => ( UiText.SuggestionLabel, InformationIcon, ( string? ) null )
        };
        var panel = new StackPanel
        {
            Spacing = FindingSpacing,
            Margin = new Thickness( RowInset ),
            Children =
            {
                Row( glyph( icon, tone ), Text( label, "strong" ) ),
                Wrapped( row.DisplayValue ),
                Wrapped( UiText.Format( UiText.ValidationRule, row.DisplayName ) ),
                Wrapped( row.Source?.Location ?? UiText.Format( UiText.ValidationBookWideLocation, row.Location ), true )
            }
        };
        if ( row.Detail.Length > 0 )
        {
            panel.Children.Add( new Expander
            {
                Header = UiText.Details,
                Content = new SelectableTextBlock
                {
                    Text = row.Detail,
                    TextWrapping = TextWrapping.Wrap
                }
            } );
        }
        Describe( panel, UiText.Format( UiText.ValidationProblemDescription, label, row.DisplayValue, row.DisplayName, row.Source?.Location ?? row.Location ) );
        return panel;
    }

    private static TextBlock Wrapped( string text, bool muted = false )
    {
        var block = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap
        };
        if ( muted )
        {
            block.Classes.Add( "studio-muted" );
        }
        return block;
    }

    internal void SelectError( InspectionRow row )
    {
        _filter.SelectedItem = _filter.Items.OfType<SeverityFilter>().Single( filter => filter.Level == FindingLevel.Error );
        _list.SelectedItem = row;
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
        var level = ( _filter.SelectedItem as SeverityFilter )?.Level;
        var rows = _check.Issues.Where( row => level is null || row.Level == level ).OrderBy( row => row.Level ).ToArray();
        _setting = true;
        try
        {
            _list.SelectedItem = null;
            _list.ItemsSource = rows;
            _list.SelectedItem = rows.FirstOrDefault( row => row == selected );
            _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            _counts.Text = ValidationStatusText.ProblemCounts( _check, _hasRevision );
            AutomationProperties.SetName( _counts, _counts.Text );
        }
        finally
        {
            _setting = false;
        }
    }
}
