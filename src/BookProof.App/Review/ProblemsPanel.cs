using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Input;

namespace BookProof.App.Review;

internal sealed class ProblemsPanel : ToolPanel
{
    private readonly ListBox _list;
    private readonly ComboBox _filter;
    private readonly Button _open;
    private readonly TextBlock _counts;
    private ValidationCheck _check = new();
    private bool _hasRevision, _setting;

    private static string Severity( InspectionRow row ) => row.Severity switch
    {
        "Error" => "Error",
        "Warning" => "Warning",
        _ => "Suggestion"
    };

    internal ProblemsPanel( NameScope names, Func<string, string?, Control> glyph, Action<InspectionRow> navigate ) : base( names )
    {
        RowDefinitions = new( "Auto,*" );
        MinHeight = 130;
        MaxHeight = 320;
        _list = Named( "StudioProblems",
            new ListBox
            {
                MinHeight = 80,
                MaxHeight = 260,
                ItemTemplate = new FuncDataTemplate<InspectionRow>( ( row, _ ) =>
                        {
                            if ( row is null )
                                return new TextBlock();
                            var severity = Severity( row );
                            var panel = new StackPanel
                            {
                                Spacing = 4,
                                Margin = new Thickness( 8 ),
                                Children =
                                {
                                    Row( glyph( severity == "Error" ? "error" : severity == "Warning" ? "warning" : "info", severity == "Error" ? "danger" : severity == "Warning" ? "warning" : null ), Text( severity, "strong" ) ),
                new TextBlock
                        {
                            Text = row.Value,
                    TextWrapping = TextWrapping.Wrap
                        },
                new TextBlock
                        {
                            Text = "Rule: " + row.Name,
                    TextWrapping = TextWrapping.Wrap
                        },
                new TextBlock
                        {
                            Text = row.Source?.Location ?? row.Location + " · book-wide finding",
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-muted" }
                        }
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

                            var description = $"{severity} · {row.Value} · Rule: {row.Name} · {row.Source?.Location ?? row.Location}";
                            Describe( panel, description );
                            return panel;
                        } )
            } );
        AutomationProperties.SetName( _list, UiText.ValidationProblems );
        AutomationProperties.SetHelpText( _list, "Errors, warnings and suggestions from committed content. Press Enter or double-click to open the checked source. Pending drafts are retained." );
        void Navigate()
        {
            if ( _list.SelectedItem is InspectionRow row )
            {
                navigate( row );
            }
        }
        _list.KeyDown += ( _, e ) =>
        {
            if ( e.Key == Key.Enter )
            {
                e.Handled = true;
                Navigate();
            }
        };
        _list.DoubleTapped += ( _, e ) =>
        {
            e.Handled = true;
            Navigate();
        };
        _filter = Named( "StudioProblemFilter", new ComboBox
        {
            ItemsSource = new[] { "All severities", "Errors", "Warnings", "Suggestions" },
            SelectedIndex = 0,
            Width = 145
        } );
        AutomationProperties.SetName( _filter, UiText.FilterValidationProblemsBySeverity );
        _filter.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting )
            {
                Render();
            }
        };
        _open = Named( "StudioProblemOpenSource", new Button
        {
            Content = UiText.OpenSource,
            IsEnabled = false
        } );
        _open.Click += ( _, _ ) => Navigate();
        AutomationProperties.SetName( _open, UiText.OpenSelectedProblemSource );
        _list.SelectionChanged += ( _, _ ) =>
        {
            if ( !_setting )
            {
                _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            }
        };
        _counts = Named( "StudioProblemCounts", new TextBlock
        {
            Margin = new Thickness( 8, 7, 0, 0 ),
            Classes = { "studio-muted" }
        } );
        Children.Add( new WrapPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Margin = new Thickness( 8, 0, 8, 4 ),
            Children = { _filter, _open, _counts }
        } );
        Place( this, _list, 1 );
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
        var severity = _filter.SelectedIndex switch
        {
            1 => "Error",
            2 => "Warning",
            3 => "Suggestion",
            _ => null
        };
        _setting = true;
        try
        {
            var groups = _check.Issues.ToLookup( Severity );
            var rows = _check.Issues.Where( row => severity is null || Severity( row ) == severity ).OrderBy( row => Severity( row ) switch
            {
                "Error" => 0,
                "Warning" => 1,
                _ => 2
            } ).ToArray();
            _list.SelectedItem = null;
            _list.ItemsSource = rows;
            _list.SelectedItem = rows.FirstOrDefault( row => row == selected );
            _open.IsEnabled = _list.SelectedItem is InspectionRow { Source: not null };
            _counts.Text = _check.Failure is not null ? "Validation failed · results unavailable" : !_hasRevision ? "No revision validated" : _check.Version < 0 ? "Validation pending" :
                $"{groups[ "Error" ].Count()} errors · {groups[ "Warning" ].Count()} warnings · {groups[ "Suggestion" ].Count()} suggestions";
            AutomationProperties.SetName( _counts, _counts.Text );
        }
        finally
        {
            _setting = false;
        }
    }
}
