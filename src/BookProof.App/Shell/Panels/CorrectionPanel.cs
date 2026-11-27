using Avalonia.Layout;

namespace BookProof.App.Shell.Panels;

/// <summary>The correction tab and its editors have one construction-time owner.</summary>
internal sealed class CorrectionPanel
{
    internal TextBlock Caption { get; }
    internal TextBox Before { get; }
    internal TextBox After { get; }
    internal TabItem Tab { get; }

    internal CorrectionPanel( INameScope names, string caption, string before, string after, bool visible, Control actions )
    {
        Caption = RegisterControl( names, "StudioCorrectionCaption", Text( caption, "muted" ) );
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
            Classes = { "studio-correction" }
        };
        Grid.SetColumnSpan( Caption, 3 );
        correction.Children.Add( Caption );
        Place( correction, Labeled( UiText.Original, Before ), 1 );
        Place( correction, Labeled( UiText.Revision, After ), 1, 1 );
        actions.VerticalAlignment = VerticalAlignment.Bottom;
        Place( correction, actions, 1, 2 );
        Tab = RegisterControl( names, "StudioCorrectionTab", new TabItem
        {
            Header = UiText.Correction,
            Tag = WorkspaceDockingState.CorrectionPane,
            Content = correction,
            IsVisible = visible
        } );
    }
}
