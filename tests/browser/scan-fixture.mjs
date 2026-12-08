// Writes a synthetic scanned book as a PDF: every page is its own grayscale image with lines of dark word blocks and
// scanner grain, under an invisible text layer as OCR software adds it. The browser checks open it to measure what a
// large scan costs in the tab (issue #572, criterion 4).
import { deflateSync } from 'node:zlib';

const A4_POINTS = { width: 595, height: 842 };
const POINTS_PER_INCH = 72;
const WHITE = 0xf4;
const INK = 0x22;
const LINE_PITCH_INCH = 0.25;
const MARGIN_INCH = 0.9;

// A deterministic generator keeps every run's fixture, and so its measurements, identical.
function random(seed) {
    let state = seed >>> 0 || 1;
    return () => {
        state ^= state << 13;
        state ^= state >>> 17;
        state ^= state << 5;
        return (state >>> 0) / 0x1_0000_0000;
    };
}

function pageImage(width, height, dpi, grain, next) {
    const pixels = Buffer.alloc((width + 1) * height);
    const margin = Math.round(MARGIN_INCH * dpi);
    const pitch = Math.round(LINE_PITCH_INCH * dpi);
    const glyphHeight = Math.round(pitch * 0.45);
    for (let y = 0; y < height; y++) {
        const row = y * (width + 1);
        // PNG predictor byte "none" for each row.
        pixels[row] = 0;
        for (let x = 0; x < width; x++) {
            pixels[row + 1 + x] = next() < grain ? WHITE - Math.floor(next() * 64) : WHITE;
        }
    }
    for (let top = margin; top + glyphHeight < height - margin; top += pitch) {
        let left = margin;
        while (left < width - margin) {
            const word = Math.round((0.15 + next() * 0.6) * dpi);
            for (let y = top; y < top + glyphHeight; y++) {
                pixels.fill(INK, y * (width + 1) + 1 + left, y * (width + 1) + 1 + Math.min(left + word, width - margin));
            }
            left += word + Math.round(0.08 * dpi);
        }
    }
    return deflateSync(pixels);
}

/** A PDF of `pages` scanned pages at `dpi`; `grain` is the share of pixels with scanner noise. */
export function scanFixture({ pages, dpi = 150, grain = 0.02, seed = 572 }) {
    const width = Math.round(A4_POINTS.width / POINTS_PER_INCH * dpi);
    const height = Math.round(A4_POINTS.height / POINTS_PER_INCH * dpi);
    const next = random(seed);
    const objects = [];
    const add = body => objects.push(body) && objects.length;
    const catalog = add(null);
    const tree = add(null);
    const font = add(Buffer.from('<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>'));
    const kids = [];
    for (let index = 1; index <= pages; index++) {
        const data = pageImage(width, height, dpi, grain, next);
        const image = add(Buffer.concat([
            Buffer.from(`<< /Type /XObject /Subtype /Image /Width ${width} /Height ${height} /ColorSpace /DeviceGray /BitsPerComponent 8 `
                + `/Filter /FlateDecode /DecodeParms << /Predictor 15 /Columns ${width} >> /Length ${data.length} >>\nstream\n`),
            data, Buffer.from('\nendstream')]));
        // Text render mode 3 draws nothing; it is the searchable layer of an OCR scan.
        const text = `Scanned page ${index} of the synthetic book.`;
        const content = Buffer.from(`q ${A4_POINTS.width} 0 0 ${A4_POINTS.height} 0 0 cm /Im Do Q `
            + `BT 3 Tr /F 12 Tf 72 760 Td (${text}) Tj ET`);
        const stream = add(Buffer.concat([Buffer.from(`<< /Length ${content.length} >>\nstream\n`), content, Buffer.from('\nendstream')]));
        kids.push(add(Buffer.from(`<< /Type /Page /Parent ${tree} 0 R /MediaBox [0 0 ${A4_POINTS.width} ${A4_POINTS.height}] `
            + `/Resources << /XObject << /Im ${image} 0 R >> /Font << /F ${font} 0 R >> >> /Contents ${stream} 0 R >>`)));
    }
    objects[catalog - 1] = Buffer.from(`<< /Type /Catalog /Pages ${tree} 0 R >>`);
    objects[tree - 1] = Buffer.from(`<< /Type /Pages /Count ${pages} /Kids [${kids.map(kid => `${kid} 0 R`).join(' ')}] >>`);

    const parts = [Buffer.from('%PDF-1.7\n%\xe2\xe3\xcf\xd3\n', 'latin1')];
    const offsets = [];
    let length = parts[0].length;
    objects.forEach((body, index) => {
        offsets.push(length);
        const object = Buffer.concat([Buffer.from(`${index + 1} 0 obj\n`), body, Buffer.from('\nendobj\n')]);
        parts.push(object);
        length += object.length;
    });
    const xref = [`xref\n0 ${objects.length + 1}\n0000000000 65535 f \n`, ...offsets.map(offset => `${String(offset).padStart(10, '0')} 00000 n \n`)].join('');
    parts.push(Buffer.from(`${xref}trailer\n<< /Size ${objects.length + 1} /Root ${catalog} 0 R >>\nstartxref\n${length}\n%%EOF\n`));
    return Buffer.concat(parts);
}
