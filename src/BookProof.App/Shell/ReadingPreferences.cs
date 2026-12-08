namespace Vipl.BookProof.App.Shell;

internal enum ReadingScheme
{
    Book, Light, Sepia, Dark
}

internal sealed record ReadingPreferences( ReadingScheme Scheme = ReadingScheme.Book,
    ReadingFont Font = ReadingFont.Book,
    double Scale = 1,
    double? Leading = null,
    double? Width = null,
    double? Margin = null,
    TextAlignment? Alignment = null,
    int? Columns = null )
{
    /// <summary>The line height a book gets when its CSS names none, shown while the reading preferences follow the book.</summary>
    internal const double BookLeading = 1.5;

    internal DocumentPresentation ApplyTo( DocumentPresentation original )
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
        }
        if ( Margin is { } margin )
        {
            paper.Left = paper.Right = paper.Top = paper.Bottom = margin;
        }
        return paper;
    }

    internal bool Valid => Enum.IsDefined( Scheme ) && Enum.IsDefined( Font ) && Scale is >= .8 and <= 2
        && Leading is null or >= 1 and <= 3 && Width is null or >= 240 and <= 2400 && Margin is null or >= 0 and <= 150
        && ( Alignment is null || Enum.IsDefined( Alignment.Value ) )
        && Columns is null or >= DocumentPresentation.AutomaticColumns and <= DocumentPresentation.MaximumColumns;
}

internal sealed class ReadingPreferenceStore( string path )
{
    private readonly PreferenceStore<ReadingPreferences> _store = new( path, new(), PreferenceJson.Default.ReadingPreferences, preferences => preferences.Valid );

    internal ReadingPreferences Current => _store.Current;

    internal Task StartLoading() => _store.StartLoading();

    internal void Choose( ReadingPreferences value )
    {
        if ( !value.Valid )
        {
            throw new ArgumentOutOfRangeException( nameof( value ) );
        }
        _store.Write( value );
    }
}
