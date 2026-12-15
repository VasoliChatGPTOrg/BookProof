namespace Vipl.BookProof.App.Shell;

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
