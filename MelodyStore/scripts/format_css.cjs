// Expands compressed CSS without reordering selectors or declarations.
// No packages are needed: node scripts/format_css.cjs
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');

const file = path.join(__dirname, '../wwwroot/css/site.css');
const original = fs.readFileSync(file, 'utf8');
const lines = [];
let buffer = '';
let depth = 0;
let parentheses = 0;
let quote = '';
let inComment = false;

function flush() {
  const text = buffer.trim();
  if (text) lines.push('  '.repeat(Math.max(0, depth)) + text);
  buffer = '';
}

for (let index = 0; index < original.length; index++) {
  const char = original[index];
  const next = original[index + 1];
  if (inComment) {
    buffer += char;
    if (char === '*' && next === '/') {
      buffer += next;
      index++;
      inComment = false;
    }
    continue;
  }
  if (quote) {
    buffer += char;
    if (char === '\\') buffer += original[++index] || '';
    else if (char === quote) quote = '';
    continue;
  }
  if (char === '/' && next === '*') { inComment = true; buffer += char; continue; }
  if (char === '"' || char === "'") { quote = char; buffer += char; continue; }
  if (char === '(') parentheses++;
  if (char === ')') parentheses--;
  if (!parentheses && char === '{') {
    buffer = buffer.trimEnd() + ' {';
    flush();
    depth++;
  } else if (!parentheses && char === '}') {
    flush();
    depth--;
    buffer = '}';
    flush();
    lines.push('');
  } else if (!parentheses && char === ';') {
    buffer += char;
    flush();
  } else buffer += char;
}
flush();
const formatted = lines.join('\n').trimEnd() + '\n';
assert.equal(depth, 0, 'Unbalanced CSS rules');
assert.equal(formatted.replace(/\s/g, ''), original.replace(/\s/g, ''), 'CSS tokens must not change');
fs.writeFileSync(file, formatted);
