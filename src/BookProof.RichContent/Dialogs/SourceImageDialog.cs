using System.Globalization;
using Avalonia.Platform.Storage;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.RichContent;

public sealed record ImageDialogRequest( SourceImageTarget Target, string? Path, ImmutableArray<BookResource> Resources, bool CanSet, ImageField First = ImageField.File );

public sealed record ImageDialogChoice( ImageEdit Image, ImageAsset? Asset = null );

/// <summary>
/// How the image dialog reaches a file outside the book: the host asks the user for a path with the storage of the
/// window that shows the dialog, and reads the chosen image.
/// </summary>
public sealed record ImageFiles( Func<IStorageProvider, Task<string?>> Pick, Func<string, CancellationToken, Task<ImageAsset>> Read );

public sealed class SourceImageDialog : OperationDialogView<LatestOperation>
{
    private readonly ImageFiles _files;
    private readonly bool _canSet;
    private readonly ComboBox _resources;
    private readonly TextBox _alt, _width, _height, _description;
    private readonly TextBlock _file = new(), _status = Announced( WrappedText( "" ) );
    private readonly Button _apply, _import;
    private ImageAsset? _asset;
    private bool _loading;

    public SourceImageDialog( ImageFiles files, ImageDialogRequest request )
    {
        _files = files;
        _canSet = request.CanSet;
        Classes.Add( StudioClasses.SourceImageDialog );
        Title = RichContentText.InsertOrEditImage;
        SizeToContent = SizeToContent.Height;
        _resources = Forms.Register( "ImageResource", new ComboBox
        {
            ItemsSource = request.Resources.Select( resource => resource.Path ).ToArray(),
            SelectedItem = request.Path,
            PlaceholderText = RichContentText.ChooseBookImage
        }, RichContentText.ChooseBookImage );
        _alt = Forms.TextField( "ImageAlternativeText", request.Target.AlternativeText, RichContentText.ImageAlternativeText );
        _width = Forms.TextField( "ImageWidth", request.Target.Width, RichContentText.ImageWidthPixels );
        _height = Forms.TextField( "ImageHeight", request.Target.Height, RichContentText.ImageHeightPixels );
        _description = Forms.TextField( "ImageDescription", request.Target.Description, RichContentText.ImageDescriptionTitle );
        _apply = new Button
        {
            Content = RichContentText.ApplyImage,
            IsDefault = true,
            Classes = { StudioClasses.Primary }
        };
        _apply.Click += ( _, _ ) => Apply();
        _import = Forms.Register( "ImageImport", new Button
        {
            Content = RichContentText.ImportImageFile
        }, RichContentText.ImportImageFile );
        _import.Click += ( _, _ ) => Events.Start( ImportAsync );
        _resources.SelectionChanged += ( _, _ ) =>
        {
            _asset = null;
            _file.Text = "";
            RefreshActions();
        };
        Content = Layout( request.CanSet );
        RefreshActions();
        Opened += ( _, _ ) => FieldOf( request.First ).Focus();
    }

    private Control FieldOf( ImageField field ) => field switch
    {
        ImageField.AlternativeText => _alt,
        ImageField.Size => _width,
        _ => _resources
    };

    private DockPanel Layout( bool canSet ) => Forms.ScrollingForm(
        [ DialogTitle( RichContentText.InsertOrEditImage ), WrappedText( canSet ? RichContentText.ImageEditingHelp : RichContentText.ProfileDisallowsImagesHelp ), WrappedText( RichContentText.ImageImportCheckpointHelp ) ],
        _apply,
        FormFields( _resources,
            Row( _import, _file ),
            Text( RichContentText.ImageAlternativeText ),
            _alt,
            Pair( RichContentText.ImageWidthPixels, _width, RichContentText.ImageHeightPixels, _height ),
            Text( RichContentText.ImageDescriptionTitle ),
            _description,
            _status ) );

    private Task ImportAsync() => Operation.RunAsync( async work =>
    {
        _loading = true;
        RefreshActions();
        try
        {
            var path = TopLevel.GetTopLevel( this ) is { } window ? await _files.Pick( window.StorageProvider ) : null;
            if ( path is null || !work.IsCurrent )
                return;
            var asset = await _files.Read( path, work.Token );
            if ( !work.IsCurrent )
                return;
            _resources.SelectedIndex = - 1;
            _asset = asset;
            _file.Text = asset.Name;
            _status.Text = RichContentText.ImageImportCheckpointHelp;
        }
        catch ( Exception error ) when ( error is not OperationCanceledException )
        {
            if ( work.IsCurrent )
            {
                _status.Text = FailureReason.Of( error );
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
        throw new InvalidDataException( RichContentText.ImageDimensionsMustBePositive );
    }
}
