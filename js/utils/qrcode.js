/**
 * Pure JavaScript ISO/IEC 18004 QR Code SVG Generator (Zero Dependencies)
 * js/utils/qrcode.js
 *
 * Supports Byte mode, Error Correction Level M, Versions 1-10 (up to 213 UTF-8 bytes),
 * ideal for RFC 6238 otpauth://totp/... authenticator setup URIs.
 * Generates 100% locally — secrets are never sent to third-party QR APIs.
 */

// GF(256) exp/log tables with primitive polynomial 0x11d
const GF_EXP = new Uint8Array(512);
const GF_LOG = new Uint8Array(256);
(() => {
  let x = 1;
  for (let i = 0; i < 255; i++) {
    GF_EXP[i] = x;
    GF_LOG[x] = i;
    x <<= 1;
    if (x & 0x100) x ^= 0x11d;
  }
  for (let i = 255; i < 512; i++) {
    GF_EXP[i] = GF_EXP[i - 255];
  }
})();

function gfMul(a, b) {
  if (a === 0 || b === 0) return 0;
  return GF_EXP[GF_LOG[a] + GF_LOG[b]];
}

function rsGeneratorPoly(degree) {
  let poly = new Uint8Array([1]);
  for (let i = 0; i < degree; i++) {
    const next = new Uint8Array(poly.length + 1);
    const root = GF_EXP[i];
    for (let j = 0; j < poly.length; j++) {
      next[j] ^= poly[j];
      next[j + 1] ^= gfMul(poly[j], root);
    }
    poly = next;
  }
  return poly;
}

function rsComputeEcc(data, ecLen) {
  const gen = rsGeneratorPoly(ecLen);
  const buf = new Uint8Array(data.length + ecLen);
  buf.set(data, 0);
  for (let i = 0; i < data.length; i++) {
    const factor = buf[i];
    if (factor !== 0) {
      for (let j = 0; j < gen.length; j++) {
        buf[i + j] ^= gfMul(gen[j], factor);
      }
    }
  }
  return buf.slice(data.length);
}

// Version specs for Error Correction Level M (ISO/IEC 18004 Table 9)
// [version, totalDataCodewords, ecPerBlock, [[numBlocks, dataPerBlock], ...], alignmentCenters]
const VERSION_SPECS_M = [
  null,
  [1,  16, 10, [[1, 16]],           []],
  [2,  28, 16, [[1, 28]],           [6, 18]],
  [3,  44, 26, [[1, 44]],           [6, 22]],
  [4,  64, 18, [[2, 32]],           [6, 26]],
  [5,  86, 24, [[2, 43]],           [6, 30]],
  [6, 108, 16, [[4, 27]],           [6, 34]],
  [7, 124, 18, [[4, 31]],           [6, 22, 38]],
  [8, 154, 22, [[2, 38], [2, 39]],  [6, 24, 42]],
  [9, 182, 22, [[3, 36], [2, 37]],  [6, 26, 46]],
  [10, 216, 26, [[4, 43], [1, 44]], [6, 28, 50]]
];

// Byte mode max byte count for EC Level M (accounting for mode + length + terminator bits)
function getByteCapacity(version) {
  const spec = VERSION_SPECS_M[version];
  const totalBits = spec[1] * 8;
  const ccBits = version <= 9 ? 8 : 16;
  return Math.floor((totalBits - 4 - ccBits) / 8);
}

function encodeUtf8Bytes(text) {
  if (typeof TextEncoder !== 'undefined') {
    return new TextEncoder().encode(text);
  }
  const utf8 = unescape(encodeURIComponent(text));
  const out = new Uint8Array(utf8.length);
  for (let i = 0; i < utf8.length; i++) out[i] = utf8.charCodeAt(i);
  return out;
}

class BitBuffer {
  constructor() {
    this.bits = [];
  }
  push(value, len) {
    for (let i = len - 1; i >= 0; i--) {
      this.bits.push((value >>> i) & 1);
    }
  }
  toBytes(targetLen) {
    const out = new Uint8Array(targetLen);
    let idx = 0;
    for (let i = 0; i < targetLen; i++) {
      let b = 0;
      for (let j = 0; j < 8; j++) {
        b = (b << 1) | (idx < this.bits.length ? this.bits[idx++] : 0);
      }
      out[i] = b;
    }
    return out;
  }
}

