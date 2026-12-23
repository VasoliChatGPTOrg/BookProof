namespace Vipl.BookProof.PortableStorage;

/// <summary>Reads content whose length its container has declared, such as an archive entry whose size was checked against a limit (#513).</summary>
public static class DeclaredContent
{
    /// <summary>
    /// Reads exactly <paramref name="length"/> bytes and requires the stream to end there. A limit that was checked against the declared
    /// length therefore holds for what is read, whatever the stream delivers.
    /// </summary>
    public static async Task<byte[]> ReadAsync( Stream stream, long length, string name, CancellationToken ct = default )
    {
        var content = GC.AllocateUninitializedArray<byte>( checked( ( int ) length ) );
        var read = await stream.ReadAtLeastAsync( content, content.Length, throwOnEndOfStream: false, ct ).ConfigureAwait( false );
        if ( read < content.Length || await stream.ReadAsync( new byte[ 1 ], ct ).ConfigureAwait( false ) > 0 )
        {
            throw new InvalidDataException( ErrorText.Format( StorageErrors.ArchiveEntryLengthDiffers, name ) );
        }

        return content;
    }
}
