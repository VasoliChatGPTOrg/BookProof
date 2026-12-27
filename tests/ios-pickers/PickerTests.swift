import XCTest

// Issue #575, acceptance 3 ("File open, save and export use the platform document pickers"). scripts/smoke-ios.cjs starts BookProof with the
// check of PackagedFiles.cs and reads its report. This test does only what simctl cannot: it taps in the pickers of the system.
final class PickerTests: XCTestCase {
    private let app = XCUIApplication(bundleIdentifier: "org.bookproof.app")

    func testAnswersThePickers() {
        continueAfterFailure = false
        app.activate()
        // The project first, then the exported EPUB. The picker names its button after what it does with the file.
        let confirm = app.buttons.matching(NSPredicate(format: "label IN {'Save', 'Move', 'Copy'}")).firstMatch
        tap(confirm, "save the project")
        tap(confirm, "save the exported EPUB")
        tap(exportedBook(), "open the exported EPUB")
        // A picker that only selects a file on the first tap has a button to open it.
        let open = app.buttons["Open"]
        if open.waitForExistence(timeout: 5) && open.isEnabled { open.tap() }
        // The script ends the application when its report is complete. Until then this test keeps it in the foreground.
        XCTAssertTrue(app.wait(for: .notRunning, timeout: 180), "The check of the files did not finish")
    }

    /// The picker can hide the extension and name only the file, and it can start in a folder other than the one of the export.
    private func exportedBook() -> XCUIElement {
        let book = app.cells.matching(NSPredicate(format: "label CONTAINS[c] 'epub' OR label BEGINSWITH[c] 'revision.edited'")).firstMatch
        if !book.waitForExistence(timeout: 30) {
            let recents = app.buttons["Recents"]
            if recents.exists && recents.isHittable { recents.tap() }
        }
        return book
    }

    private func tap(_ element: XCUIElement, _ purpose: String) {
        guard element.waitForExistence(timeout: 90) else {
            return XCTFail("The picker offered nothing to " + purpose + "\n" + app.debugDescription)
        }
        wait("isHittable == true", element)
        element.tap()
        // The next question must not find the button of this one.
        wait("exists == false", element)
    }

    private func wait(_ condition: String, _ element: XCUIElement) {
        let expectation = XCTNSPredicateExpectation(predicate: NSPredicate(format: condition), object: element)
        _ = XCTWaiter.wait(for: [expectation], timeout: 20)
    }
}