function buildCodewords(bytes, spec) {
  const version = spec[0];
  const totalData = spec[1];
  const ecPerBlock = spec[2];
  const blockGroups = spec[3];

  const bb = new BitBuffer();
  bb.push(0b0100, 4); // Byte mode indicator
  bb.push(bytes.length, version <= 9 ? 8 : 16);
  for (let i = 0; i < bytes.length; i++) {
    bb.push(bytes[i], 8);
  }

  // Terminator (up to 4 zero bits)
  const maxBits = totalData * 8;
  const termLen = Math.min(4, maxBits - bb.bits.length);
  if (termLen > 0) bb.push(0, termLen);

  // Pad to byte boundary
  while (bb.bits.length % 8 !== 0) bb.bits.push(0);

  // Pad codewords 0xEC, 0x11
  let padByte = 0xec;
  while (bb.bits.length < maxBits) {
    bb.push(padByte, 8);
    padByte = padByte === 0xec ? 0x11 : 0xec;
  }

  const dataBytes = bb.toBytes(totalData);
  const dataBlocks = [];
  const eccBlocks = [];
  let offset = 0;

  for (const [numBlocks, dataPerBlock] of blockGroups) {
    for (let b = 0; b < numBlocks; b++) {
      const slice = dataBytes.slice(offset, offset + dataPerBlock);
      offset += dataPerBlock;
      dataBlocks.push(slice);
      eccBlocks.push(rsComputeEcc(slice, ecPerBlock));
    }
  }

  // Interleave data codewords, then ECC codewords
  const result = [];
  const maxDataBlockLen = Math.max(...dataBlocks.map((b) => b.length));
  for (let i = 0; i < maxDataBlockLen; i++) {
    for (const block of dataBlocks) {
      if (i < block.length) result.push(block[i]);
    }
  }
  for (let i = 0; i < ecPerBlock; i++) {
    for (const block of eccBlocks) {
      if (i < block.length) result.push(block[i]);
    }
  }
  return new Uint8Array(result);
}

// BCH(15,5) format bits for EC Level M (00) and mask pattern 0..7
function computeFormatBits(mask) {
  const data = (0b00 << 3) | mask; // EC M = 00
  let rem = data << 10;
  const poly = 0b10100110111;
  for (let i = 14; i >= 10; i--) {
    if ((rem >>> i) & 1) {
      rem ^= poly << (i - 10);
    }
  }
  return ((data << 10) | rem) ^ 0b101010000010010;
}

// BCH(18,6) version bits for versions >= 7
function computeVersionBits(version) {
  let rem = version << 12;
  const poly = 0b1111100100101;
  for (let i = 17; i >= 12; i--) {
    if ((rem >>> i) & 1) {
      rem ^= poly << (i - 12);
    }
  }
  return (version << 12) | rem;
}

function createMatrix(size) {
  const modules = Array.from({ length: size }, () => new Uint8Array(size));
  const reserved = Array.from({ length: size }, () => new Uint8Array(size));
  return { size, modules, reserved };
}

function setFunctionModule(m, r, c, dark) {
  if (r < 0 || c < 0 || r >= m.size || c >= m.size) return;
  m.modules[r][c] = dark ? 1 : 0;
  m.reserved[r][c] = 1;
}

function drawFinder(m, top, left) {
  for (let dr = -1; dr <= 7; dr++) {
    for (let dc = -1; dc <= 7; dc++) {
      const r = top + dr;
      const c = left + dc;
      if (r < 0 || c < 0 || r >= m.size || c >= m.size) continue;
      const inOuter = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
      const onBorder = dr === 0 || dr === 6 || dc === 0 || dc === 6;
      const inCenter = dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4;
      setFunctionModule(m, r, c, inOuter && (onBorder || inCenter));
    }
  }
}

