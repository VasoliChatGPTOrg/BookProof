// #675, run 2922. A single changed frame can capture an intermediate canvas repaint.
// Only learn the reference after two consecutive matching frames outside the demo.
export function stableBookTitle(demo) {
    let previous;
    return current => {
        const stable = !current.equals(demo) && current.equals(previous ?? demo);
        previous = current;
        return stable;
    };
}
