using Avalonia.Automation;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

/// <summary>What the popup of a folded ribbon group shows, for the checks with the keyboard in a window and with a finger in a single view (#709).</summary>
internal static class FoldedGroupPopup
{
    public static FlyoutPresenter? Of( Visual root, RibbonGroup group ) => root.GetVisualDescendants()
        .OfType<FlyoutPresenter>()
        .SingleOrDefault( popup => popup.GetVisualDescendants().OfType<Control>().Any( content => content.Classes.Contains( StudioClasses.RibbonContent ) && AutomationProperties.GetName( content ) == group.Label ) );

    /// <summary>The commands and fields, without the parts that a field or a split button consists of.</summary>
    public static Control[] Commands( FlyoutPresenter popup ) =>
        [ .. popup.GetVisualDescendants().OfType<Control>().Where( control => control is Button or SplitButton or ComboBox or NumericUpDown or TextBox or Slider && control.TemplatedParent is null ) ];
}
