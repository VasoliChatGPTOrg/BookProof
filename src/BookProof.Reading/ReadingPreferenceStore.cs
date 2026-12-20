using System.Text.Json.Serialization;
using Vipl.BookProof.DocumentSurfaces;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Reading;

[ JsonSerializable( typeof( ReadingPreferences ) ) ]
internal sealed partial class ReadingPreferenceJson : JsonSerializerContext;

public sealed class ReadingPreferenceStore( string path )
{
    private readonly PreferenceStore<ReadingPreferences> _store = new( path, new(), ReadingPreferenceJson.Default.ReadingPreferences, preferences => preferences.Valid );

    public ReadingPreferences Current => _store.Current;

    public Task StartLoading() => _store.StartLoading();

    public Task ChooseAsync( ReadingPreferences value, Func<Task> reflow )
    {
        Choose( value );
        return reflow();
    }

    public void Choose( ReadingPreferences value )
    {
        if ( !value.Valid )
        {
            throw new ArgumentOutOfRangeException( nameof( value ) );
        }
        _store.Write( value );
    }
}
