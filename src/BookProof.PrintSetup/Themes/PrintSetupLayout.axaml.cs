using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.PrintSetup.Themes;

/// <summary>The geometry of the print controls PrintSetup owns.</summary>
public sealed class PrintSetupLayout : Styles
{
    public PrintSetupLayout() => AvaloniaXamlLoader.Load( this );
}
