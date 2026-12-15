using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Proofing.Themes;

/// <summary>The geometry of the proofing issues panel Proofing owns.</summary>
public sealed class ProofingLayout : Styles
{
    public ProofingLayout() => AvaloniaXamlLoader.Load( this );
}
