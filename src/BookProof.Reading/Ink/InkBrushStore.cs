using System.Text.Json.Serialization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Reading;

[ JsonSerializable( typeof( InkBrushes ) ) ]
internal sealed partial class InkBrushJson : JsonSerializerContext;

/// <summary>The brushes of the drawing tools (#439). They belong to the reader and not to a book, so every book and window draws with the same ones.</summary>
public sealed class InkBrushStore( string path )
{
    private readonly PreferenceStore<InkBrushes> _store = new( path, new(), InkBrushJson.Default.InkBrushes, brushes => brushes.Valid );

    public InkBrushes Current => _store.Current;

    /// <summary>Saves the brushes; without a place to save them nothing changes and the answer is false.</summary>
    public bool Choose( InkBrushes brushes ) => _store.TryWrite( brushes );
}
