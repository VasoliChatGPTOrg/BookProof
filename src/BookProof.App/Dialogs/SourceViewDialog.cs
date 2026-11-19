using Avalonia.Automation;
using Avalonia.Layout;

namespace BookProof.App.Dialogs;

internal sealed record SourceViewChoice( double FontSize,
    double Zoom,
    bool Stacked,
    bool Overview = false,
    bool WordWrap = false,
    int IndentationSize = DocumentViewState.DefaultIndentation,
    bool TabsToSpaces = true,
    bool Folding = false,
    bool Guides = false,
    bool MatchBrackets = true );

internal sealed class SourceViewDialog : StudioDialog
{
    private static readonly ViewChoice<bool>[] SplitLayouts = [ new( false, UiText.CodeBesideDesign ), new( true, UiText.CodeAboveDesign ) ];

    internal SourceViewDialog( SourceViewChoice current )
    {
        Classes.Add( "studio-source-view-dialog" );
        Title = UiText.CodeAndSplitPreferences2;
        T Field<T>( string name, T field ) where T : Control
        {
            Register( name, field );
            AutomationProperties.SetName( field,
                field is ContentControl { Content: string label } ? label : name switch
                {
                    "SourceFontSize" => UiText.CodeFontSize,
                    "SourceZoom" => UiText.CodeScalePercent,
                    "SourceLayout" => UiText.SplitLayout,
                    "SourceIndentationSize" => UiText.IndentationSizeInColumns,
                    _ => name
                } );
            return field;
        }
        var font = Field( UiText.SourceFontSize, new NumericUpDown
        {
            Minimum = DocumentViewState.MinimumFontSize,
            Maximum = DocumentViewState.MaximumFontSize,
            Value = ( decimal ) current.FontSize
        } );
        var zoom = Field( UiText.SourceZoom,
            new NumericUpDown
            {
                Minimum = ( decimal ) DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
                Maximum = ( decimal ) DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
                Value = ( decimal ) ( current.Zoom * DocumentViewState.PercentScale )
            } );
        var layout = Field( UiText.SourceLayout, new ComboBox
        {
            ItemsSource = SplitLayouts,
            SelectedItem = SplitLayouts.Single( choice => choice.Value == current.Stacked ),
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        var overview = Field( UiText.SourceOverview, new CheckBox
        {
            Content = UiText.ShowSourceOverviewLineMap,
            IsChecked = current.Overview
        } );
        AutomationProperties.SetName( overview, UiText.ShowSourceOverview );
        ToolTip.SetTip( overview, UiText.OptionalLineMapForThisResourceClickOrUse );
        var wrap = Field( UiText.SourceWordWrap, new CheckBox
        {
            Content = UiText.WrapSourceLines,
            IsChecked = current.WordWrap
        } );
        var indent = Field( UiText.SourceIndentationSize,
            new ComboBox
            {
                ItemsSource = Enumerable.Range( DocumentViewState.MinimumIndentation, DocumentViewState.MaximumIndentation - DocumentViewState.MinimumIndentation + 1 ).ToArray(),
                SelectedItem = DocumentViewState.NormalizeIndentation( current.IndentationSize ),
                HorizontalAlignment = HorizontalAlignment.Stretch
            } );
        AutomationProperties.SetName( indent, UiText.IndentationSizeInColumns );
        var spaces = Field( UiText.SourceTabsToSpaces, new CheckBox
        {
            Content = UiText.UseSpacesWhenIndenting,
            IsChecked = current.TabsToSpaces
        } );
        var folding = Field( UiText.SourceFolding, new CheckBox
        {
            Content = UiText.EnableXMLCSSFolding,
            IsChecked = current.Folding
        } );
        var guides = Field( UiText.SourceIndentationGuides, new CheckBox
        {
            Content = UiText.ShowIndentationGuides,
            IsChecked = current.Guides
        } );
        var matching = Field( UiText.SourceMatchBrackets, new CheckBox
        {
            Content = UiText.HighlightMatchingXMLTagsCSSBrackets,
            IsChecked = current.MatchBrackets
        } );
        var apply = Field( UiText.SourceViewApply, new Button
        {
            Content = UiText.ApplyView,
            IsDefault = true,
            Classes = { "studio-primary" }
        } );
        var cancel = CancelButton();
        apply.Click += ( _, _ ) =>
        {
            if ( font.Value is not null && zoom.Value is not null )
            {
                Close( new SourceViewChoice( ( double ) font.Value.Value,
                    ( double ) zoom.Value.Value / DocumentViewState.PercentScale,
                    ( layout.SelectedItem as ViewChoice<bool> )?.Value ?? current.Stacked,
                    overview.IsChecked == true,
                    wrap.IsChecked == true,
                    indent.SelectedItem is int size ? size : DocumentViewState.DefaultIndentation,
                    spaces.IsChecked == true,
                    folding.IsChecked == true,
                    guides.IsChecked == true,
                    matching.IsChecked == true ) );
            }
        };
        var fields = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness( 24, 20 ),
                Spacing = 8,
                Children =
                {
                    new TextBlock
                    {
                        Text = UiText.CodeFontSizeActiveResource
                    },
                    font,
                    new TextBlock
                    {
                        Text = UiText.CodeScaleMultipliesDocumentZoom
                    },
                    zoom,
                    new TextBlock
                    {
                        Text = UiText.SplitLayoutActiveBookSource
                    },
                    layout,
                    wrap,
                    new TextBlock
                    {
                        Text = UiText.IndentationColumnsTabShiftTabEditTheDraft
                    },
                    indent,
                    spaces,
                    folding,
                    guides,
                    matching,
                    overview
                }
            }
        };
        var actions = StudioControls.Row( cancel, apply );
        actions.Margin = new Thickness( 24, 8, 24, 20 );
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetRow( actions, 1 );
        Content = new Grid
        {
            RowDefinitions = new( "*,Auto" ),
            Children = { fields, actions }
        };
    }
}
