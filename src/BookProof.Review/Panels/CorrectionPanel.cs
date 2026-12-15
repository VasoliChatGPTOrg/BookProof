using Avalonia.Layout;

namespace Vipl.BookProof.Review;

/// <summary>The correction tab and its editors have one construction-time owner.</summary>
public sealed class CorrectionPanel
{
    public TextBlock Caption { get; }
    public TextBlock ProofingStatus { get; }
    public TextBox Before { get; }
    public TextBox After { get; }
    public TabItem Tab { get; }

    public CorrectionPanel( INameScope names, string caption, string before, string after, bool visible, Control actions )
    {
        Caption = RegisterControl( names, "StudioCorrectionCaption", Text( caption, StudioClasses.Muted ) );
        Before = RegisterControl( names, "StudioBeforeChange", new TextBox
        {
            Text = before,
            IsReadOnly = true
        } );
        After = RegisterControl( names, "StudioAfterChange", new TextBox
        {
            Text = after
        } );
        var correction = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "Correction.Rows" ),
            ColumnDefinitions = StudioLayout.Columns( "Correction.Columns" ),
            Classes = { StudioClasses.Correction }
        };
        Grid.SetColumnSpan( Caption, 3 );
        correction.Children.Add( Caption );
        Place( correction, Labeled( ControlsText.Original, Before ), 1 );
        Place( correction, Labeled( ControlsText.Revision, After ), 1, 1 );
        ProofingStatus = RegisterControl( names, "StudioLiveProofingStatus", Text( "", StudioClasses.Muted ) );
        ProofingStatus.IsVisible = false;
        var tools = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            Children = { ProofingStatus, actions }
        };
        Place( correction, tools, 1, 2 );
        Tab = RegisterControl( names, "StudioCorrectionTab", new TabItem
        {
            Header = ReviewText.Correction,
            Tag = WorkspaceDockingState.CorrectionPane,
            Content = correction,
            IsVisible = visible
        } );
    }
}
