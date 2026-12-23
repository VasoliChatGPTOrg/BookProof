using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Layout;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The sample document supplies the same pair of texts to the comparison, code and paper views.</summary>
public sealed partial class DocumentPreview
{
    private sealed record PreviewBook( string Title, string Heading, string Subtitle, string NextHeading, string OriginalWord, string RevisedWord,
        string OriginalSnippet, string RevisionSnippet, ImmutableArray<string> Excerpts, ImmutableArray<string> Paragraphs, string Source );

    [ JsonSerializable( typeof( PreviewBook ) ) ]
    private sealed partial class PreviewJson : JsonSerializerContext;

    private static readonly Lazy<DocumentPreview> Asset = new( () => new DocumentPreview() );
    private readonly PreviewBook _book;

    private DocumentPreview()
    {
        using var stream = typeof( DocumentPreview ).Assembly.GetManifestResourceStream( "BookProof.Preview.book.json" )
            ?? throw new InvalidDataException( DocumentSurfacesText.PreviewBookDataIsMissing );
        _book = JsonSerializer.Deserialize( stream, PreviewJson.Default.PreviewBook )
            ?? throw new InvalidDataException( DocumentSurfacesText.PreviewBookDataIsMissing );
    }

    public static DocumentPreview Sample => Asset.Value;

    public string Title => _book.Title;

    public string OriginalSnippet => _book.OriginalSnippet;

    public string RevisionSnippet => _book.RevisionSnippet;

    public ImmutableArray<string> Excerpts => _book.Excerpts;

    public string Source( bool original ) => Version( _book.Source, original );

    private string Version( string text, bool original ) => original ? text.Replace( _book.RevisedWord, _book.OriginalWord, StringComparison.Ordinal ) : text;

    public ScrollViewer Paper( bool original, bool entire )
    {
        var text = new StackPanel
        {
            Classes = { StudioClasses.PreviewText }
        };
        text.Children.Add( new TextBlock
        {
            Text = _book.Heading,
            Classes = { StudioClasses.PreviewHeading },
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        text.Children.Add( new TextBlock
        {
            Text = _book.Subtitle,
            Classes = { StudioClasses.PreviewSubtitle },
            FontStyle = FontStyle.Italic,
            HorizontalAlignment = HorizontalAlignment.Center,
            FontFamily = Serif
        } );
        foreach ( var paragraph in _book.Paragraphs )
        {
            text.Children.Add( PreviewParagraph( Version( paragraph, original ) ) );
        }
        if ( entire )
        {
            AddNextChapterPreview( text );
        }
        return new ScrollViewer
        {
            FlowDirection = FlowDirection.LeftToRight,
            Content = new Border
            {
                Classes = { StudioClasses.Paper, StudioClasses.PreviewPaper },
                Child = text
            }
        };
    }

    private void AddNextChapterPreview( StackPanel text )
    {
        text.Children.Add( Text( ControlsText.Format( DocumentSurfacesText.PreviewChapterBoundary, "Text/Uvod.xhtml" ), StudioClasses.Muted ) );
        text.Children.Add( new TextBlock
        {
            Text = _book.NextHeading,
            FontFamily = Serif,
            Classes = { StudioClasses.PreviewHeading },
            FontWeight = FontWeight.Bold
        } );
        foreach ( var paragraph in _book.Paragraphs.Take( 3 ) )
        {
            text.Children.Add( PreviewParagraph( paragraph ) );
        }
    }

    private static SelectableTextBlock PreviewParagraph( string paragraph ) => new()
    {
        Text = paragraph,
        TextWrapping = TextWrapping.Wrap,
        Classes = { StudioClasses.PreviewParagraph },
        FontFamily = Serif
    };

    public TextBox Code( bool original = false ) => new()
    {
        Text = Source( original ),
        IsReadOnly = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        FontFamily = Mono,
        FlowDirection = FlowDirection.LeftToRight,
        Classes = { StudioClasses.PreviewCode },
        TextWrapping = TextWrapping.NoWrap
    };
}
