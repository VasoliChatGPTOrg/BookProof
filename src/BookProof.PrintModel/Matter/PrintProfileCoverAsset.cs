namespace Vipl.BookProof.PrintModel;

/// <summary>An image carried by a print profile. Its name is a label and is never used as a path.</summary>
public sealed record PrintProfileCoverAsset
{
    // Leaves room for the base64 encoding and profile settings within the standalone import limit.
    public const int MaximumBytes = 1024 * 1024;

    private const int MaximumNameLength = 255;

    private PrintProfileCoverAsset( string name, string mediaType, ImmutableArray<byte> bytes )
    {
        Name = name;
        MediaType = mediaType;
        Bytes = bytes;
    }

    public string Name { get; }

    public string MediaType { get; }

    public ImmutableArray<byte> Bytes { get; }

    internal ImmutableDictionary<string, string> UnknownFields { get; init; } = PrintProfiles.NoUnknownFields;

    internal static PrintProfileCoverAsset? Read( string? name, ImmutableArray<byte> bytes )
    {
        if ( name is not { Length: > 0 and <= MaximumNameLength } || string.IsNullOrWhiteSpace( name ) ||
            name is "." or ".." || name.IndexOfAny( [ '/', '\\', ':' ] ) >= 0 || name.Any( char.IsControl ) ||
            bytes.IsDefaultOrEmpty || bytes.Length > MaximumBytes || BinaryFormat.ImageExtension( bytes.AsSpan() ) is not { } extension )
            return null;

        return new( name, EpubFormat.MediaTypeFor( extension ), bytes );
    }

    public bool Equals( PrintProfileCoverAsset? other ) => other is not null && Name == other.Name && MediaType == other.MediaType &&
        Bytes.AsSpan().SequenceEqual( other.Bytes.AsSpan() ) && PrintProfiles.SameEntries( UnknownFields, other.UnknownFields );

    public override int GetHashCode() => HashCode.Combine( Name, MediaType, Bytes.Length, UnknownFields.Count );
}
