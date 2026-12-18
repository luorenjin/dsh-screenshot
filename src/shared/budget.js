/** Safe single-image budget and deterministic slice planning (mirrors the native implementation). */

export const DEFAULT_SAFE_BUDGET = Object.freeze({
  maxPixels: 4194304,
  maxDimension: 8192,
  maxBytes: 4194304,
  maxImagesPerMessage: 20,
  maxMessageImageBytes: 20 * 4194304,
});

function positive(value, fallback) {
  return typeof value === 'number' && Number.isFinite(value) && value > 0 ? Math.floor(value) : fallback;
}

/** Intersect the SPEC budget with DSH's runtime imageLimits, when available. */
export function effectiveSafeBudget(limits) {
  if (!limits || typeof limits !== 'object') return { ...DEFAULT_SAFE_BUDGET };
  return {
    maxPixels: Math.min(DEFAULT_SAFE_BUDGET.maxPixels, positive(limits.maxImagePixels, DEFAULT_SAFE_BUDGET.maxPixels)),
    maxDimension: Math.min(DEFAULT_SAFE_BUDGET.maxDimension, positive(limits.maxImageDimension, DEFAULT_SAFE_BUDGET.maxDimension)),
    maxBytes: Math.min(DEFAULT_SAFE_BUDGET.maxBytes, positive(limits.maxImageBytes, DEFAULT_SAFE_BUDGET.maxBytes)),
    maxImagesPerMessage: Math.min(DEFAULT_SAFE_BUDGET.maxImagesPerMessage, positive(limits.maxImagesPerMessage, DEFAULT_SAFE_BUDGET.maxImagesPerMessage)),
    maxMessageImageBytes: Math.min(DEFAULT_SAFE_BUDGET.maxMessageImageBytes, positive(limits.maxMessageImageBytes, DEFAULT_SAFE_BUDGET.maxMessageImageBytes)),
  };
}

export function isSafeSingle({ width, height, byteLength }, budget = DEFAULT_SAFE_BUDGET) {
  return Number.isInteger(width) && Number.isInteger(height) && width > 0 && height > 0
    && width * height <= budget.maxPixels
    && Math.max(width, height) <= budget.maxDimension
    && (!Number.isFinite(byteLength) || byteLength <= budget.maxBytes);
}

export function overlapForSliceHeight(sliceHeight) {
  return Math.min(64, Math.max(1, Math.floor(sliceHeight / 4)));
}

export function buildSliceRanges(height, sliceHeight) {
  if (sliceHeight >= height) return [{ start: 0, height }];
  const overlap = overlapForSliceHeight(sliceHeight);
  const step = sliceHeight - overlap;
  const lastStart = height - sliceHeight;
  const ranges = [];
  let start = 0;
  for (;;) {
    ranges.push({ start, height: sliceHeight });
    if (start >= lastStart) break;
    start = Math.min(start + step, lastStart);
  }
  return ranges;
}

/**
 * Plan safe vertical tiles.
 * @param {{width:number,height:number,budget?:object,minReadableHeight?:number,measureSlice?:(start:number,height:number)=>number}} input
 * measureSlice returns encoded PNG byte length; when omitted only geometry is checked.
 */
export function planSlices({ width, height, budget = DEFAULT_SAFE_BUDGET, minReadableHeight = 32, measureSlice }) {
  if (!Number.isInteger(width) || !Number.isInteger(height) || width <= 0 || height <= 0) {
    return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Invalid image dimensions' };
  }
  if (width > budget.maxDimension || width > budget.maxPixels) {
    return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Image width exceeds the safe single-image budget' };
  }
  const minHeight = Math.min(minReadableHeight, height);
  const maxByPixels = Math.floor(budget.maxPixels / width);
  const maxByDimension = budget.maxDimension;
  const initial = Math.min(height, maxByPixels, maxByDimension);
  if (initial < minHeight) {
    return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Width leaves no readable slice height within the pixel budget' };
  }
  let sliceHeight = initial;
  let reducedForBytes = false;
  for (let attempt = 0; attempt < 80; attempt += 1) {
    const ranges = buildSliceRanges(height, sliceHeight);
    if (ranges.length > budget.maxImagesPerMessage) {
      return {
        ok: false,
        code: reducedForBytes ? 'UNSPLITABLE_WIDTH' : 'TOO_MANY_TILES',
        message: reducedForBytes
          ? `Safe byte-sized tiles would need ${ranges.length} tiles; limit is ${budget.maxImagesPerMessage}`
          : `Need ${ranges.length} tiles; limit is ${budget.maxImagesPerMessage}`,
      };
    }
    if (typeof measureSlice === 'function') {
      let total = 0;
      let tooLarge = false;
      for (const range of ranges) {
        const bytes = measureSlice(range.start, range.height);
        if (bytes > budget.maxBytes) { tooLarge = true; break; }
        total += bytes;
      }
      if (!tooLarge) {
        if (total > budget.maxMessageImageBytes) {
          return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Aggregate tile bytes exceed the message image budget' };
        }
        return { ok: true, ranges, sliceHeight, overlap: overlapForSliceHeight(sliceHeight), totalBytes: total };
      }
    } else {
      return { ok: true, ranges, sliceHeight, overlap: overlapForSliceHeight(sliceHeight) };
    }
    reducedForBytes = true;
    if (sliceHeight <= minHeight) {
      return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Even the minimum readable tile height exceeds the byte budget' };
    }
    sliceHeight = Math.max(minHeight, Math.floor(sliceHeight * 0.85));
  }
  return { ok: false, code: 'UNSPLITABLE_WIDTH', message: 'Unable to find a safe slicing plan' };
}
