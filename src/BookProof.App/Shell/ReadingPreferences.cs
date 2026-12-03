using System.Text.Json;
using Avalonia.Media;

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
    TextAlignment? Alignment = null )
{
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
        if ( Margin is { } margin )
        {
            paper.Left = paper.Right = paper.Top = paper.Bottom = margin;
        }
        return paper;
    }

    internal bool Valid => Enum.IsDefined( Scheme ) && Enum.IsDefined( Font ) && Scale is >= .8 and <= 2
        && Leading is null or >= 1 and <= 3 && Width is null or >= 240 and <= 2400 && Margin is null or >= 0 and <= 150
        && ( Alignment is null || Enum.IsDefined( Alignment.Value ) );
}

internal sealed class ReadingPreferenceStore( string path )
{
    internal ReadingPreferences Current { get; private set; } = Load( path );

    private static ReadingPreferences Load( string path )
    {
        try
        {
            return File.Exists( path ) && JsonSerializer.Deserialize<ReadingPreferences>( File.ReadAllText( path ) ) is { Valid: true } value ? value : new();
        }
        catch ( Exception error ) when ( error is IOException or JsonException or UnauthorizedAccessException )
        {
            return new();
        }
    }

    internal void Choose( ReadingPreferences value )
    {
        if ( !value.Valid )
        {
            throw new ArgumentOutOfRangeException( nameof( value ) );
        }
        PreferenceFile.WriteJson( path, value );
        Current = value;
    }
}
