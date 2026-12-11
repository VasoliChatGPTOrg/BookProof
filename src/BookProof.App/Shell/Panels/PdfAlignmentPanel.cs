using Avalonia.Automation;
using Avalonia.Controls.Primitives;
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
            Classes = { StudioClasses.PdfAlignmentPage },
            ShowButtonSpinner = false
        } );
        Offset = RegisterControl( names, "StudioPdfOffset", new NumericUpDown
        {
            Minimum = - PageMapping.MaximumOffset,
            Maximum = PageMapping.MaximumOffset,
            Value = 0,
            Classes = { StudioClasses.PdfAlignmentOffset },
            ShowButtonSpinner = false
        } );
        Markers = RegisterControl( names, "StudioPdfMarkers", new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Classes = { StudioClasses.PdfAlignmentMarkers }
        } );
        AutomationProperties.SetName( Markers, UiText.OriginalEPUBMarkerForPDFCalibration );
        ToolTip.SetTip( Markers, UiText.ChooseAPrintedEPUBMarkerWithoutMovingAnyDocument );
        Anchors = RegisterControl( names,
            "StudioPdfAnchors",
            new ListBox
            {
                Classes = { StudioClasses.PdfAlignmentAnchors },
                ItemTemplate = new FuncDataTemplate<PdfAnchorChoice?>( ( item, _ ) => new TextBlock
                {
                    Text = item?.Label,
                    TextWrapping = TextWrapping.Wrap,
                    Classes = { StudioClasses.PdfAnchorItem }
                } )
            } );
        AutomationProperties.SetName( Anchors, UiText.ExistingPDFCalibrationAnchors );
        ToolTip.SetTip( Anchors, UiText.SelectAnExistingAnchorToAdjustOrRemoveIt );
        Mapping = RegisterControl( names, "StudioPdfMapping", new TextBlock
        {
            Text = UiText.NoSourcePageSelected,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.PdfMapping }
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
            Classes = { StudioClasses.PdfAlignment }
        };
        var actions = Wrap( Text( UiText.PhysicalPDFPage ), Page, Text( UiText.FallbackOffset ), Offset, setAnchor, removeAnchor, resetAnchors );
        Grid.SetColumnSpan( actions, 2 );
        Root.Children.Add( actions );
        var sources = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.PdfAlignmentSources }
        };
        sources.Children.Add( Markers );
        Place( sources, Anchors, 1 );
        Place( Root, sources, 1 );
        Place( Root,
            new ScrollViewer
            {
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = new StackPanel
                {
                    Classes = { StudioClasses.PdfAlignmentDetails },
                    Children = { Mapping, Wrap( Follow, verify ) }
                }
            },
            1,
            1 );
    }
}
