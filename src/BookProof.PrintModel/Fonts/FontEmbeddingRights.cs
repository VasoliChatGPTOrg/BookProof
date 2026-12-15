using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The embedding rights a font's license states in the <c>fsType</c> field of its OS/2 table (#592), as the print reads
/// them before it puts the font into a PDF. A PDF from this engine always embeds subsets of the outlines it draws with,
/// so a font may be embedded only where its license permits embedding at all, permits subsetting and does not ask for
/// bitmaps alone.
/// <list type="bullet">
/// <item>Bits 0 to 3 are the usage permission: none set is installable embedding, <c>0x0002</c> restricted license
/// embedding (no embedding), <c>0x0004</c> preview and print and <c>0x0008</c> editable embedding, both of which allow a
/// PDF. A font that sets more than one is read by the least restrictive, as the OpenType specification asks.</item>
/// <item>Bit 8 (<c>0x0100</c>) forbids subsetting; bit 9 (<c>0x0200</c>) permits bitmap embedding only.</item>
/// </list>
/// </summary>
/// <param name="FsType">The field as the font states it.</param>
public readonly record struct FontEmbeddingRights( ushort FsType )
{
    public const ushort RestrictedLicense = 0x0002, PreviewAndPrint = 0x0004, Editable = 0x0008, NoSubsetting = 0x0100, BitmapOnly = 0x0200;

    private const uint TrueTypeVersion = 0x0001_0000, OpenTypeTag = 0x4F54_544F, AppleTrueTypeTag = 0x7472_7565, CollectionTag = 0x7474_6366;
    private const uint WoffTag = 0x774F_4646, Woff2Tag = 0x774F_4632, Os2Tag = 0x4F53_2F32;

    /// <summary>The places of the OS/2, glyf and loca tables in WOFF2's table of known tags; glyf and loca are transformed at version 0, any other table at any other version.</summary>
    private const int Woff2Os2Index = 6, Woff2GlyfIndex = 10, Woff2LocaIndex = 11;

    /// <summary>The bits of a WOFF2 table's flags that index the known tags, and the index that says an arbitrary tag follows instead.</summary>
    private const int Woff2TagIndexMask = 0x3F, Woff2ArbitraryTag = 63, Woff2TransformShift = 6;

    private const int SfntDirectoryOffset = 12, SfntRecordLength = 16, WoffHeaderLength = 44, WoffRecordLength = 20, Woff2HeaderLength = 48, FsTypeOffset = 8;

    /// <summary>The largest decompressed table data of a WOFF2 font read for its rights; a larger font is reported as unreadable.</summary>
    private const int MaximumWoff2Length = 64 * 1024 * 1024;

    /// <summary>Whether the license permits embedding of any kind.</summary>
    public bool PermitsEmbedding => ( FsType & ( PreviewAndPrint | Editable ) ) != 0 || ( FsType & RestrictedLicense ) == 0;

    /// <summary>Whether the license permits embedding a subset of the font.</summary>
    public bool PermitsSubsetting => ( FsType & NoSubsetting ) == 0;

    /// <summary>Whether the license permits embedding the outlines, not only bitmaps.</summary>
    public bool PermitsOutlines => ( FsType & BitmapOnly ) == 0;

    /// <summary>Whether the license permits what this engine does with a font it prints with: embed a subset of its outlines.</summary>
    public bool PermitsPdfSubsetEmbedding => PermitsEmbedding && PermitsSubsetting && PermitsOutlines;

    /// <summary>The field as a person reads it in a message.</summary>
    public override string ToString() => "0x" + FsType.ToString( "X4", CultureInfo.InvariantCulture );

    /// <summary>Whether the bytes start as a font file this reader knows: TrueType, OpenType, a collection, WOFF or WOFF2.</summary>
    public static bool IsFontData( ReadOnlySpan<byte> data ) => data.Length >= 4 && BinaryPrimitives.ReadUInt32BigEndian( data ) is TrueTypeVersion or OpenTypeTag or AppleTrueTypeTag
        or CollectionTag or WoffTag or Woff2Tag;

    /// <summary>
    /// The rights of a font file, of the first face of a collection; null where the bytes are no font this reader knows,
    /// the font has no OS/2 table or the table is too short to hold the field, so that unknown rights are never read as granted.
    /// </summary>
    public static FontEmbeddingRights? Read( ReadOnlySpan<byte> data )
    {
        if ( !IsFontData( data ) )
            return null;
        try
        {
            return BinaryPrimitives.ReadUInt32BigEndian( data ) switch
            {
                WoffTag => FromWoff( data ),
                Woff2Tag => FromWoff2( data ),
                CollectionTag => data.Length >= 16 ? FromSfnt( data, checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( data[ 12 .. ] ) ) ) : null,
                _ => FromSfnt( data, 0 )
            };
        }
        catch ( Exception exception ) when ( exception is ArgumentOutOfRangeException or IndexOutOfRangeException or OverflowException or InvalidDataException or IOException )
        {
            return null;
        }
    }

    private static FontEmbeddingRights? FromSfnt( ReadOnlySpan<byte> data, int face )
    {
        var tables = BinaryPrimitives.ReadUInt16BigEndian( data[ ( face + 4 ) .. ] );
        for ( var index = 0; index < tables; index ++ )
        {
            var record = data.Slice( face + SfntDirectoryOffset + index * SfntRecordLength, SfntRecordLength );
            if ( BinaryPrimitives.ReadUInt32BigEndian( record ) != Os2Tag )
                continue;
            var offset = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 8 .. ] ) );
            var length = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 12 .. ] ) );
            return FromOs2( data.Slice( offset, length ) );
        }

        return null;
    }

    private static FontEmbeddingRights? FromWoff( ReadOnlySpan<byte> data )
    {
        var tables = BinaryPrimitives.ReadUInt16BigEndian( data[ 12 .. ] );
        for ( var index = 0; index < tables; index ++ )
        {
            var record = data.Slice( WoffHeaderLength + index * WoffRecordLength, WoffRecordLength );
            if ( BinaryPrimitives.ReadUInt32BigEndian( record ) != Os2Tag )
                continue;
            var offset = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 4 .. ] ) );
            var compressed = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 8 .. ] ) );
            var original = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 12 .. ] ) );
            var stored = data.Slice( offset, compressed );
            if ( compressed >= original )
                return FromOs2( stored );
            using var inflated = new ZLibStream( new MemoryStream( [ .. stored ] ), CompressionMode.Decompress );
            var table = new byte[ original ];
            inflated.ReadExactly( table );
            return FromOs2( table );
        }

        return null;
    }

    /// <summary>The OS/2 table of a WOFF2 font: the tables follow one another without padding in one Brotli stream, in the order of the directory.</summary>
    private static FontEmbeddingRights? FromWoff2( ReadOnlySpan<byte> data )
    {
        var tables = BinaryPrimitives.ReadUInt16BigEndian( data[ 12 .. ] );
        var compressedLength = checked( ( int ) BinaryPrimitives.ReadUInt32BigEndian( data[ 20 .. ] ) );
        if ( BinaryPrimitives.ReadUInt32BigEndian( data[ 4 .. ] ) == CollectionTag )
            return null;
        var position = Woff2HeaderLength;
        var start = - 1;
        var length = 0;
        var streamOffset = 0;
        for ( var index = 0; index < tables; index ++ )
        {
            var flags = data[ position ++ ];
            var known = flags & Woff2TagIndexMask;
            if ( known == Woff2ArbitraryTag )
            {
                position += 4;
            }

            var originalLength = ReadBase128( data, ref position );
            var version = flags >> Woff2TransformShift;
            var transformed = known is Woff2GlyfIndex or Woff2LocaIndex ? version == 0 : version != 0;
            var storedLength = transformed ? ReadBase128( data, ref position ) : originalLength;
            if ( known == Woff2Os2Index )
            {
                start = streamOffset;
                length = storedLength;
            }

            streamOffset = checked( streamOffset + storedLength );
        }

        if ( start < 0 || streamOffset > MaximumWoff2Length )
            return null;
        var decompressed = new byte[ streamOffset ];
        if ( !BrotliDecoder.TryDecompress( data.Slice( position, compressedLength ), decompressed, out var written ) || written < start + length )
            return null;
        return FromOs2( decompressed.AsSpan( start, length ) );
    }

    /// <summary>A WOFF2 UIntBase128: at most five bytes of seven bits each, the high bit saying another follows.</summary>
    private static int ReadBase128( ReadOnlySpan<byte> data, ref int position )
    {
        uint value = 0;
        for ( var index = 0; index < 5; index ++ )
        {
            var part = data[ position ++ ];
            value = checked( ( value << 7 ) | ( uint ) ( part & 0x7F ) );
            if ( ( part & 0x80 ) == 0 )
                return checked( ( int ) value );
        }

        throw new InvalidDataException();
    }

    private static FontEmbeddingRights? FromOs2( ReadOnlySpan<byte> table ) => table.Length >= FsTypeOffset + 2 ? new( BinaryPrimitives.ReadUInt16BigEndian( table[ FsTypeOffset .. ] ) ) : null;
}
