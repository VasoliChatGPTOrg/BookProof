using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>Stands before the text that the comparison leads to. It points down, so it reads the same in every script.</summary>
    private const string ComparisonDirection = "↓ ";

    private Task<bool> PreviewOriginalAsync( string path, Book book )
    {
        var chapters = new ListBox
        {
            ItemsSource = book.Documents.Select( document => ControlsText.Format( ControlsText.TwoPartDetail, document.Title, document.Path ) ).ToArray()
        };
        Describe( chapters, ControlsText.Original );
        var excerpt = WrappedText( string.Empty );
        var reader = new ScrollViewer
        {
            Content = excerpt
        };
        chapters.SelectionChanged += ( _, _ ) =>
        {
            if ( chapters.SelectedIndex < 0 )
                return;
            var document = book.Documents[ chapters.SelectedIndex ];
            var text = document.Dom.Body?.TextContent.Trim() ?? string.Empty;
            const int limit = 1500;
            excerpt.Text = text.Length <= limit ? text : string.Concat( text.AsSpan( 0, char.IsHighSurrogate( text[ limit - 1 ] ) ? limit - 1 : limit ), "…" );
            reader.Offset = default;
        };
        chapters.SelectedIndex = 0;
        var preview = new Grid
        {
            RowDefinitions = new( "*,*" ),
            Children = { chapters, At( reader, 1 ) }
        };
        return DialogViewWindow.ShowAsync<bool>( this, new SourcePreviewDialog( path, ShellText.OpenOriginalBook, preview, ComparisonPreview( book ) ) );
    }

    /// <summary>The direction and the scope of the comparison that the book is to take part in: each text by its role, its name and what may be done with it (#736).</summary>
    private TextBlock[] ComparisonPreview( Book original )
    {
        var reference = Source( BookSide.Original, original, ControlsText.ReadOnly );
        return Session.Project.After is not { } revision ? [ reference ]
            : [ reference,
                Source( BookSide.Revision, revision, ControlsText.Editable, ComparisonDirection ),
                WrappedText( ControlsText.Format( ShellText.SettingsChoice, ReviewText.TextContent, ChangeTypeText.Scope( Session.Project.Options.Scope ) ) ) ];

        static TextBlock Source( BookSide side, Book book, string role, string direction = "" ) =>
            WrappedText( direction + ControlsText.Format( ControlsText.ThreePartDetail, DocumentPanes.SourceTitle( side, book ), book.Name, role ) );
    }

    // A preview must not rebind the live renderer. Keep its bitmap alive until the window closes.
    private async Task<bool> PreviewScanAsync( string path, ImmutableArray<byte> bytes, LatestOperation.Ticket request )
    {
        using var cache = new PdfPageCache( Options.Pdf );
        cache.Bind( bytes );
        var png = await cache.GetAsync( 1, request.Token );
        if ( !request.IsCurrent || _closed )
            return false;
        using var stream = new MemoryStream( png, writable: false );
        using var bitmap = new Bitmap( stream );
        var page = new Image
        {
            Source = bitmap,
            Stretch = Stretch.Uniform
        };
        Describe( page, UiText.OriginalPDF );
        using SourcePreviewDialog preview = new( path, ShellText.OpenOriginalPDF, page,
            WrappedText( ControlsText.Format( ControlsText.ThreePartDetail, UiText.OriginalPDF, Path.GetFileName( path ), ControlsText.ReadOnly ) ) );
        return await DialogViewWindow.ShowAsync<bool>( this, preview );
    }

    internal sealed class SourcePreviewDialog : DialogView
    {
        internal SourcePreviewDialog( string path, string action, Control preview, params TextBlock[] sources )
        {
            Title = ControlsText.Preview;
            CanResize = true;
            Classes.Add( StudioClasses.PresentationDialog );
            Content = Forms.PreviewForm( [ DialogForms.DialogTitle( action ), WrappedText( path ), .. sources ], Forms.PrimaryButton( action, () => true ), preview );
        }
    }
}
