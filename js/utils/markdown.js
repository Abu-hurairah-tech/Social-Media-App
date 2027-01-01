/**
 * CampusConnect — Safe Academic Markdown Renderer (Zero Dependencies)
 * js/utils/markdown.js
 *
 * Strictly escapes all HTML BEFORE transforming safe Markdown syntax,
 * preventing XSS even on untrusted user input.
 * Supports: headings (##, ###), bold (**text**), italic (*text*),
 * inline code (`code`), blockquotes (> ), bullet lists (- ),
 * and strictly validated http(s) links [label](https://...).
 */

export function escapeHtmlForMd(str) {
  if (str === null || str === undefined) return '';
  return String(str)
    .replace(/&/g, '&amp;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;')
    .replace(/"/g, '&quot;')
    .replace(/'/g, '&#39;');
}

function formatInline(escapedLine) {
  const codeTokens = [];
  let s = escapedLine.replace(/`([^`\n]+)`/g, (_, code) => {
    const idx = codeTokens.length;
    codeTokens.push(`<code class="md-inline-code">${code}</code>`);
    return `\u0000CODE${idx}\u0000`;
  });

  // Safe links: only http:// or https://
  s = s.replace(/\[([^\]]+)\]\((https?:\/\/[^\s)]+)\)/g, (_, label, url) => {
    return `<a href="${url}" class="md-link" target="_blank" rel="noopener noreferrer">${label}</a>`;
  });

  // Bold & italic
  s = s.replace(/\*\*([^*]+)\*\*/g, '<strong>$1</strong>');
  s = s.replace(/\*([^*\n]+)\*/g, '<em>$1</em>');

  // Restore code tokens untouched
  s = s.replace(/\u0000CODE(\d+)\u0000/g, (_, idx) => codeTokens[Number(idx)] || '');
  return s;
}

/**
 * Converts plain academic prose / Markdown into XSS-safe HTML.
 * @param {string} raw
 * @returns {string}
 */
export function renderSafeMarkdown(raw) {
  if (!raw) return '';
  const escaped = escapeHtmlForMd(String(raw)).replace(/\r\n/g, '\n');
  const lines = escaped.split('\n');
  const html = [];
  let inList = false;

  const closeList = () => {
    if (inList) {
      html.push('</ul>');
      inList = false;
    }
  };

  for (const line of lines) {
    const trimmed = line.trim();

    if (/^###\s+/.test(trimmed)) {
      closeList();
      html.push(`<h5 class="md-h5">${formatInline(trimmed.replace(/^###\s+/, ''))}</h5>`);
    } else if (/^##\s+/.test(trimmed)) {
      closeList();
      html.push(`<h4 class="md-h4">${formatInline(trimmed.replace(/^##\s+/, ''))}</h4>`);
    } else if (/^&gt;\s?/.test(trimmed)) {
      closeList();
      html.push(`<blockquote class="md-quote">${formatInline(trimmed.replace(/^&gt;\s?/, ''))}</blockquote>`);
    } else if (/^[-*]\s+/.test(trimmed)) {
      if (!inList) {
        html.push('<ul class="md-list">');
        inList = true;
      }
      html.push(`<li>${formatInline(trimmed.replace(/^[-*]\s+/, ''))}</li>`);
    } else if (trimmed === '') {
      closeList();
      html.push('<span class="md-spacer"></span>');
    } else {
      closeList();
      html.push(`<p class="md-p">${formatInline(line)}</p>`);
    }
  }

  closeList();
  return html.join('');
}

export default { renderSafeMarkdown, escapeHtmlForMd };
