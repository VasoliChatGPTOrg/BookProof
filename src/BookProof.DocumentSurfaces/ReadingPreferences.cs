using System.Text.Json.Serialization;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The paper and ink a reader chose for the document views; <see cref="Book"/> keeps the book's own.</summary>
public enum ReadingScheme
{
    Book, Light, Sepia, Dark
}

/// <summary>How a reader asked the document views to present a book, wherever the book itself leaves a choice.</summary>
public sealed record ReadingPreferences( ReadingScheme Scheme = ReadingScheme.Book,
    ReadingFont Font = ReadingFont.Book,
    double Scale = 1,
    double? Leading = null,
    double? Width = null,
    double? Margin = null,
    TextAlignment? Alignment = null,
    int? Columns = null,
    bool BreakAtPages = false )
{
    /// <summary>The line height a book gets when its CSS names none, shown while the reading preferences follow the book.</summary>
    public const double BookLeading = 1.5;

    public DocumentPresentation ApplyTo( DocumentPresentation original )
    {
        var paper = DocumentPresentation.Normalize( original );
        if ( Font != ReadingFont.Book )
        {
            paper.Font = Font;
        }
        if ( Width is { } width )
        {
            paper.Width = width;
            paper.FitToPane = false;
        }
        if ( Columns is { } columns )
        {
            paper.Columns = columns;
            paper.ColumnsBreakAtPages = BreakAtPages;
        }
        if ( Margin is { } margin )
        {
            paper.Left = paper.Right = paper.Top = paper.Bottom = margin;
        }
        return paper;
    }

    /// <summary>Whether every choice is within the range the views can present. It is not part of the saved preferences.</summary>
    [ JsonIgnore ]
    public bool Valid => Enum.IsDefined( Scheme ) && Enum.IsDefined( Font ) && Scale is >= .8 and <= 2
        && Leading is null or >= 1 and <= 3 && Width is null or >= 240 and <= 2400 && Margin is null or >= 0 and <= 150
        && ( Alignment is null || Enum.IsDefined( Alignment.Value ) )
        && Columns is null or >= DocumentPresentation.AutomaticColumns and <= DocumentPresentation.MaximumColumns;
}
