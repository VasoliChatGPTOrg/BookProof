namespace Vipl.BookProof.App.Dialogs.Publication;

/// <summary>
/// Lists every manifest item with its ID, href, media type and properties. IDs, media types and properties are edited in place; hrefs
/// change only by renaming the resource. Apply stays disabled while an item has a problem, and Cancel changes nothing.
/// </summary>
internal sealed class ManifestDialog : StudioDialog
{
    private readonly ManifestItem[] _items;
    private readonly TextBlock[] _problems;
    private readonly TextBlock _summary;
    private readonly Button _apply;

    internal ManifestDialog( ManifestForm form )
    {
        _items = [ .. form.Items ];
        Title = UiText.RibbonManifest;
        Classes.Add( "studio-manifest-dialog" );
        _summary = Register( "ManifestSummary", StudioControls.WrappedText( string.Empty ) );
        _apply = Register( "ManifestApply", PrimaryButton( UiText.ApplyManifest, () => _items.ToImmutableArray() ) );
        _problems = [ .. _items.Select( ( _, index ) => Register( "ManifestProblem-" + index, StudioControls.WrappedText( string.Empty ) ) ) ];
        var fields = new StackPanel
        {
            Classes = { "studio-dialog-form" }
        };
        for ( var index = 0; index < _items.Length; index ++ )
        {
            fields.Children.Add( ItemEditor( index ) );
            fields.Children.Add( _problems[ index ] );
        }

        Content = ScrollingForm( [ DialogTitle( Title ), StudioControls.WrappedText( UiText.ManifestHelp ), _summary ], _apply, fields );
        Validate();
    }

    private StackPanel ItemEditor( int index )
    {
        var item = _items[ index ];

        return StudioControls.Row(
            Field( "ManifestId", item.Id, UiText.ManifestId, ( entry, text ) => entry with
            {
                Id = text
            } ),
            StudioControls.Text( item.Href, "muted" ),
            Field( "ManifestMediaType", item.MediaType, UiText.ManifestMediaType, ( entry, text ) => entry with
            {
                MediaType = text
            } ),
            Field( "ManifestProperties", item.Properties, UiText.ManifestProperties, ( entry, text ) => entry with
            {
                Properties = text
            } ) );

        TextBox Field( string name, string value, string label, Func<ManifestItem, string, ManifestItem> change )
        {
            var box = TextField( name + "-" + index, value, label );
            box.TextChanged += ( _, _ ) =>
            {
                _items[ index ] = change( _items[ index ], box.Text ?? "" );
                Validate();
            };
            return box;
        }
    }

    private void Validate()
    {
        var rows = PackageManifest.Rows( _items );
        for ( var index = 0; index < rows.Length; index ++ )
        {
            _problems[ index ].Text = rows[ index ].Problem ?? string.Empty;
            _problems[ index ].IsVisible = rows[ index ].Problem is not null;
        }

        var problems = rows.Count( row => row.Problem is not null );
        _summary.Text = UiText.Format( UiText.ManifestSummary, rows.Length, problems );
        _apply.IsEnabled = problems == 0;
    }
}
