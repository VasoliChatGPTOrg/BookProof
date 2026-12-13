using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Vipl.BookProof.App.Infrastructure;

/// <summary>The preference store policy shared by every store, and stores for single enum choices.</summary>
internal static class PreferenceStore
{
    /// <summary>A store for one enum choice, which holds only defined members.</summary>
    internal static PreferenceStore<TChoice> Choice<TChoice>( string path, TChoice fallback, JsonTypeInfo<TChoice> typeInfo ) where TChoice : struct, Enum =>
        new( path, fallback, typeInfo, Enum.IsDefined );

    /// <summary>
    /// The failures that make a preference file read as its fallback or leave a write undone: an unreadable or locked file,
    /// damaged JSON, a denied directory and a path the platform rejects. Anything else is a defect and propagates.
    /// </summary>
    internal static bool IsUnavailable( Exception error ) => error is IOException or JsonException or UnauthorizedAccessException or NotSupportedException;
}

/// <summary>
/// One small JSON preference file and the value it holds. Reading is best effort: a missing file, a failure that
/// <see cref="PreferenceStore.IsUnavailable"/> names, or a stored value the store does not accept reads as the fallback,
/// so a preference never prevents startup. A write replaces the file atomically and then holds the written value. Every
/// store owns its gate, so stores at different paths never wait for each other, and constructing a store reads nothing:
/// the first load runs off the calling thread.
/// </summary>
internal sealed class PreferenceStore<T> where T : notnull
{
    private sealed record Held( T Value );

    private readonly T _fallback;
    private readonly Func<T, bool> _accepts;
    private readonly Func<T, T> _normalize;
    private readonly JsonTypeInfo<T> _typeInfo;
    private readonly JsonSerializerOptions _readOptions;
    private readonly Lock _gate = new();
    private Task<T>? _firstLoad;
    private Held? _held;

    /// <param name="path">The preference file.</param>
    /// <param name="fallback">The value held while the file is missing, unreadable or refused.</param>
    /// <param name="typeInfo">The generated metadata the file is written with (<see cref="PreferenceJson"/>).</param>
    /// <param name="accepts">Whether a stored value may be held; a refused value reads as the fallback.</param>
    /// <param name="normalize">Removes unusable parts of an accepted stored value.</param>
    /// <param name="readOptions">
    /// How the file is read, resolving the same types as <paramref name="typeInfo"/>; by default a stored value that breaks
    /// the nullable annotations of its type is damaged and reads as the fallback (<see cref="SavedEntries"/>).
    /// </param>
    internal PreferenceStore( string path, T fallback, JsonTypeInfo<T> typeInfo, Func<T, bool>? accepts = null, Func<T, T>? normalize = null, JsonSerializerOptions? readOptions = null )
    {
        FilePath = path;
        _fallback = fallback;
        _accepts = accepts ?? ( _ => true );
        _normalize = normalize ?? ( value => value );
        _typeInfo = typeInfo;
        _readOptions = readOptions ?? SavedEntries.Annotated( typeInfo.Options );
    }

    internal string FilePath { get; }

    /// <summary>
    /// The value last read or written. Until one is held this waits for the first load, which runs off the calling thread,
    /// so a caller on the UI thread never reads the file itself.
    /// </summary>
    internal T Current => Volatile.Read( ref _held ) is { } held ? held.Value : AwaitFirstLoad();

    /// <summary>Starts the first load off the calling thread unless it has started; returns that load.</summary>
    internal Task<T> StartLoading()
    {
        lock ( _gate )
        {
            return _firstLoad ??= Task.Run( Read );
        }
    }

    /// <summary>Reads the file again, best effort, and holds what it found.</summary>
    internal T Read() => Exclusive( ReadFile );

    /// <summary>Reads the file again off the calling thread, best effort, and holds what it found.</summary>
    internal Task<T> ReadAsync( CancellationToken ct ) => ExclusiveAsync( ReadFile, ct );

    /// <summary>Replaces the file with <paramref name="value"/> and holds it; throws when the file cannot be written.</summary>
    internal void Write( T value ) => Exclusive( () => WriteFile( value ) );

    /// <summary>Replaces the file with <paramref name="value"/> and holds it; returns false and keeps the held value when it cannot.</summary>
    internal bool TryWrite( T value )
    {
        try
        {
            Write( value );
            return true;
        }
        catch ( Exception error ) when ( PreferenceStore.IsUnavailable( error ) )
        {
            return false;
        }
    }

    /// <summary>
    /// Under the cross-process edit lock, reads the file best effort, passes its value to <paramref name="change"/>, which may
    /// refuse by throwing, and replaces the file with the result, which it holds and returns.
    /// </summary>
    internal T Update( Func<T, T> change ) => Exclusive( () => UpdateFile( change, CancellationToken.None ) );

    /// <summary>Runs <see cref="Update"/> off the calling thread; cancellation before the write leaves the file unchanged.</summary>
    internal Task<T> UpdateAsync( Func<T, T> change, CancellationToken ct ) => ExclusiveAsync( () => UpdateFile( change, ct ), ct );

    /// <summary>A browser has no other thread to wait for, so there the first use reads on its own thread.</summary>
    private T AwaitFirstLoad() => OperatingSystem.IsBrowser() ? Read() : StartLoading().GetAwaiter().GetResult();

    private TResult Exclusive<TResult>( Func<TResult> work )
    {
        lock ( _gate )
        {
            return work();
        }
    }

    private Task<TResult> ExclusiveAsync<TResult>( Func<TResult> work, CancellationToken ct ) => Task.Run( () => Exclusive( work ), ct );

    private T UpdateFile( Func<T, T> change, CancellationToken ct )
    {
        using var edit = PreferenceFile.LockForUpdate( FilePath );
        var updated = change( ReadFile() );
        ct.ThrowIfCancellationRequested();
        return WriteFile( updated );
    }

    /// <summary>
    /// Merge with the latest readable value under the edit lock. A missing file starts with the fallback.
    /// An unreadable file or a change that returns null leaves the file untouched.
    /// </summary>
    internal bool TryUpdate( Func<T, T?> change ) => Exclusive( () =>
    {
        try
        {
            using var edit = PreferenceFile.LockForUpdate( FilePath );
            if ( change( Hold( ReadForEdit() ) ) is not { } updated )
                return false;
            WriteFile( updated );
            return true;
        }
        catch ( Exception error ) when ( PreferenceStore.IsUnavailable( error ) )
        {
            return false;
        }
    } );

    private T ReadFile() => Hold( ReadStored() );

    private T ReadStored()
    {
        try
        {
            return File.Exists( FilePath ) ? ReadExisting() : _fallback;
        }
        catch ( Exception error ) when ( PreferenceStore.IsUnavailable( error ) )
        {
            return _fallback;
        }
    }

    private T ReadForEdit()
    {
        try
        {
            return ReadExisting();
        }
        catch ( FileNotFoundException )
        {
            return _fallback;
        }
    }

    private T ReadExisting() =>
        JsonSerializer.Deserialize( File.ReadAllText( FilePath ), _readOptions.GetTypeInfo<T>() ) is { } stored && _accepts( stored )
            ? _normalize( stored ) : throw new JsonException();

    private T WriteFile( T value )
    {
        PreferenceFile.WriteJson( FilePath, value, _typeInfo );
        return Hold( value );
    }

    private T Hold( T value )
    {
        Volatile.Write( ref _held, new Held( value ) );
        return value;
    }
}
