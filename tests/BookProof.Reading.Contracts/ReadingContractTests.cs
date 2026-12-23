using Xunit;

namespace Vipl.BookProof.Reading.Contracts;

public sealed class ReadingContractTests
{
    // #671 and #672: use the generated static composition, including its real scoped registrations.
    [ Fact( DisplayName = "The Reading edition opens a book, finds rendered text and bookmarks it without an editor" ) ]
    public Task ReadAsync() => ReadingContractSuite.ReadAsync();

    // #650 and #671. Run the archive compatibility check inside the reduced and trimmed product as well.
    [ Fact( DisplayName = "Adding a bookmark in Reading preserves an absent workspace and newer project attachments" ) ]
    public Task RoundTripAsync() => ReadingContractSuite.RoundTripAsync();

    // #660 and #684. Note navigation is available even when the note and block editors are omitted.
    [ Fact( DisplayName = "Reading follows an endnote in another chapter without an editing package" ) ]
    public Task FollowNoteAsync() => ReadingContractSuite.FollowNoteAsync();

    // #435, #655 and #671. A trimmed reader needs only the command router and the book to follow repeated page labels.
    [ Fact( DisplayName = "Reading follows printed pages across chapters without an editor" ) ]
    public Task FollowPageAsync() => ReadingContractSuite.FollowPageAsync();

    // #671: hiding a workspace does not remove its assemblies or the native libraries delivered with it.
    [ Fact( DisplayName = "The reader output omits authoring, review, print and PDF implementations" ) ]
    public Task CheckOutput() => ReadingContractSuite.CheckOutput();

    // #672 ("Prove EPUB-only Reader contains no unused editor/print/PDF native payload"). The check of the assemblies names what must be absent. This one
    // names what may be present, so a native library that a new dependency brings along cannot pass unnoticed.
    [ Fact( DisplayName = "The reader output delivers no native library beside the runtime and the ones that shape and draw text" ) ]
    public Task CheckNativeLibraries() => ReadingContractSuite.CheckNativeLibraries();

    // #672 ("native/runtime asset closure and localization/fonts/licenses"). The fonts are resources of BookProof.UI and have to survive trimming.
    [ Fact( DisplayName = "The reader opens each bundled font from its own resources" ) ]
    public Task CheckFonts() => ReadingContractSuite.CheckFonts();

    // #672 and #521. Loading the actual satellite assemblies must work after trimming, with no Full application catalog.
    [ Fact( DisplayName = "Reading and shared controls keep both Serbian scripts" ) ]
    public Task CheckTranslations() => ReadingContractSuite.CheckTranslations();
}
