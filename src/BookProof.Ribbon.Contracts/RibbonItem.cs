using System.Collections.Immutable;

namespace Vipl.BookProof.Ribbon;

/// <summary>Resolve titles and group content in the current language when the host creates a ribbon.</summary>
public record RibbonPage( StudioRibbonTab Tab, int Order, Func<string> Title );

/// <summary>Supplies the inspector with the model of the selected page without a second tab-to-model map.</summary>
public sealed record RibbonPage<TModel>( StudioRibbonTab Tab, int Order, Func<string> Title, TModel Model ) : RibbonPage( Tab, Order, Title );

public sealed record ContextRibbonTab( StudioRibbonTab Tab, int Order, Func<string> Title );

public sealed record RibbonSection( StudioRibbonTab Tab, string Id, int Order, Func<RibbonGroupContent> Create );

/// <summary>Priority controls fitting on narrow screens. It is independent of the section's placement order.</summary>
public sealed record RibbonGroupContent( string Caption, int Priority, params ImmutableArray<RibbonItem> Items );

/// <summary>Features supply presentation and command identities. The editor owns the controls and handlers.</summary>
public abstract record RibbonItem
{
    private protected RibbonItem()
    {
    }
}

public sealed record RibbonButton( string Id, string Label, string Icon, RibbonCommandSize Size, bool Checkable = false, bool Primary = false ) : RibbonItem
{
    /// <summary>What the command is called wherever it stands, when the caption beside its icon is only the short form of that name.</summary>
    public string? Name { get; init; }
}

public sealed record RibbonColumn( params ImmutableArray<RibbonItem> Items ) : RibbonItem;

public sealed record RibbonRow( params ImmutableArray<RibbonItem> Items ) : RibbonItem;

public sealed record RibbonCheckBox( string Id, string Label ) : RibbonItem;

/// <summary>The host resolves choice availability and selection through its command router when the menu opens.</summary>
public sealed record RibbonChoiceMenu( string Label, string Icon, params ImmutableArray<( string Label, string Id )> Choices ) : RibbonItem
{
    public bool ShowLabel { get; init; } = true;

    public string? ControlName { get; init; }
}

/// <summary>
/// One value out of a list, which shows the value in use when it is closed. The feature lists the values anew each time, because they can change
/// while the window is open, and the host's command router knows the chosen one (#440).
/// </summary>
public sealed record RibbonValueList( string Label, Func<IEnumerable<( string Label, string Id )>> ReadValues ) : RibbonItem;

/// <summary>The main action and the menu choices can route to different commands.</summary>
public sealed record RibbonSplitButton( string Id, string Label, string Icon, params ImmutableArray<( string Label, string Id )> Choices ) : RibbonItem
{
    /// <summary>What the main action is called in its own menu and elsewhere, when the caption is only the short form of that name.</summary>
    public string? Name { get; init; }
}

/// <summary>Retain a domain placement when the host binds live fields, command state and accessible descriptions.</summary>
public sealed record RibbonControl<TPlacement>( TPlacement Placement ) : RibbonItem;

/// <summary>The host binds each field to the current window's state and preferences.</summary>
public sealed record RibbonField( RibbonFieldKind Kind ) : RibbonItem;

public enum RibbonFieldKind
{
    ReadingContents, ReadingGallery, ReadingFont, ReadingScale, ReadingLeading, ReadingWidth, ReadingColumns,
    AnnotationColors, AnnotationMarginSide, AnnotationMarginWidth,
    InkColors, InkWidth,
    ComparisonOptions, ChangePosition
}
