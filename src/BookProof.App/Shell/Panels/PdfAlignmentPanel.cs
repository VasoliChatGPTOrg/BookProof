using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.App.Shell.Panels;

internal sealed record PdfAnchorChoice( PageCalibration Anchor, string Label )
{
    public override string ToString() => Label;
}

/// <summary>Constructs the calibration controls together so sync handlers always see a complete panel.</summary>
internal sealed class PdfAlignmentPanel
{
    internal NumericUpDown Page { get; }
    internal NumericUpDown Offset { get; }
    internal CheckBox Follow { get; }
    internal ComboBox Markers { get; }
    internal ListBox Anchors { get; }
    internal TextBlock Mapping { get; }
    internal Grid Root { get; }

    internal PdfAlignmentPanel( INameScope names, Control setAnchor, Control removeAnchor, Control resetAnchors, Control verify )
    {
        Page = RegisterControl( names, "StudioPdfAlignmentPage", new NumericUpDown
        {
            Minimum = 1,
            Maximum = 1,
            Value = 1,
            Classes = { "studio-pdf-alignment-page" },
            ShowButtonSpinner = false
        } );
        Offset = RegisterControl( names, "StudioPdfOffset", new NumericUpDown
        {
            Minimum = - PageMapping.MaximumOffset,
            Maximum = PageMapping.MaximumOffset,
            Value = 0,
            Classes = { "studio-pdf-alignment-offset" },
            ShowButtonSpinner = false
        } );
        Markers = RegisterControl( names, "StudioPdfMarkers", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Classes = { "studio-pdf-alignment-markers" }
        } );
        AutomationProperties.SetName( Markers, UiText.OriginalEPUBMarkerForPDFCalibration );
        ToolTip.SetTip( Markers, UiText.ChooseAPrintedEPUBMarkerWithoutMovingAnyDocument );
        Anchors = RegisterControl( names,
            "StudioPdfAnchors",
            new ListBox
            {
                Classes = { "studio-pdf-alignment-anchors" },
                ItemTemplate = new FuncDataTemplate<PdfAnchorChoice?>( ( item, _ ) => new TextBlock
                {
                    Text = item?.Label,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { "studio-pdf-anchor-item" }
                } )
            } );
        AutomationProperties.SetName( Anchors, UiText.ExistingPDFCalibrationAnchors );
        ToolTip.SetTip( Anchors, UiText.SelectAnExistingAnchorToAdjustOrRemoveIt );
        Mapping = RegisterControl( names, "StudioPdfMapping", new TextBlock
        {
            Text = UiText.NoSourcePageSelected,
            TextWrapping = TextWrapping.Wrap,
            Classes = { "studio-pdf-mapping" }
        } );
        Follow = RegisterControl( names, "StudioPdfFollow", new CheckBox
        {
            Content = UiText.IncludePDFInSyncGroup,
            IsChecked = true
        } );
        Root = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            ColumnDefinitions = StudioLayout.Columns( "PdfAlignment.Columns" ),
            Classes = { "studio-pdf-alignment" }
        };
        var actions = Wrap( Text( UiText.PhysicalPDFPage ), Page, Text( UiText.FallbackOffset ), Offset, setAnchor, removeAnchor, resetAnchors );
        Grid.SetColumnSpan( actions, 2 );
        Root.Children.Add( actions );
        var sources = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { "studio-pdf-alignment-sources" }
        };
        sources.Children.Add( Markers );
        Place( sources, Anchors, 1 );
        Place( Root, sources, 1 );
        Place( Root,
            new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content = new StackPanel
                {
                    Classes = { "studio-pdf-alignment-details" },
                    Children = { Mapping, Wrap( Follow, verify ) }
                }
            },
            1,
            1 );
    }
}
