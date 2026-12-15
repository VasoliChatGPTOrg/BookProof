namespace Vipl.BookProof.Review;

/// <summary>Owns the overview's track labels and its visible, accessible location caption.</summary>
public sealed class ChangeOverviewPanel : ToolPanel
{
    private readonly TextBlock _position;

    public ChangeOverview Map { get; }

    public ChangeOverviewPanel( NameScope names, Action<TextChange> navigate ) : base( names )
    {
        RowDefinitions = StudioLayout.Rows( "ChangeOverview.PanelRows" );
        var tracks = new Grid
        {
            RowDefinitions = StudioLayout.Rows( "ChangeOverview.Rows" ),
            ColumnDefinitions = StudioLayout.Columns( "ChangeOverview.Columns" ),
            Classes = { StudioClasses.ChangeOverviewTracks }
        };
        tracks.Children.Add( Text( ControlsText.Original, StudioClasses.Muted ) );
        Place( tracks, Text( ControlsText.Revision, StudioClasses.Muted ), 1 );
        Map = Named( "StudioChangeOverview", new ChangeOverview( navigate ) );
        Place( tracks, Map, 0, 1 );
        SetRowSpan( Map, 2 );
        Children.Add( tracks );
        _position = Named( "StudioChangeOverviewPosition", Text( ReviewText.ChangeOverviewEmpty, StudioClasses.Muted ) );
        _position.TextTrimming = TextTrimming.CharacterEllipsis;
        Place( this, _position, 1 );
    }

    public void Select( Comparison? comparison, TextChange? change, IReadOnlySet<string> reviewed )
    {
        var description = Map.Data.Entries.Length == 0 ? ReviewText.ChangeOverviewEmpty : ReviewText.ChangeOverviewChoose;
        var caption = description;
        if ( comparison is not null && change is not null )
        {
            description = ChangeDescriptions.Overview( comparison, change, reviewed.Contains( change.Fingerprint ) );
            caption = ControlsText.Format( ReviewText.ChangeOverviewPosition, change.Number, comparison.Changes.Count,
                ChangeDescriptions.Location( comparison, change, change.Category == ChangeKind.Removed ? BookSide.Original : BookSide.Revision ) );
        }

        Map.Select( change, description );
        _position.Text = caption;
        Describe( _position, description );
    }
}
