namespace Vipl.BookProof.WorkspaceModel;

public sealed record SourceLineFormat( int Width = 100, int Indentation = 2, bool Tabs = false, bool Reflow = true )
{
    public const int MinimumWidth = 40;
    public const int MaximumWidth = 300;

    public SourceLineFormat Normalize() => this with
    {
        Width = Math.Clamp( Width, MinimumWidth, MaximumWidth ),
        Indentation = DocumentViewState.NormalizeIndentation( Indentation )
    };
}
