using System.Globalization;

namespace BookProof.App.Dialogs.Images;

internal sealed record ImageDialogRequest( SourceImageTarget Target, string? Path, ImmutableArray<BookResource> Resources, bool CanSet );

internal sealed record ImageDialogChoice( ImageEdit Image, ImageAsset? Asset = null );

internal sealed class SourceImageDialog : StudioDialog
{
    private readonly IWorkspaceStorage _storage;
    private readonly bool _canSet;
    private readonly LatestOperation _load = new();
    private readonly ComboBox _resources;
    private readonly TextBox _alt, _width, _height, _description;
    private readonly TextBlock _file = new(), _status = new()
    {
        TextWrapping = TextWrapping.Wrap
    };
    private readonly Button _apply, _import;
    private ImageAsset? _asset;
    private bool _loading;

    internal SourceImageDialog( IWorkspaceStorage storage, ImageDialogRequest request )
    {
        _storage = storage;
        _canSet = request.CanSet;
        Classes.Add( "studio-source-image-dialog" );
        Title = UiText.InsertOrEditImage;
        SizeToContent = SizeToContent.Height;
        _resources = Register( "ImageResource", new ComboBox
        {
            ItemsSource = request.Resources.Select( resource => resource.Path ).ToArray(),
            SelectedItem = request.Path,
            PlaceholderText = UiText.ChooseBookImage
        }, UiText.ChooseBookImage );
        _alt = Field( "ImageAlternativeText", request.Target.AlternativeText, UiText.ImageAlternativeText );
        _width = Field( "ImageWidth", request.Target.Width, UiText.ImageWidthPixels );
        _height = Field( "ImageHeight", request.Target.Height, UiText.ImageHeightPixels );
        _description = Field( "ImageDescription", request.Target.Description, UiText.ImageDescriptionTitle );
        _apply = new Button
        {
            Content = UiText.ApplyImage,
            IsDefault = true,
            Classes = { "studio-primary" }
        };
        _apply.Click += ( _, _ ) => Apply();
        _import = Register( "ImageImport", new Button
        {
            Content = UiText.ImportImageFile
        }, UiText.ImportImageFile );
        _import.Click += async ( _, _ ) => await ImportAsync();
        _resources.SelectionChanged += ( _, _ ) =>
        {
            _asset = null;
            _file.Text = "";
            RefreshActions();
        };
        Content = Layout( request.CanSet );
        Closed += ( _, _ ) => _load.Dispose();
        RefreshActions();
    }

    private TextBox Field( string name, string value, string label ) => Register( name, new TextBox
    {
        Text = value
    }, label );

    private Control Layout( bool canSet ) => new StackPanel
    {
        Classes = { "studio-dialog-panel", "studio-dialog-panel-loose" },
        Children =
        {
            DialogTitle( UiText.InsertOrEditImage ),
            WrappedText( canSet ? UiText.ImageEditingHelp : UiText.ProfileDisallowsImagesHelp ),
            WrappedText( UiText.ImageImportCheckpointHelp ),
            _resources,
            StudioControls.Row( _import, _file ),
            new TextBlock
            {
                Text = UiText.ImageAlternativeText
            },
            _alt,
            Pair( UiText.ImageWidthPixels, _width, UiText.ImageHeightPixels, _height ),
            new TextBlock
            {
                Text = UiText.ImageDescriptionTitle
            },
            _description,
            _status,
            StudioControls.Row( CancelButton(), _apply )
        }
    };

    private Task ImportAsync() => _load.RunAsync( async work =>
    {
        _loading = true;
        RefreshActions();
        try
        {
            var path = await _storage.PickAsync( StorageProvider, UiText.ImportImageFile, ImageAsset.FilePatterns.ToArray() );
            if ( path is null || !work.IsCurrent )
                return;
            var asset = await _storage.ReadImageAsync( path, work.Token );
            if ( !work.IsCurrent )
                return;
            _resources.SelectedIndex = - 1;
            _asset = asset;
            _file.Text = asset.Name;
            _status.Text = UiText.ImageImportCheckpointHelp;
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            if ( work.IsCurrent )
            {
                _status.Text = error.Message;
            }
        }
        finally
        {
            if ( work.IsCurrent )
            {
                _loading = false;
                RefreshActions();
            }
        }
    } );

    private void RefreshActions()
    {
        _apply.IsEnabled = _canSet && !_loading && ( _asset is not null || _resources.SelectedItem is string );
        _import.IsEnabled = _canSet && !_loading;
    }

    private void Apply()
    {
        try
        {
            var edit = new ImageEdit( _resources.SelectedItem as string ?? "", _alt.Text ?? "", Dimension( _width ), Dimension( _height ), _description.Text ?? "" );
            Close( new ImageDialogChoice( edit, _asset ) );
        }
        catch ( InvalidDataException error )
        {
            _status.Text = error.Message;
        }
    }

    private static int? Dimension( TextBox field )
    {
        if ( string.IsNullOrWhiteSpace( field.Text ) )
            return null;
        if ( int.TryParse( field.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var value ) && value > 0 )
            return value;
        throw new InvalidDataException( BookProof.Core.Localization.ErrorText.ImageDimensionsMustBePositive );
    }
}
