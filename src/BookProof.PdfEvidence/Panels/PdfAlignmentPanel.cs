using Avalonia.Automation;
using Avalonia.Controls.Templates;
using Avalonia.Layout;

namespace Vipl.BookProof.PdfEvidence;

public sealed record PdfAnchorChoice( PageCalibration Anchor, string Label )
{
    public override string ToString() => Label;
}

/// <summary>Constructs the calibration controls together so sync handlers always see a complete panel.</summary>
public sealed class PdfAlignmentPanel
{
    public NumericUpDown Page { get; }
    public NumericUpDown Offset { get; }
    public CheckBox Follow { get; }
    public ComboBox Markers { get; }
    public ListBox Anchors { get; }
    public TextBlock Mapping { get; }

    /// <summary>The panel as a pane shows it: a pane that is too short for its parts scrolls to them (#573).</summary>
    public OverflowScroll Root { get; }

    public PdfAlignmentPanel( INameScope names, Control setAnchor, Control removeAnchor, Control resetAnchors, Control verify )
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
        AutomationProperties.SetName( Markers, PdfEvidenceText.OriginalEPUBMarkerForPDFCalibration );
        ToolTip.SetTip( Markers, PdfEvidenceText.ChooseAPrintedEPUBMarkerWithoutMovingAnyDocument );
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
        AutomationProperties.SetName( Anchors, PdfEvidenceText.ExistingPDFCalibrationAnchors );
        ToolTip.SetTip( Anchors, PdfEvidenceText.SelectAnExistingAnchorToAdjustOrRemoveIt );
        Mapping = RegisterControl( names, "StudioPdfMapping", new TextBlock
        {
            Text = PdfEvidenceText.NoSourcePageSelected,
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.PdfMapping }
        } );
        Follow = RegisterControl( names, "StudioPdfFollow", new CheckBox
        {
            Content = PdfEvidenceText.IncludePDFInSyncGroup,
            IsChecked = true
        } );
        var parts = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            ColumnDefinitions = StudioLayout.Columns( "PdfAlignment.Columns" ),
            Classes = { StudioClasses.PdfAlignment }
        };
        var actions = Wrap( Text( PdfEvidenceText.PhysicalPDFPage ), Page, Text( PdfEvidenceText.FallbackOffset ), Offset, setAnchor, removeAnchor, resetAnchors );
        Grid.SetColumnSpan( actions, 2 );
        parts.Children.Add( actions );
        var sources = new Grid
        {
            RowDefinitions = new( "Auto,*" ),
            Classes = { StudioClasses.PdfAlignmentSources }
        };
        sources.Children.Add( Markers );
        Place( sources, new ListFrame( "PdfAlignment.Anchors.MinHeight", Anchors ), 1 );
        Place( parts, sources, 1 );
        Place( parts,
            new StackPanel
            {
                Classes = { StudioClasses.PdfAlignmentDetails },
                Children = { Mapping, Wrap( Follow, verify ) }
            },
            1,
            1 );
        Root = new()
        {
            Content = parts
        };
    }
}
