using Avalonia.Automation;
using Avalonia.Layout;

namespace Vipl.BookProof.DocumentSurfaces;

public sealed class SourceViewDialog : DialogView
{
    private static readonly ViewChoice<bool>[] SplitLayouts = [ new( false, DocumentSurfacesText.CodeBesideDesign ), new( true, DocumentSurfacesText.CodeAboveDesign ) ];

    public SourceViewDialog( SourceViewChoice current )
    {
        CanResize = true;
        Classes.Add( StudioClasses.SourceViewDialog );
        Title = DocumentSurfacesText.CodeAndSplitPreferences2;
        var font = Field( "SourceFontSize", new NumericUpDown
        {
            Minimum = DocumentViewState.MinimumFontSize,
            Maximum = DocumentViewState.MaximumFontSize,
            Value = ( decimal ) current.FontSize
        } );
        var zoom = Field( "SourceZoom",
            new NumericUpDown
            {
                Minimum = ( decimal ) DocumentViewState.MinimumZoom * DocumentViewState.PercentScale,
                Maximum = ( decimal ) DocumentViewState.MaximumZoom * DocumentViewState.PercentScale,
                Value = ( decimal ) ( current.Zoom * DocumentViewState.PercentScale )
            } );
        var layout = Field( "SourceLayout", new ComboBox
        {
            ItemsSource = SplitLayouts,
            SelectedItem = SplitLayouts.Single( choice => choice.Value == current.Stacked ),
            HorizontalAlignment = HorizontalAlignment.Stretch
        } );
        var overview = Field( "SourceOverview", new CheckBox
        {
            Content = DocumentSurfacesText.ShowSourceOverviewLineMap,
            IsChecked = current.Overview
        } );
        AutomationProperties.SetName( overview, DocumentSurfacesText.ShowSourceOverview );
        ToolTip.SetTip( overview, DocumentSurfacesText.OptionalLineMapForThisResourceClickOrUse );
        var wrap = Field( "SourceWordWrap", new CheckBox
        {
            Content = DocumentSurfacesText.WrapSourceLines,
            IsChecked = current.WordWrap
        } );
        var indent = Field( "SourceIndentationSize",
            new ComboBox
            {
                ItemsSource = Enumerable.Range( DocumentViewState.MinimumIndentation, DocumentViewState.MaximumIndentation - DocumentViewState.MinimumIndentation + 1 ).ToArray(),
                SelectedItem = DocumentViewState.NormalizeIndentation( current.IndentationSize ),
                HorizontalAlignment = HorizontalAlignment.Stretch
            } );
        AutomationProperties.SetName( indent, ControlsText.IndentationSizeInColumns );
        var spaces = Field( "SourceTabsToSpaces", new CheckBox
        {
            Content = DocumentSurfacesText.UseSpacesWhenIndenting,
            IsChecked = current.TabsToSpaces
        } );
        var folding = Field( "SourceFolding", new CheckBox
        {
            Content = DocumentSurfacesText.EnableXMLCSSFolding,
            IsChecked = current.Folding
        } );
        var guides = Field( "SourceIndentationGuides", new CheckBox
        {
            Content = DocumentSurfacesText.ShowIndentationGuides,
            IsChecked = current.Guides
        } );
        var matching = Field( "SourceMatchBrackets", new CheckBox
        {
            Content = DocumentSurfacesText.HighlightMatchingXMLTagsCSSBrackets,
            IsChecked = current.MatchBrackets
        } );
        var apply = Field( "SourceViewApply", new Button
        {
            Content = DocumentSurfacesText.ApplyView,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        } );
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
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm },
            Children =
            {
                new TextBlock
                {
                    Text = DocumentSurfacesText.CodeFontSizeActiveResource
                },
                font,
                new TextBlock
                {
                    Text = DocumentSurfacesText.CodeScaleMultipliesDocumentZoom
                },
                zoom,
                new TextBlock
                {
                    Text = DocumentSurfacesText.SplitLayoutActiveBookSource
                },
                layout,
                wrap,
                new TextBlock
                {
                    Text = DocumentSurfacesText.IndentationColumnsTabShiftTabEditTheDraft
                },
                indent,
                spaces,
                folding,
                guides,
                matching,
                overview
            }
        };
        Content = Forms.ScrollingForm( [ DialogTitle( Title ) ], apply, fields );
        return;

        T Field<T>( string name, T field ) where T : Control
        {
            Forms.Register( name, field );
            AutomationProperties.SetName( field,
                field is ContentControl { Content: string label } ? label : name switch
                {
                    "SourceFontSize" => DocumentSurfacesText.CodeFontSize,
                    "SourceZoom" => DocumentSurfacesText.CodeScalePercent,
                    "SourceLayout" => DocumentSurfacesText.SplitLayout,
                    "SourceIndentationSize" => ControlsText.IndentationSizeInColumns,
                    _ => name
                } );
            return field;
        }
    }
}
