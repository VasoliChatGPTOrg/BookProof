namespace Vipl.BookProof.UI.Controls;

/// <summary>Persistent controls that display the selected paragraph and its effective formatting.</summary>
public interface IParagraphFields
{
    ComboBox Style { get; }
    TextBlock Selection { get; }
    TextBlock Tag { get; }
    TextBlock ParagraphStructure { get; }
    TextBox Css { get; }
    StackPanel Cascade { get; }
    IReadOnlyDictionary<string, TextBlock> Formatting { get; }
}
