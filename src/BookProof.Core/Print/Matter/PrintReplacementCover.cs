using System.Security;

namespace Vipl.BookProof.Core;

/// <summary>Why the replacement cover image a profile names cannot be printed.</summary>
public enum PrintCoverFileProblem
{
    /// <summary>The path is relative, so it would name a different file on every computer and in every working folder.</summary>
    NotAbsolute,

    /// <summary>No file is at the path.</summary>
    Missing,

    /// <summary>The file is larger than <see cref="PrintReplacementCover.MaximumBytes"/>.</summary>
    TooLarge,

    /// <summary>The file is no PNG, JPEG, GIF or WebP image.</summary>
    NotAnImage,

    /// <summary>The file exists but cannot be read, for example for lack of permission.</summary>
    Unreadable
}

/// <summary>
/// The replacement cover image a print profile names in <c>coverFile</c> (#593), read for one print.
/// <para>
/// Ownership: the image is an output asset of the profile, not a project or book asset. The profile, and with it the
/// project that carries the profile, keeps only the file's absolute path; the image is read from that file each time a
/// print is laid out and is copied neither into the project nor into the EPUB. The canonical EPUB is never changed by a
/// print, and a cover that belongs in the book is set with the Publishing editor's cover command, which is one undoable
/// edit of the book. A profile that names a file another computer does not have prints that book's own cover and says
/// why, so a shared profile or project never fails because the image is missing.
/// </para>
/// </summary>
public sealed record PrintReplacementCover( string Path, string MediaType, ImmutableArray<byte> Bytes )
{
    /// <summary>The largest replacement cover read: a full-page image at print resolution stays well below it.</summary>
    public const long MaximumBytes = 32L * 1024 * 1024;

    /// <summary>How much of a file the image signature check reads.</summary>
    private const int SignatureLength = 12;

    private const string DataScheme = "data:", Base64Marker = ";base64,";

    /// <summary>The image as a <c>data:</c> address, which the print's render context serves without touching a file system.</summary>
    public string DataAddress => DataScheme + MediaType + Base64Marker + Convert.ToBase64String( Bytes.AsSpan() );

    /// <summary>
    /// What would keep the file at <paramref name="path"/> from being printed, judged from its size and its first bytes
    /// only, or null when nothing would. The settings inspector asks this on every edit, so it never reads the whole file.
    /// </summary>
    public static PrintCoverFileProblem? Inspect( string path ) => Open( path, SignatureLength, out _ ) is { } problem ? problem : null;

    /// <summary>Reads the image at <paramref name="path"/> whole, or says why it cannot be printed.</summary>
    public static PrintReplacementCover? Load( string path, out PrintCoverFileProblem? problem )
    {
        problem = Open( path, int.MaxValue, out var bytes );
        if ( problem is not null )
            return null;
        return new( path, EpubFormat.MediaTypeFor( BinaryFormat.ImageExtension( bytes.AsSpan() )! ), bytes );
    }

    /// <summary>The localized explanation of a problem with the file at <paramref name="path"/>.</summary>
    public static string Message( PrintCoverFileProblem problem, string path ) => problem switch
    {
        PrintCoverFileProblem.NotAbsolute => ErrorText.Format( ErrorText.PrintCoverFileNotAbsolute, path ),
        PrintCoverFileProblem.Missing => ErrorText.Format( ErrorText.PrintCoverFileMissing, path ),
        PrintCoverFileProblem.TooLarge => ErrorText.Format( ErrorText.PrintCoverFileTooLarge, path, MaximumBytes / ( 1024 * 1024 ) ),
        PrintCoverFileProblem.NotAnImage => ErrorText.Format( ErrorText.PrintCoverFileNotAnImage, path ),
        _ => ErrorText.Format( ErrorText.PrintCoverFileUnreadable, path )
    };

    /// <summary>Checks the path and the size and reads at most <paramref name="length"/> bytes, which must be an image's.</summary>
    private static PrintCoverFileProblem? Open( string path, int length, out ImmutableArray<byte> bytes )
    {
        bytes = [];
        if ( !System.IO.Path.IsPathFullyQualified( path ) )
            return PrintCoverFileProblem.NotAbsolute;
        try
        {
            var file = new FileInfo( path );
            if ( !file.Exists )
                return PrintCoverFileProblem.Missing;
            if ( file.Length > MaximumBytes )
                return PrintCoverFileProblem.TooLarge;
            using var stream = file.OpenRead();
            var buffer = new byte[ Math.Min( file.Length, length ) ];
            stream.ReadExactly( buffer );
            bytes = [ .. buffer ];
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or SecurityException or NotSupportedException or ArgumentException )
        {
            return PrintCoverFileProblem.Unreadable;
        }

        return BinaryFormat.ImageExtension( bytes.AsSpan() ) is null ? PrintCoverFileProblem.NotAnImage : null;
    }
}
