/**
 * CampusConnect — Dynamic Editorial Monogram Avatar Helper
 * js/utils/avatar.js
 *
 * Ensures every user's actual initials always appear on their profile picture
 * (even for newly registered accounts whose avatar defaults to avatar-1.svg).
 */

const MONOGRAM_PALETTES = [
  { bg: '#221B17', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' },
  { bg: '#1A1F22', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' },
  { bg: '#1E201B', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' },
  { bg: '#241B1A', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' },
  { bg: '#1D1C1F', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' },
  { bg: '#1F1D19', fg: '#F4F0E8', border: 'rgba(244,240,232,0.16)' }
];

const DEFAULT_AVATAR_RE = /(?:^|\/)assets\/images\/avatar-[1-5]\.svg$/i;

export function computeUserInitials(name) {
  const cleaned = String(name || '').trim();
  if (!cleaned) return 'U';
  const parts = cleaned.split(/\s+/).filter(Boolean);
  if (parts.length === 1) {
    return parts[0].slice(0, 1).toUpperCase();
  }
  return (parts[0][0] + parts[parts.length - 1][0]).toUpperCase();
}

function hashName(name) {
  const str = String(name || 'User');
  let h = 0;
  for (let i = 0; i < str.length; i++) {
    h = ((h << 5) - h + str.charCodeAt(i)) | 0;
  }
  return Math.abs(h);
}

function escapeXml(str) {
  return String(str || '')
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

export function buildMonogramAvatarUri(name) {
  const initials = computeUserInitials(name);
  const palette = MONOGRAM_PALETTES[hashName(name) % MONOGRAM_PALETTES.length];
  const fontSize = initials.length === 1 ? 52 : 44;
  const svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 120 120" width="120" height="120"><rect x="1" y="1" width="118" height="118" rx="18" fill="${palette.bg}" stroke="${palette.border}" stroke-width="1.5"/><rect x="8" y="8" width="104" height="104" rx="12" fill="none" stroke="rgba(244,240,232,0.06)" stroke-width="1"/><circle cx="101" cy="19" r="3" fill="#FF4D2D"/><text x="60" y="75" text-anchor="middle" font-family="'Instrument Serif', Georgia, 'Times New Roman', serif" font-size="${fontSize}" font-weight="400" letter-spacing="-1.5" fill="${palette.fg}">${escapeXml(initials)}</text></svg>`;
  return `data:image/svg+xml;charset=UTF-8,${encodeURIComponent(svg)}`;
}

export function resolveUserAvatar(avatarPath, name, base = '') {
  const raw = typeof avatarPath === 'string' ? avatarPath.trim() : '';
  if (!raw || DEFAULT_AVATAR_RE.test(raw)) {
    return buildMonogramAvatarUri(name);
  }
  if (/^(https?:|data:|blob:|\/|\.\.)/i.test(raw)) {
    return raw;
  }
  return `${base}${raw}`;
}
