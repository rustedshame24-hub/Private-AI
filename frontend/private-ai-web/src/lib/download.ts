// Saving files in the browser. The chart's data is already in the page, so a download needs no server round trip.
// Needs the DOM, so it is checked in the browser (step 25) rather than by the node tests; what goes into the files
// is built and tested in chart-export.ts.

// Some browsers start reading a download's URL only after click() has returned.
const RevokeDelayMs = 10_000;
// Twice the size, so the picture stays sharp in a document or on a high-density screen.
const PngScale = 2;

/** Saves the blob under the given name, as if the user had clicked a download link. */
export function saveFile(blob: Blob, fileName: string): void {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), RevokeDelayMs);
}

/** CSV with a byte order mark: without it Excel reads the file as ANSI and breaks names with accents. */
export function csvBlob(csv: string): Blob {
  return new Blob(["\uFEFF", csv], { type: "text/csv;charset=utf-8" });
}

/** Draws a standalone SVG on a canvas and returns it as PNG. */
export async function pngFromSvg(svg: string): Promise<Blob> {
  const url = URL.createObjectURL(new Blob([svg], { type: "image/svg+xml;charset=utf-8" }));
  try {
    const image = new Image();
    image.src = url;
    await image.decode();

    const canvas = document.createElement("canvas");
    canvas.width = image.naturalWidth * PngScale;
    canvas.height = image.naturalHeight * PngScale;
    const context = canvas.getContext("2d");
    if (!context) throw new Error("This browser cannot draw on a canvas.");
    context.scale(PngScale, PngScale);
    context.drawImage(image, 0, 0);

    return await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob((png) => (png ? resolve(png) : reject(new Error("The browser could not encode the PNG."))), "image/png"),
    );
  } finally {
    URL.revokeObjectURL(url);
  }
}
