using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.PrintSetup.Themes;

/// <summary>The geometry and the colors of the print controls and the print preview PrintSetup owns.</summary>
public sealed class PrintSetupLayout : Styles
{
    public PrintSetupLayout() => AvaloniaXamlLoader.Load( this );
}