function drawAlignment(m, cr, cc) {
  for (let dr = -2; dr <= 2; dr++) {
    for (let dc = -2; dc <= 2; dc++) {
      const dist = Math.max(Math.abs(dr), Math.abs(dc));
      setFunctionModule(m, cr + dr, cc + dc, dist !== 1);
    }
  }
}

function drawFormatBits(m, mask) {
  const bits = computeFormatBits(mask);
  const s = m.size;
  for (let i = 0; i < 15; i++) {
    const bit = ((bits >>> i) & 1) === 1;
    // First copy (top-left)
    if (i < 6) setFunctionModule(m, 8, i, bit);
    else if (i === 6) setFunctionModule(m, 8, 7, bit);
    else if (i === 7) setFunctionModule(m, 8, 8, bit);
    else if (i === 8) setFunctionModule(m, 7, 8, bit);
    else setFunctionModule(m, 14 - i, 8, bit);

    // Second copy (bottom-left and top-right)
    if (i < 8) setFunctionModule(m, s - 1 - i, 8, bit);
    else setFunctionModule(m, 8, s - 15 + i, bit);
  }
}

function drawVersionBits(m, version) {
  if (version < 7) return;
  const bits = computeVersionBits(version);
  const s = m.size;
  for (let i = 0; i < 18; i++) {
    const bit = ((bits >>> i) & 1) === 1;
    const r = Math.floor(i / 3);
    const c = (s - 11) + (i % 3);
    setFunctionModule(m, r, c, bit);
    setFunctionModule(m, c, r, bit);
  }
}

function placeDataBits(m, codewords, mask) {
  const s = m.size;
  let bitIdx = 0;
  const totalBits = codewords.length * 8;
  let upward = true;

  for (let col = s - 1; col >= 1; col -= 2) {
    if (col === 6) col = 5; // Skip vertical timing pattern
    for (let step = 0; step < s; step++) {
      const r = upward ? s - 1 - step : step;
      for (let dc = 0; dc < 2; dc++) {
        const c = col - dc;
        if (m.reserved[r][c]) continue;
        let dark = false;
        if (bitIdx < totalBits) {
          dark = ((codewords[bitIdx >>> 3] >>> (7 - (bitIdx & 7))) & 1) === 1;
          bitIdx++;
        }
        if (shouldFlipMask(mask, r, c)) dark = !dark;
        m.modules[r][c] = dark ? 1 : 0;
      }
    }
    upward = !upward;
  }
}

function shouldFlipMask(mask, r, c) {
  switch (mask) {
    case 0: return (r + c) % 2 === 0;
    case 1: return r % 2 === 0;
    case 2: return c % 3 === 0;
    case 3: return (r + c) % 3 === 0;
    case 4: return (Math.floor(r / 2) + Math.floor(c / 3)) % 2 === 0;
    case 5: return ((r * c) % 2) + ((r * c) % 3) === 0;
    case 6: return (((r * c) % 2) + ((r * c) % 3)) % 2 === 0;
    case 7: return (((r + c) % 2) + ((r * c) % 3)) % 2 === 0;
    default: return false;
  }
}

function evaluatePenalty(m) {
  const s = m.size;
  const mod = m.modules;
  let penalty = 0;

  // Rule 1: runs of same color in rows and columns
  for (let r = 0; r < s; r++) {
    let runColor = mod[r][0];
    let runLen = 1;
    for (let c = 1; c < s; c++) {
      if (mod[r][c] === runColor) {
        runLen++;
      } else {
        if (runLen >= 5) penalty += 3 + (runLen - 5);
        runColor = mod[r][c];
        runLen = 1;
      }
    }
    if (runLen >= 5) penalty += 3 + (runLen - 5);
  }
  for (let c = 0; c < s; c++) {
    let runColor = mod[0][c];
    let runLen = 1;
    for (let r = 1; r < s; r++) {
      if (mod[r][c] === runColor) {
        runLen++;
      } else {
        if (runLen >= 5) penalty += 3 + (runLen - 5);
        runColor = mod[r][c];
        runLen = 1;
      }
    }
    if (runLen >= 5) penalty += 3 + (runLen - 5);
  }

  // Rule 2: 2x2 blocks of same color
  for (let r = 0; r < s - 1; r++) {
    for (let c = 0; c < s - 1; c++) {
      const v = mod[r][c];
      if (v === mod[r][c + 1] && v === mod[r + 1][c] && v === mod[r + 1][c + 1]) {
        penalty += 3;
      }
    }
  }

  // Rule 4: dark module balance
  let darkCount = 0;
  for (let r = 0; r < s; r++) {
    for (let c = 0; c < s; c++) {
      if (mod[r][c]) darkCount++;
    }
  }
  const pct = (darkCount * 100) / (s * s);
  penalty += Math.floor(Math.abs(pct - 50) / 5) * 10;

  return penalty;
}

