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
        // #691, 2741. The compact save sheet starts one level above the folder
        // that Open restores. Choose that folder explicitly before confirming.
        if confirm.waitForExistence(timeout: 90) && app.frame.width < 600 {
            let destination = app.cells.matching(NSPredicate(format: "label BEGINSWITH 'BookProof'")).firstMatch
            if destination.waitForExistence(timeout: 10) && destination.isHittable {
                destination.tap()
                XCTAssertTrue(wait("exists == false", destination), "The BookProof folder did not open")
            }
        }
        tap(confirm, "save the exported EPUB")
        let book = exportedBook()
        tap(book, "open the exported EPUB", dismisses: false)
        // A picker that only selects a file on the first tap has a button to open it.
        let open = app.buttons["Open"]
        if open.waitForExistence(timeout: 5) && open.isEnabled && open.isHittable { open.tap() }
        XCTAssertTrue(wait("exists == false", book), "The exported EPUB remained in the picker")
        // The script ends the application when its report is complete. Until then this test keeps it in the foreground.
        XCTAssertTrue(app.wait(for: .notRunning, timeout: 180), "The check of the files did not finish")
    }

    // #575, #691. In Checks 2739 Save used On My iPhone but Open started inside
    // its empty BookProof folder and Recents contained no entries. Files can hide .epub.
    private func exportedBook() -> XCUIElement {
        let name = NSPredicate(format: "label BEGINSWITH[c] 'revision.edited'")
        let book = app.descendants(matching: .any).matching(name).firstMatch
        if ready(book) { return book }

        let folder = app.navigationBars.buttons.matching(NSPredicate(format: "label BEGINSWITH 'BookProof,'")).firstMatch
        let back = app.buttons["DOC.navBarButton.backInHistory"]
        if folder.exists && back.exists && back.isHittable && back.isEnabled {
            back.tap()
            if ready(book) { return book }
        }

        // #691, 2739 iPad. Back can land in Recents. On a phone Browse exposes the same locations.
        let browse = app.buttons["Browse"]
        let local = app.cells.matching(NSPredicate(format: "label IN {'On My iPad', 'On My iPhone'}")).firstMatch
        // #691, 2741 iPhone. The first tap restores the last directory. Tapping
        // the selected Browse tab again goes to Locations.
        if browse.exists && browse.isHittable {
            if !browse.isSelected { browse.tap() }
            if !local.waitForExistence(timeout: 5) && browse.isHittable { browse.tap() }
        }
        if local.waitForExistence(timeout: 5) && local.isHittable {
            local.tap()
            if ready(book) { return book }
        }

        let recents = app.buttons["Recents"]
        if recents.exists && recents.isHittable { recents.tap() }
        return book
    }

    // #675, Checks 2971. The outgoing Save sheet can briefly expose a zero-byte
    // revision.edited before Open settles in an empty folder. Keep looking in
    // other locations unless Files actually offers the item for interaction.
    private func ready(_ element: XCUIElement) -> Bool {
        wait("exists == true AND isHittable == true", element, timeout: 15)
    }

    private func tap(_ element: XCUIElement, _ purpose: String, dismisses: Bool = true) {
        guard element.waitForExistence(timeout: 90) else {
            return XCTFail("The picker offered nothing to " + purpose + "\n" + app.debugDescription)
        }
        guard wait("exists == true AND isHittable == true", element) else {
            return XCTFail("The picker would not let us " + purpose + "\n" + app.debugDescription)
        }
        element.tap()
        // The next question must not find the button of this one.
        if dismisses {
            XCTAssertTrue(wait("exists == false", element), "The picker did not dismiss after asking to " + purpose)
        }
    }

    private func wait(_ condition: String, _ element: XCUIElement, timeout: TimeInterval = 20) -> Bool {
        let expectation = XCTNSPredicateExpectation(predicate: NSPredicate(format: condition), object: element)
        return XCTWaiter.wait(for: [expectation], timeout: timeout) == .completed
    }
}
