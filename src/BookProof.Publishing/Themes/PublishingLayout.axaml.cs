using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.Publishing.Themes;

/// <summary>Dimensions for the publication panel and dashboard.</summary>
public sealed class PublishingLayout : Styles
{
    public PublishingLayout() => AvaloniaXamlLoader.Load( this );
}
