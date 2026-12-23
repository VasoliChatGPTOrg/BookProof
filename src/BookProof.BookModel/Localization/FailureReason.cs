using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.BookModel.Localization;

/// <summary>
/// The reason of a failure in the interface language (#521). An exception of BookProof carries text of a catalog already. One of
/// .NET states its reason in English, in the same words on every system, so the English entries of this catalog are those
/// words: an entry recognizes the message, and its translation says it with the same path, line and position. A reason
/// that no entry recognizes is given as the system states it, after words that say so.
/// </summary>
public static partial class FailureReason
{
    private const string OwnAssemblies = "BookProof";

    /// <summary>A full disk as Unix (ENOSPC) and Windows (ERROR_DISK_FULL, ERROR_HANDLE_DISK_FULL) number it; Windows words it in its own language.</summary>
    private static readonly int[] DiskFullCodes = [ 28, unchecked( ( int ) 0x80070070 ), unchecked( ( int ) 0x80070027 ) ];

    /// <summary>The entries that quote .NET, the more specific ones first.</summary>
    private static readonly ImmutableArray<string> Quoted =
    [
        nameof( BookModelErrors.XmlTagMismatch ),
        nameof( BookModelErrors.XmlUnclosedElements ),
        nameof( BookModelErrors.XmlUnexpectedEnd ),
        nameof( BookModelErrors.XmlUnexpectedTokenOfTwo ),
        nameof( BookModelErrors.XmlUnexpectedToken ),
        nameof( BookModelErrors.XmlExpectedSpace ),
        nameof( BookModelErrors.XmlInvalidAttributeCharacter ),
        nameof( BookModelErrors.XmlInvalidCharacter ),
        nameof( BookModelErrors.XmlInvalidNameStart ),
        nameof( BookModelErrors.XmlInvalidNameCharacter ),
        nameof( BookModelErrors.XmlCharacterDataEnd ),
        nameof( BookModelErrors.XmlDuplicateAttribute ),
        nameof( BookModelErrors.XmlUndeclaredPrefix ),
        nameof( BookModelErrors.XmlUndeclaredEntity ),
        nameof( BookModelErrors.XmlInvalidEntityName ),
        nameof( BookModelErrors.XmlInvalidHexadecimalReference ),
        nameof( BookModelErrors.XmlInvalidDecimalReference ),
        nameof( BookModelErrors.XmlMultipleRoots ),
        nameof( BookModelErrors.XmlMissingRoot ),
        nameof( BookModelErrors.XmlInvalidRootData ),
        nameof( BookModelErrors.XmlUnexpectedEndTag ),
        nameof( BookModelErrors.XmlUnclosedLiteral ),
        nameof( BookModelErrors.XmlInvalidComment ),
        nameof( BookModelErrors.XmlDeclarationNotFirst ),
        nameof( BookModelErrors.XmlDtdRefused ),
        nameof( BookModelErrors.XmlInvalidEncoding ),
        nameof( BookModelErrors.XmlInvalidNamespace ),
        nameof( BookModelErrors.XmlInvalidVersion ),
        nameof( BookModelErrors.FileInUse ),
        nameof( BookModelErrors.FolderMissing ),
        nameof( BookModelErrors.AccessDenied ),
        nameof( BookModelErrors.FileExists ),
        nameof( BookModelErrors.PathTooLong ),
        nameof( BookModelErrors.ReadOnlyDisk ),
        nameof( BookModelErrors.StreamEnded ),
        nameof( BookModelErrors.ArchiveHeaderDamaged ),
        nameof( BookModelErrors.ArchiveDirectoryMissing ),
        nameof( BookModelErrors.ArchiveDirectoryDamaged ),
        nameof( BookModelErrors.ArchiveCountMismatch ),
        nameof( BookModelErrors.ArchiveOffsetInvalid ),
        nameof( BookModelErrors.ArchiveSplit ),
        nameof( BookModelErrors.ArchiveEncrypted ),
        nameof( BookModelErrors.ArchiveChecksumMismatch ),
        nameof( BookModelErrors.ArchiveCompressionUnsupported ),
        nameof( BookModelErrors.PatternInvalid ),
        nameof( BookModelErrors.PatternOpenGroup ),
        nameof( BookModelErrors.PatternClosedTwice ),
        nameof( BookModelErrors.PatternNothingToRepeat ),
        nameof( BookModelErrors.PatternNestedRepeat ),
        nameof( BookModelErrors.PatternOpenSet ),
        nameof( BookModelErrors.PatternReversedRange ),
        nameof( BookModelErrors.PatternClassInRange ),
        nameof( BookModelErrors.PatternReversedCount ),
        nameof( BookModelErrors.PatternCountTooLarge ),
        nameof( BookModelErrors.PatternEndsWithEscape ),
        nameof( BookModelErrors.PatternUnknownEscape ),
        nameof( BookModelErrors.PatternInvalidHexadecimal ),
        nameof( BookModelErrors.PatternUnknownProperty ),
        nameof( BookModelErrors.PatternUnknownGroupNumber ),
        nameof( BookModelErrors.PatternUnknownGroupName ),
        nameof( BookModelErrors.PatternInvalidGroupName ),
        nameof( BookModelErrors.PatternUnknownGroup ),
        nameof( BookModelErrors.PatternTimedOut )
    ];

