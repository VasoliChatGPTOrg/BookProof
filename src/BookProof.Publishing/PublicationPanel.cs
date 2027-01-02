using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Publishing;

/// <summary>
/// The Publication panel of the Publishing workspace (#600, following the #465 dashboard): what the committed revision will
/// publish (title, creator, language, chapters and the cover), how many drafts are still pending, and each readiness check as a
/// live row. It reads the same <see cref="PublicationReadiness"/> as the dashboard dialog and runs the same existing commands to
/// settle a check or export; it changes nothing itself.
/// </summary>
public sealed class PublicationPanel( INameScope names,
    Func<EditingSession> session,
    Func<PublicationReadiness> read,
    PublicationTargets targets,
    Func<string, bool> canExecute,
    Func<string, Task> execute,
    EventWork events ) : IDisposable
{
    private EditingSession Session => session();

    private TextBlock? _publicationTitle;
    private TextBlock? _publicationState;
    private Image? _publicationCover;
    private ListBox? _publicationChecks;
    private Button? _publicationSettle;
    private Button? _publicationExport;
    private ( string Path, ImmutableArray<byte> Bytes )? _publicationCoverSource;

    public PublicationReadiness? ShownPublicationReadiness { get; private set; }

    public StackPanel Build()
    {
        // Title and state wrap in the narrow panel rather than being cut off.
        _publicationTitle = RegisterControl( names, "StudioPublicationTitle", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        } );
        _publicationState = RegisterControl( names, "StudioPublicationState", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        _publicationCover = RegisterControl( names, "StudioPublicationCover", new Image
        {
            MaxHeight = StudioLayout.Number( "Publication.CoverHeight" ),
            HorizontalAlignment = HorizontalAlignment.Left
        } );
        Describe( _publicationCover, PublishingText.PublicationCheckCover );
        _publicationChecks = RegisterControl( names,
            "StudioPublicationChecks",
            new ListBox
            {
                ItemTemplate = new FuncDataTemplate<ViewChoice<PublicationCheck>?>( ( option, _ ) => new TextBlock
                {
                    Text = option?.Caption ?? "",
                    TextWrapping = TextWrapping.Wrap
                } )
            } );
        Describe( _publicationChecks, PublishingText.PublicationReadinessChecks );
        _publicationSettle = PanelAction( names, "StudioPublicationSettle", PublishingText.PublicationReadinessSettle, SettleChosenPublicationCheck );
        _publicationExport = PanelAction( names, "StudioPublicationExport", ControlsText.ExportEPUB, Export );
        _publicationChecks.SelectionChanged += ( _, _ ) => _publicationSettle.IsEnabled = ChosenPublicationCommand() is not null;
        var panel = new StackPanel
        {
            Children =
            {
                _publicationTitle, _publicationState, _publicationCover, _publicationChecks, WrappingRow( _publicationSettle, _publicationExport )
            }
        };
        // The panel is built with the window; it reads the readiness again whenever it is shown.
        panel.AttachedToVisualTree += ( _, _ ) => Refresh();
        return panel;
    }

    /// <summary>Shows the current readiness of the committed revision; the selected check stays selected while it is listed.</summary>
    public void Refresh()
    {
        if ( _publicationChecks is null || _publicationTitle is null || _publicationState is null || _publicationCover is null )
            return;
        var readiness = ShownPublicationReadiness = read();
        var check = readiness.Checks.ToDictionary( entry => entry.Kind );
        _publicationTitle.Text = check.GetValueOrDefault( PublicationCheckKind.Title )?.Value ?? Session.Project.After?.Name ?? ControlsText.OpenARevisionEPUBFirst;
        var chapters = Session.Project.After?.Documents.Count ?? 0;
        _publicationState.Text = ControlsText.Format( PublishingText.PublicationPanelState,
            check.GetValueOrDefault( PublicationCheckKind.Creator )?.Value ?? PublishingText.PublicationFindingMissing,
            check.GetValueOrDefault( PublicationCheckKind.Language )?.Value ?? PublishingText.PublicationFindingMissing,
            chapters,
            Session.Buffers.Count( buffer => buffer.Modified ),
            PublicationReadinessText.Summary( readiness ) );
        ShowPublicationCover( check.GetValueOrDefault( PublicationCheckKind.Cover )?.Value );

        var selected = ( _publicationChecks.SelectedItem as ViewChoice<PublicationCheck> )?.Value.Kind;
        var rows = readiness.Checks.Select( entry => new ViewChoice<PublicationCheck>( entry, PublicationReadinessText.Row( entry ) ) ).ToArray();
        using ListFocus keyboard = new( _publicationChecks );
        _publicationChecks.ItemsSource = rows;
        _publicationChecks.SelectedIndex = selected is { } kind
            ? Array.FindIndex( rows, row => row.Value.Kind == kind )
            : readiness.FirstUnsettled;
        _publicationSettle!.IsEnabled = ChosenPublicationCommand() is not null;
        _publicationExport!.IsEnabled = readiness.CanExport && targets.Epub is { } export && canExecute( export );
    }

    /// <summary>Decodes the committed cover image again only when its resource or bytes changed.</summary>
    private void ShowPublicationCover( string? path )
    {
        var bytes = path is not null && Session.Project.After?.Resources.TryGetValue( path, out var resource ) == true ? resource : default;
        if ( _publicationCoverSource is { } shown && shown.Path == path && shown.Bytes.Equals( bytes ) )
            return;
        var previous = _publicationCover!.Source as Bitmap;
        _publicationCover.Source = path is null || bytes.IsDefault ? null : DisplayImage.Decode( bytes );
        _publicationCover.IsVisible = _publicationCover.Source is not null;
        previous?.Dispose();
        _publicationCoverSource = path is null ? null : ( path, bytes );
    }

    public void Dispose()
    {
        if ( _publicationCover?.Source is Bitmap image )
        {
            _publicationCover.Source = null;
            image.Dispose();
        }
        _publicationCoverSource = null;
    }

    private void Export()
    {
        if ( targets.Epub is { } command && canExecute( command ) )
        {
            events.Start( () => execute( command ) );
        }
    }

    private string? ChosenPublicationCommand() =>
        ( _publicationChecks?.SelectedItem as ViewChoice<PublicationCheck> )?.Value is { } check ? targets.Settle( check ) : null;

    private void SettleChosenPublicationCheck()
    {
        if ( ChosenPublicationCommand() is { } command )
        {
            events.Start( () => execute( command ) );
        }
    }
}
