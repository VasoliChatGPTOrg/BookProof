using Avalonia.Controls.Templates;
using Avalonia.Media.Imaging;
using Vipl.BookProof.App.Dialogs.Publication;
using Vipl.BookProof.App.Documents.Images;

namespace Vipl.BookProof.App;

/// <summary>
/// The Publication panel of the Publishing workspace (#600, following the #465 dashboard): what the committed revision will
/// publish (title, creator, language, chapters and the cover), how many drafts are still pending, and each readiness check as a
/// live row. It reads the same <see cref="PublicationReadiness"/> as the dashboard dialog and runs the same existing commands to
/// settle a check or export; it changes nothing itself.
/// </summary>
public sealed partial class StudioWindow
{
    private const string PublicationPane = "publication";

    private TextBlock? _publicationTitle;
    private TextBlock? _publicationState;
    private Image? _publicationCover;
    private ListBox? _publicationChecks;
    private Button? _publicationSettle;
    private Button? _publicationExport;
    private ( string Path, ImmutableArray<byte> Bytes )? _publicationCoverSource;

    internal PublicationReadiness? ShownPublicationReadiness { get; private set; }

    private StackPanel PublicationPanelContent()
    {
        // Title and state wrap in the narrow panel rather than being cut off.
        _publicationTitle = RegisterControl( _names, "StudioPublicationTitle", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontWeight = FontWeight.SemiBold
        } );
        _publicationState = RegisterControl( _names, "StudioPublicationState", new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Classes = { StudioClasses.Muted }
        } );
        _publicationCover = RegisterControl( _names, "StudioPublicationCover", new Image
        {
            MaxHeight = StudioLayout.Number( "Publication.CoverHeight" ),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left
        } );
        Describe( _publicationCover, UiText.PublicationCheckCover );
        _publicationChecks = RegisterControl( _names,
            "StudioPublicationChecks",
            new ListBox
            {
                ItemTemplate = new FuncDataTemplate<ViewChoice<PublicationCheck>?>( ( option, _ ) => new TextBlock
                {
                    Text = option?.Caption ?? "",
                    TextWrapping = TextWrapping.Wrap
                } )
            } );
        Describe( _publicationChecks, UiText.PublicationReadinessChecks );
        _publicationSettle = Button( "StudioPublicationSettle", UiText.PublicationReadinessSettle, () => SettleChosenPublicationCheck() );
        _publicationExport = Button( "StudioPublicationExport", UiText.ExportEPUB, () => Events.Start( () => ExecuteAsync( FileCommandRules.Export ) ) );
        _publicationChecks.SelectionChanged += ( _, _ ) => _publicationSettle.IsEnabled = ChosenPublicationCommand() is not null;
        var panel = new StackPanel
        {
            Children =
            {
                _publicationTitle, _publicationState, _publicationCover, _publicationChecks, Row( _publicationSettle, _publicationExport )
            }
        };
        // The panel is built with the window; it reads the readiness again whenever it is shown.
        panel.AttachedToVisualTree += ( _, _ ) => ShowPublicationPanel();
        return panel;

        Button Button( string name, string label, Action run )
        {
            var button = RegisterControl( _names, name, new Button
            {
                Content = label,
                Classes = { StudioClasses.Command }
            } );
            Describe( button, label );
            button.Click += ( _, _ ) => run();
            return button;
        }
    }

    /// <summary>Shows the current readiness of the committed revision; the selected check stays selected while it is listed.</summary>
    private void ShowPublicationPanel()
    {
        if ( _publicationChecks is null || _publicationTitle is null || _publicationState is null || _publicationCover is null )
            return;
        var readiness = ShownPublicationReadiness = ReadPublicationReadiness();
        var check = readiness.Checks.ToDictionary( entry => entry.Kind );
        _publicationTitle.Text = check.GetValueOrDefault( PublicationCheckKind.Title )?.Value ?? Session.Project.After?.Name ?? UiText.OpenARevisionEPUBFirst;
        var chapters = Session.Project.After?.Documents.Count ?? 0;
        _publicationState.Text = UiText.Format( UiText.PublicationPanelState,
            check.GetValueOrDefault( PublicationCheckKind.Creator )?.Value ?? UiText.PublicationFindingMissing,
            check.GetValueOrDefault( PublicationCheckKind.Language )?.Value ?? UiText.PublicationFindingMissing,
            chapters,
            Session.Buffers.Count( buffer => buffer.Modified ),
            PublicationReadinessText.Summary( readiness ) );
        ShowPublicationCover( check.GetValueOrDefault( PublicationCheckKind.Cover )?.Value );

        var selected = ( _publicationChecks.SelectedItem as ViewChoice<PublicationCheck> )?.Value.Kind;
        var rows = readiness.Checks.Select( entry => new ViewChoice<PublicationCheck>( entry, PublicationReadinessText.Row( entry ) ) ).ToArray();
        _publicationChecks.ItemsSource = rows;
        _publicationChecks.SelectedIndex = selected is { } kind
            ? Array.FindIndex( rows, row => row.Value.Kind == kind )
            : Array.FindIndex( rows, row => row.Value.Level != PublicationCheckLevel.Ready );
        _publicationSettle!.IsEnabled = ChosenPublicationCommand() is not null;
        _publicationExport!.IsEnabled = readiness.CanExport && CommandUnavailable( FileCommandRules.Export ) is null;
    }

    /// <summary>Decodes the committed cover image again only when its resource or bytes changed.</summary>
    private void ShowPublicationCover( string? path )
    {
        var bytes = path is not null && Session.Project.After?.Resources.TryGetValue( path, out var resource ) == true ? resource : default;
        if ( _publicationCoverSource is { } shown && shown.Path == path && shown.Bytes.Equals( bytes ) )
            return;
        var previous = _publicationCover!.Source as Bitmap;
        _publicationCover.Source = path is null || bytes.IsDefault ? null : DesignImages.Decode( bytes );
        _publicationCover.IsVisible = _publicationCover.Source is not null;
        previous?.Dispose();
        _publicationCoverSource = path is null ? null : ( path, bytes );
    }

    private string? ChosenPublicationCommand() =>
        ( _publicationChecks?.SelectedItem as ViewChoice<PublicationCheck> )?.Value is { } check ? PublicationReadinessText.Command( check ) : null;

    private void SettleChosenPublicationCheck()
    {
        if ( ChosenPublicationCommand() is { } command )
        {
            Events.Start( () => ExecuteAsync( command ) );
        }
    }
}