    /// <summary>The entries whose last or first argument is a message of its own: a position after an XML error, a cause after a pattern.</summary>
    private static readonly Dictionary<string, int> Nested = new()
    {
        [ nameof( BookModelErrors.XmlPosition ) ] = 0,
        [ nameof( BookModelErrors.PatternInvalid ) ] = 2
    };

    private static readonly Lazy<ImmutableArray<( string Key, Regex Wording )>> Wordings = new( () => [ .. Quoted.Select( key => ( key, Wording( key ) ) ) ] );

    public static string Of( Exception error )
    {
        if ( error is BookOperationRefusedException || error.Source?.StartsWith( OwnAssemblies, StringComparison.Ordinal ) != false )
            return error.Message;
        return error switch
        {
            // What an exception states in a property is taken from there; its wording is read for the rest.
            FileNotFoundException { FileName.Length: > 0 } missing => ErrorText.Format( BookModelErrors.FileMissing, missing.FileName ),
            IOException when DiskFullCodes.Contains( error.HResult ) =>
                QuotedPath( error.Message ) is { } path ? ErrorText.Format( BookModelErrors.DiskFullForPath, path ) : BookModelErrors.DiskFull,
            XmlException { LineNumber: > 0 } xml => ErrorText.Format( BookModelErrors.XmlPosition, Translated( WithoutPosition( xml ) ), xml.LineNumber, xml.LinePosition ),
            DecoderFallbackException { BytesUnknown.Length: > 0 } bytes => ErrorText.Format( BookModelErrors.BytesNotReadable,
                string.Concat( bytes.BytesUnknown.Select( value => $"[{value:X2}]" ) ), bytes.Index ),
            _ => Translated( error.Message )
        };
    }

    private static string Translated( string message ) => TryTranslate( message, out var reason ) ? reason : ErrorText.Format( BookModelErrors.SystemReason, message );

    /// <summary>The message without the position that .NET adds at its end, which the exception states in its properties.</summary>
    private static string WithoutPosition( XmlException error )
    {
        var place = string.Format( CultureInfo.InvariantCulture, BookModelErrors.Resources.GetString( nameof( BookModelErrors.XmlPosition ), CultureInfo.InvariantCulture )!, "",
            error.LineNumber, error.LinePosition );
        return error.Message.EndsWith( place, StringComparison.Ordinal ) ? error.Message[ .. ^ place.Length ] : error.Message;
    }

    private static bool TryTranslate( string message, [ NotNullWhen( true ) ] out string? translated )
    {
        foreach ( var ( key, wording ) in Wordings.Value )
        {
            if ( wording.Match( message ) is not { Success: true } match )
                continue;
            object?[] arguments = [ .. match.Groups.Values.Skip( 1 ).Select( group => group.Value ) ];
            if ( Nested.TryGetValue( key, out var nested ) && TryTranslate( ( string ) arguments[ nested ]!, out var inner ) )
            {
                arguments[ nested ] = inner;
            }
            translated = ErrorText.Format( BookModelErrors.Resources.GetString( key, CultureInfo.CurrentUICulture )!, arguments );
            return true;
        }
        translated = null;
        return false;
    }

    [ GeneratedRegex( @"\{\d\}" ) ]
    private static partial Regex FormatItem();

    /// <summary>The English entry as an expression that matches its whole text with any arguments, which it returns in their order.</summary>
    private static Regex Wording( string key )
    {
        var english = BookModelErrors.Resources.GetString( key, CultureInfo.InvariantCulture )!;
        var expression = new StringBuilder( "^" );
        foreach ( var ( index, part ) in FormatItem().Split( english ).Index() )
        {
            expression.Append( index > 0 ? "(.*?)" : "" ).Append( Regex.Escape( part.Replace( "{{", "{", StringComparison.Ordinal ).Replace( "}}", "}", StringComparison.Ordinal ) ) );
        }
        return new( expression.Append( '$' ).ToString(), RegexOptions.CultureInvariant | RegexOptions.Singleline );
    }

    /// <summary>The path at the end of a message of the operating system, such as: No space left on device : '/book.epub'.</summary>
    private static string? QuotedPath( string message ) =>
        message.EndsWith( '\'' ) && message.IndexOf( '\'' ) is var start && start < message.Length - 1 ? message[ ( start + 1 ) .. ^ 1 ] : null;
}