function buildMatrix(text) {
  const bytes = encodeUtf8Bytes(String(text || ''));
  let spec = null;
  for (let v = 1; v < VERSION_SPECS_M.length; v++) {
    if (bytes.length <= getByteCapacity(v)) {
      spec = VERSION_SPECS_M[v];
      break;
    }
  }
  if (!spec) {
    throw new Error('QR payload exceeds maximum supported length (213 bytes).');
  }

  const version = spec[0];
  const size = version * 4 + 17;
  const codewords = buildCodewords(bytes, spec);
  const align = spec[4];

  let bestMatrix = null;
  let bestPenalty = Infinity;

  for (let mask = 0; mask < 8; mask++) {
    const m = createMatrix(size);

    drawFinder(m, 0, 0);
    drawFinder(m, 0, size - 7);
    drawFinder(m, size - 7, 0);

    // Timing patterns
    for (let i = 8; i < size - 8; i++) {
      setFunctionModule(m, 6, i, i % 2 === 0);
      setFunctionModule(m, i, 6, i % 2 === 0);
    }

    // Alignment patterns
    for (let i = 0; i < align.length; i++) {
      for (let j = 0; j < align.length; j++) {
        const isCorner = (i === 0 && j === 0) ||
                         (i === 0 && j === align.length - 1) ||
                         (i === align.length - 1 && j === 0);
        if (!isCorner) {
          drawAlignment(m, align[i], align[j]);
        }
      }
    }

    // Dark module (always dark)
    setFunctionModule(m, 4 * version + 9, 8, true);

    drawVersionBits(m, version);
    drawFormatBits(m, mask);
    placeDataBits(m, codewords, mask);

    const penalty = evaluatePenalty(m);
    if (penalty < bestPenalty) {
      bestPenalty = penalty;
      bestMatrix = m;
    }
  }

  return bestMatrix;
}

/**
 * Generates a crisp inline SVG string for a scannable QR code with a quiet zone.
 * @param {string} text - Content to encode (e.g. otpauth://totp/...)
 * @param {Object} [options]
 * @param {number} [options.size=180] - Rendered width/height in px
 * @param {number} [options.quietZone=4] - Quiet zone margin in modules
 * @param {string} [options.dark='#000000'] - Foreground module color
 * @param {string} [options.light='#ffffff'] - Background color
 * @returns {string} SVG markup
 */
export function generateQrSvg(text, options = {}) {
  const sizePx = options.size || 180;
  const quiet = options.quietZone !== undefined ? options.quietZone : 4;
  const dark = options.dark || '#000000';
  const light = options.light || '#ffffff';

  const matrix = buildMatrix(text);
  const dim = matrix.size + quiet * 2;

  const paths = [];
  for (let r = 0; r < matrix.size; r++) {
    for (let c = 0; c < matrix.size; c++) {
      if (matrix.modules[r][c]) {
        paths.push(`M${c + quiet},${r + quiet}h1v1h-1z`);
      }
    }
  }

  return `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${dim} ${dim}" width="${sizePx}" height="${sizePx}" role="img" aria-label="2FA Authenticator QR Code" shape-rendering="crispEdges" style="display:block;border-radius:8px;background:${light};"><rect width="${dim}" height="${dim}" fill="${light}"/><path d="${paths.join('')}" fill="${dark}"/></svg>`;
}

export default { generateQrSvg };
