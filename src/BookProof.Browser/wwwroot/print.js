// Issue #418: prints a PDF with the browser's own viewer and print dialog. A page cannot list or choose printers itself.

const PDF_TYPE = 'application/pdf';
const FRAME_ID = 'bookproof-print';

// A viewer that has not loaded the PDF by then shows none in a frame, such as one that downloads PDFs instead.
const FRAME_TIMEOUT_MS = 10_000;

/**
 * Opens the print dialog for a PDF. A viewer that does not let this page print it, as in some browsers, shows it in a new tab, whose own
 * print button does. Answers false where the browser also refuses the tab.
 */
export async function printPdf(view, title) {
    // The bytes belong to the runtime's memory, which can move once this call has returned; slice copies them.
    const url = URL.createObjectURL(new Blob([view.slice()], { type: PDF_TYPE }));

    // The dialog reads the PDF as long as it is open, so the previous one goes only when the next is printed.
    const previous = document.getElementById(FRAME_ID);
    if (previous) {
        URL.revokeObjectURL(previous.dataset.pdf);
        previous.remove();
    }

    const frame = document.createElement('iframe');
    frame.id = FRAME_ID;
    frame.title = title;
    frame.dataset.pdf = url;
    frame.setAttribute('aria-hidden', 'true');
    frame.tabIndex = -1;
    // A frame that is not displayed at all prints an empty page.
    frame.style.cssText = 'position:fixed;right:0;bottom:0;width:1px;height:1px;border:0;opacity:0;pointer-events:none';

    if (navigator.pdfViewerEnabled !== false && await loaded(frame, url)) {
        try {
            frame.contentWindow.focus();
            frame.contentWindow.print();
            return true;
        } catch {
            // The viewer has an origin of its own; the tab below is where it prints.
        }
    }

    return globalThis.open(url, '_blank') !== null;
}

function loaded(frame, url) {
    return new Promise(resolve => {
        const late = setTimeout(() => resolve(false), FRAME_TIMEOUT_MS);
        frame.addEventListener('load', () => {
            clearTimeout(late);
            resolve(true);
        }, { once: true });
        frame.src = url;
        document.body.append(frame);
    });
}
