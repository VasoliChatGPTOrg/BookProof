using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Pages;
using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Workspaces.Edit;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private RibbonControlFactory RibbonRenderer => field ??= new( new RibbonControlHost( this ), _runtime.Ribbons );

    private sealed class RibbonControlHost( StudioWindow window ) : FeatureHost( window ), IRibbonControlHost
    {
        public IEnumerable<RibbonButton> Buttons( StudioCommandSurface surface ) => StudioCommandCatalog.On( surface )
            .Select( command => new RibbonButton( command.Id, command.Title, command.Icon!, RibbonCommandSize.Small ) );

        public Control Field( RibbonItem item ) => Window.CreateFeatureField( item );

        public Button Command( string id, string label, string? icon, bool checkable ) => Window.Cmd( id, label, icon, checkable: checkable );

        public Button Icon( RibbonButton button ) => Window.IconCommand( button.Id, button.Label, button.Icon, checkable: button.Checkable );

        public Button Named( string name, Button button ) => Window.Named( name, button );

        public Button Decorate( string id, Button button ) => Window.PrintRibbon.Decorate( id, button );

        public string? Help( string id ) => id == "accept" ? ReviewText.AcceptKeepsTheRevision : null;

        public string? Unavailable( string id ) => Window.CommandUnavailable( id );

        public ( bool Selected, bool Independent )? Choice( string id ) => Window.RibbonChoiceState( id ) is { } selected
            ? ( selected, IndependentChoice( id ) ) : null;

        public void Start( string id ) => Window.StartCommand( id );
    }

    private Button RibbonIconMenu( string label, string icon, params ( string Label, string Id )[] options ) => RibbonRenderer.RibbonIconMenu( label, icon, options );

    private Control CreateFeatureField( RibbonItem item ) => item switch
    {
        RibbonControl<EditRibbonField> edit => CreateEditField( edit.Placement ),
        RibbonControl<ValidationRibbonField> validation => CreateValidationField( validation.Placement ),
        RibbonControl<ProofingRibbonField> { Placement: ProofingRibbonField.Dictionaries } => ProofingDictionariesMenu(),
        RibbonControl<ProofingRibbonField> { Placement: ProofingRibbonField.IssueCount } => _proofingCounter,
        RibbonControl<ViewRibbonField> { Placement: ViewRibbonField.Appearance } => AppearanceGallery(),
        RibbonControl<ViewRibbonField> { Placement: ViewRibbonField.PanelToggles } => PanelToggleControls(),
        RibbonControl<PrintRibbonPlacement> print => PrintRibbon.Create( print.Placement ),
        RibbonField { Kind: RibbonFieldKind.ComparisonOptions } => CompareOptionsMenu(),
        RibbonField { Kind: RibbonFieldKind.ChangePosition } => ReviewActions.Position,
        RibbonField field => ReadingControls.CreateReadingField( field.Kind ),
        _ => throw new ArgumentOutOfRangeException( nameof( item ) )
    };
}
