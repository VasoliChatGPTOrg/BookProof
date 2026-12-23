namespace Vipl.BookProof.EpubStructure;

/// <summary>
/// Lists every manifest item with its ID, href, media type and properties. IDs, media types and properties are edited in place; hrefs
/// change only by renaming the resource. Apply stays disabled while an item has a problem, and Cancel changes nothing.
/// </summary>
public sealed class ManifestDialog : DialogView
{
    private readonly ManifestItem[] _items;
    private readonly TextBlock[] _problems;
    private readonly TextBlock _summary;
    private readonly Button _apply;

    public ManifestDialog( ManifestForm form )
    {
        _items = [ .. form.Items ];
        CanResize = true;
        Classes.Add( StudioClasses.PackageListDialog );
        Title = EpubStructureText.RibbonManifest;
        _summary = Forms.Register( "ManifestSummary", WrappedText( string.Empty ) );
        _apply = Forms.Register( "ManifestApply", Forms.PrimaryButton( EpubStructureText.ApplyManifest, () => _items.ToImmutableArray() ) );
        _problems = [ .. _items.Select( ( _, index ) => Forms.Register( "ManifestProblem-" + index, WrappedText( string.Empty ) ) ) ];
        var fields = new StackPanel
        {
            Classes = { StudioClasses.DialogForm }
        };
        for ( var index = 0; index < _items.Length; index ++ )
        {
            fields.Children.Add( ItemEditor( index ) );
            fields.Children.Add( _problems[ index ] );
        }

        Content = Forms.ScrollingForm( [ DialogTitle( Title ), WrappedText( EpubStructureText.ManifestHelp ), _summary ], _apply, fields );
        Validate();
    }

    private Grid ItemEditor( int index )
    {
        var item = _items[ index ];
        var href = ChromeText( item.Href, StudioClasses.Muted );
        // The name at the end tells the files of a folder apart.
        href.TextTrimming = TextTrimming.PathSegmentEllipsis;

        return InColumns( "Manifest.Columns",
            StudioClasses.InlineRow,
            Field( "ManifestId", item.Id, EpubStructureText.ManifestId, ( entry, text ) => entry with
            {
                Id = text
            } ),
            href,
            Field( "ManifestMediaType", item.MediaType, EpubStructureText.ManifestMediaType, ( entry, text ) => entry with
            {
                MediaType = text
            } ),
            Field( "ManifestProperties", item.Properties, EpubStructureText.ManifestProperties, ( entry, text ) => entry with
            {
                Properties = text
            } ) );

        TextBox Field( string name, string value, string label, Func<ManifestItem, string, ManifestItem> change )
        {
            var box = Forms.TextField( name + "-" + index, value, label );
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
        _summary.Text = ControlsText.Format( EpubStructureText.ManifestSummary, rows.Length, problems );
        _apply.IsEnabled = problems == 0;
    }
}
