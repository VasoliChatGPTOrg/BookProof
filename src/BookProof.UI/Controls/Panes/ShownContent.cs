using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Fills a part of a panel only while it is shown. What is asked for while the part is hidden, behind another tab or in a closed panel,
/// waits until the reader opens it, and a newer request takes its place (#63).
/// </summary>
public sealed class ShownContent
{
    private readonly Control _content;
    private Action? _waiting;

    public ShownContent( Control content )
    {
        ArgumentNullException.ThrowIfNull( content );
        _content = content;
        content.AttachedToVisualTree += ( _, _ ) => Fill();
    }

    /// <summary>Runs <paramref name="fill"/> now or as soon as the part is shown.</summary>
    public void Show( Action fill )
    {
        _waiting = fill;
        Fill();
    }

    /// <summary>Drops the request that waits, because what it would show is gone.</summary>
    public void Forget() => _waiting = null;

    private void Fill()
    {
        if ( _waiting is not { } fill || !_content.IsAttachedToVisualTree() )
            return;
        _waiting = null;
        fill();
    }
}
