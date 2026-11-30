// Complements dotnet format: expands long object initializers and constructor lists.
const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const root = path.join(__dirname, '..');

function splitMembers(text) {
  const members = [];
  let start = 0;
  let depth = 0;
  let quote = '';
  for (let i = 0; i < text.length; i++) {
    const char = text[i];
    if (quote) {
      if (char === '\\') i++;
      else if (char === quote) quote = '';
      continue;
    }
    if (char === '"' || char === "'") quote = char;
    else if ('([{'.includes(char)) depth++;
    else if (')]}'.includes(char)) depth--;
    else if (char === ',' && depth === 0) {
      members.push(text.slice(start, i).trim());
      start = i + 1;
    }
  }
  members.push(text.slice(start).trim());
  return members;
}

function formatDirectory(directory) {
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const file = path.join(directory, entry.name);
    if (entry.isDirectory()) { formatDirectory(file); continue; }
    if (!file.endsWith('.cs')) continue;
    const original = fs.readFileSync(file, 'utf8');
    let formatted = original.replace(
      /(public [^\n{}]+)\r?\n\s*\{\r?\n\s*get;\s*(set|init);\r?\n\s*\}/g,
      '$1 { get; $2; }');
    formatted = formatted.replace(
      /(public (?:sealed )?class \w+)\(([^\n)]+)\) : Controller/g,
      (match, name, parameters) => match.length < 120 ? match :
        name + '(\n    ' + parameters.split(', ').join(',\n    ') + ') : Controller');
    formatted = formatted.split(/\r?\n/).map(line => {
      if (line.length < 180) return line;
      const match = /new [\w<>]+ \{ (.+) \}/.exec(line);
      if (!match) return line;
      const indent = /^\s*/.exec(line)[0];
      const brace = line.indexOf('{', match.index);
      const end = match.index + match[0].length - 1;
      return line.slice(0, brace).trimEnd() + '\n' + indent + '{\n' +
        splitMembers(match[1]).map(member => indent + '    ' + member).join(',\n') +
        '\n' + indent + '}' + line.slice(end + 1);
    }).join('\n');
    assert.equal(original.replace(/\s/g, ''), formatted.replace(/\s/g, ''), file);
    if (original !== formatted) fs.writeFileSync(file, formatted);
  }
}

for (const directory of ['Controllers', 'Services', 'Models']) {
  formatDirectory(path.join(root, directory));
}
