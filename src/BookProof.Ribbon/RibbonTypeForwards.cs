using System.Runtime.CompilerServices;
using Vipl.BookProof.Ribbon;

// Keep binaries compiled against the original presentation contracts loadable after the split (#647).
[ assembly: TypeForwardedTo( typeof( RibbonPage ) ) ]
[ assembly: TypeForwardedTo( typeof( ContextRibbonTab ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonSection ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonGroupContent ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonItem ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonButton ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonColumn ) ) ]
[ assembly: TypeForwardedTo( typeof( RibbonRow ) ) ]
[ assembly: TypeForwardedTo( typeof( SearchCategory ) ) ]
[ assembly: TypeForwardedTo( typeof( PlaceMatch ) ) ]
[ assembly: TypeForwardedTo( typeof( FindScope ) ) ]
[ assembly: TypeForwardedTo( typeof( SearchRequest ) ) ]
[ assembly: TypeForwardedTo( typeof( FindPlaces ) ) ]
[ assembly: TypeForwardedTo( typeof( PlaceSearchProvider ) ) ]
[ assembly: TypeForwardedTo( typeof( PanelDefinition ) ) ]
[ assembly: TypeForwardedTo( typeof( PanelPlacement ) ) ]
[ assembly: TypeForwardedTo( typeof( ApplicationMenuSection ) ) ]
[ assembly: TypeForwardedTo( typeof( MenuPlacement ) ) ]
